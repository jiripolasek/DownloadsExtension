// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Diagnostics;
using JPSoftworks.DownloadsExtension.Files;
using JPSoftworks.DownloadsExtension.Helpers;
using Windows.System;

namespace JPSoftworks.DownloadsExtension.Pages;

internal sealed partial class ReviewDownloadsPage : ContentPage
{
    private const long MaximumPreviewSize = 25 * 1024 * 1024;

    private const string FileChangedMessage = "The file changed. Review the current file before deciding.";

    private static readonly HashSet<string> PreviewExtensions =
    [
        with(StringComparer.OrdinalIgnoreCase),
        ".bmp",
        ".gif",
        ".jpeg",
        ".jpg",
        ".png",
        ".webp"
    ];

    private readonly DownloadsService _service;
    private readonly Func<string, bool> _recycle;
    private readonly Lock _gate = new();
    private readonly List<string> _skipped = [];
    private LinkedList<string>? _pending;
    private ReviewMoveTarget? _move;
    private string? _lastDestination;
    private string? _loadError;
    private string? _reviewRoot;
    private int _kept;
    private int _moved;
    private int _recycled;
    private ReviewUndo? _undo;
    private ReviewSurface? _surface;
    private ReviewView? _view;

    public override IContextItem[] Commands => this.GetSurface().Commands;

    internal ReviewDownloadsPage(DownloadsService service, Func<string, bool>? recycle = null)
    {
        this._service = service;
        this._recycle = recycle ?? ShellLauncher.Recycle;
        this.Name = "Review downloads";
        this.Title = this.Name;
        this.Id = CommandIds.Review;
        this.Icon = Icons.Walk;
    }

    public override IContent[] GetContent()
    {
        return this.GetSurface().Content;
    }

    private ReviewSurface GetSurface()
    {
        lock (this._gate)
        {
            if (this._pending is null || !this.IsCurrentFolder())
            {
                this.StartReview();
            }

            var file = this.ReadCurrentFile();
            if (this._move is { } move && move.File != file)
            {
                this._move = null;
            }

            var view = new ReviewView(
                file, this._pending!.Count, this._skipped.Count, this._kept, this._moved, this._recycled, this._loadError,
                this._move?.Folders);
            if (view == this._view && this._surface is { } current)
            {
                return current;
            }

            this._view = view;
            this._surface = this.BuildSurface(view);
            return this._surface;
        }
    }

    private ReviewSurface BuildSurface(ReviewView view)
    {
        if (view.Folders is { } folders)
        {
            return new ReviewSurface(
            [
                new MoveFileForm(
                    view.File!, folders, this._lastDestination, folder => this.Decide(view, ReviewDecision.Move, folder),
                    () => this.CancelMove(view))
            ], []);
        }

        var card = new DownloadReviewCard(view);
        IContent[] content = [card];
        var commands = new List<IContextItem>();
        if (view.File is { } file)
        {
            if (file.Size <= MaximumPreviewSize && PreviewExtensions.Contains(Path.GetExtension(file.Name)))
            {
                content = [card, new ImageContent(Icons.FromPath(file.FullPath)) { MaxWidth = 540, MaxHeight = 208 }];
            }

            commands.Add(Shortcut("Keep and next", Icons.Keep, KeyChords.ReviewKeep, () => this.Decide(view, ReviewDecision.Keep)));
            commands.Add(Shortcut("Skip for now", Icons.Skip, KeyChords.ReviewSkip, () => this.Decide(view, ReviewDecision.Skip)));
            commands.Add(Shortcut("Open file", Icons.OpenWith, KeyChords.ReviewOpen, () => this.OpenFile(view)));
            commands.Add(Shortcut("Move to folder", Icons.Move, KeyChords.ReviewMove, () => this.OpenMove(view)));
        }
        else
        {
            if (view.Skipped > 0)
            {
                commands.Add(
                    new CommandContextItem(
                        new DownloadAction("Review skipped files", Icons.Skip, () => this.Restart(view, skippedOnly: true))));
            }

            var restartTitle = view.Error is not null ? "Try again" : view.Reviewed + view.Skipped > 0 ? "Start new review" : "Refresh";
            commands.Add(
                new CommandContextItem(new DownloadAction(restartTitle, Icons.Refresh, () => this.Restart(view, skippedOnly: false))));
        }

        if (this._undo is { } undo)
        {
            commands.Add(Shortcut(undo.Skipped ? "Undo skip" : "Undo keep", Icons.Back, KeyChords.ReviewUndo, () => this.Undo(view)));
        }

        if (view.File is not null)
        {
            commands.Add(new Separator());
            var recycle = Shortcut("Move to Recycle Bin", Icons.Recycle, KeyChords.Recycle, () => this.ConfirmRecycle(view));
            recycle.IsCritical = true;
            commands.Add(recycle);
        }

        return new ReviewSurface(content, [.. commands]);
    }

    private static CommandContextItem Shortcut(string name, IconInfo icon, KeyChord chord, Func<CommandResult> action)
    {
        return new CommandContextItem(new DownloadAction(name, icon, action)) { RequestedShortcut = chord, };
    }

    private void StartReview()
    {
        this._reviewRoot = this._service.Library.Root;
        this._skipped.Clear();
        this._kept = this._moved = this._recycled = 0;
        this._undo = null;
        this._loadError = null;
        try
        {
            var files = this._service.Library.ReadFiles(includeSubfolders: false);
            this._pending = new LinkedList<string>(
                DownloadLibrary.OrderByModifiedTime(files).ThenBy(entry => entry.FullPath, StringComparer.OrdinalIgnoreCase)
                    .Select(entry => entry.FullPath));
        }
        catch (Exception ex) when (DownloadOrganizer.IsFileOperationError(ex))
        {
            this._pending = new LinkedList<string>();
            this._loadError = "Downloads is unavailable";
        }
    }

    private DownloadEntry? ReadCurrentFile()
    {
        while (this._pending!.First is { } node)
        {
            try
            {
                if (this._service.Library.ReadFile(node.Value) is { } file)
                {
                    return file;
                }
            }
            catch (Exception ex) when (DownloadOrganizer.IsFileOperationError(ex))
            {
                // Continue past entries removed or replaced since the review started.
            }

            this._pending.RemoveFirst();
        }

        return null;
    }

    private bool IsCurrentFolder()
    {
        return string.Equals(this._reviewRoot, this._service.Library.Root, StringComparison.OrdinalIgnoreCase);
    }

    private bool IsCurrentView(ReviewView view)
    {
        return ReferenceEquals(this._view, view) && this.IsCurrentFolder();
    }

    private CommandResult OpenMove(ReviewView view)
    {
        lock (this._gate)
        {
            if (!this.IsCurrentView(view) || view.File is null)
            {
                return StaleReview();
            }

            var folders = this._service.Library.ReadSubfolderNames();
            this._move = new ReviewMoveTarget(view.File, folders);
            this._view = null;
        }

        this.Refresh();
        return CommandResult.KeepOpen();
    }

    private CommandResult CancelMove(ReviewView view)
    {
        lock (this._gate)
        {
            if (!this.IsCurrentView(view))
            {
                return StaleReview();
            }

            this._move = null;
            this._view = null;
        }

        this.Refresh();
        return CommandResult.KeepOpen();
    }

    private CommandResult ConfirmRecycle(ReviewView view)
    {
        lock (this._gate)
        {
            if (!this.IsCurrentView(view) || view.File is null)
            {
                return StaleReview();
            }
        }

        return DownloadAction.ConfirmRecycle(view.File.Name, () => this.Decide(view, ReviewDecision.Recycle));
    }

    private CommandResult OpenFile(ReviewView view)
    {
        lock (this._gate)
        {
            if (!this.IsCurrentView(view) || view.File is null)
            {
                return StaleReview();
            }

            if (this.ReadCurrentFile() == view.File)
            {
                using var process = Process.Start(new ProcessStartInfo(view.File.FullPath) { UseShellExecute = true });
                this._service.MarkSeen(view.File);
                return CommandResult.Hide();
            }
        }

        this.Refresh();
        return FileChanged();
    }

    private CommandResult Decide(ReviewView view, ReviewDecision decision, string? folder = null)
    {
        var changed = false;
        string? message;
        lock (this._gate)
        {
            if (!this.IsCurrentView(view) || view.File is null)
            {
                return StaleReview();
            }

            var file = this.ReadCurrentFile();
            if (file is null || file != view.File)
            {
                message = FileChangedMessage;
            }
            else
            {
                if (decision == ReviewDecision.Move && !this._service.Organizer.Move(file, folder!)
                    || decision == ReviewDecision.Recycle && !this._service.Organizer.Recycle(file, this._recycle))
                {
                    return CommandResult.KeepOpen();
                }

                this._pending!.RemoveFirst();
                message = this.RecordDecision(decision, file.FullPath, folder);
                changed = decision is ReviewDecision.Move or ReviewDecision.Recycle;
            }

            this._move = null;
            this._view = null;
        }

        if (changed)
        {
            this._service.RefreshSoon();
        }

        this.Refresh();
        return message is null ? CommandResult.KeepOpen() : DownloadAction.Toast(message);
    }

    private string? RecordDecision(ReviewDecision decision, string path, string? destination)
    {
        this._undo = null;
        switch (decision)
        {
            case ReviewDecision.Keep:
                this._kept++;
                this._undo = new ReviewUndo(path, Skipped: false);
                return null;
            case ReviewDecision.Skip:
                this._skipped.Add(path);
                this._undo = new ReviewUndo(path, Skipped: true);
                return null;
            case ReviewDecision.Move:
                this._moved++;
                this._lastDestination = DownloadLibrary.NormalizeFolder(destination!);
                return $"Moved to {this._lastDestination}.";
            default:
                this._recycled++;
                return "Moved to the Recycle Bin.";
        }
    }

    private CommandResult Undo(ReviewView view)
    {
        lock (this._gate)
        {
            if (!this.IsCurrentView(view) || this._undo is not { } undo)
            {
                return StaleReview();
            }

            this._pending!.AddFirst(undo.Path);
            if (undo.Skipped)
            {
                this._skipped.RemoveAt(this._skipped.Count - 1);
            }
            else
            {
                this._kept--;
            }

            this._undo = null;
            this._view = null;
        }

        this.Refresh();
        return CommandResult.KeepOpen();
    }

    private CommandResult Restart(ReviewView view, bool skippedOnly)
    {
        lock (this._gate)
        {
            if (!this.IsCurrentView(view) || view.File is not null)
            {
                return StaleReview();
            }

            if (skippedOnly)
            {
                this._pending = new LinkedList<string>(this._skipped);
                this._skipped.Clear();
                this._undo = null;
            }
            else
            {
                this.StartReview();
            }

            this._view = null;
        }

        this.Refresh();
        return CommandResult.KeepOpen();
    }

    private void Refresh()
    {
        this.OnPropertyChanged(nameof(this.Commands));
        this.RaiseItemsChanged();
    }

    private static CommandResult StaleReview()
    {
        return DownloadAction.Toast("The review has moved on. Choose an action for the current file.");
    }

    private static CommandResult FileChanged()
    {
        return DownloadAction.Toast(FileChangedMessage);
    }
}
