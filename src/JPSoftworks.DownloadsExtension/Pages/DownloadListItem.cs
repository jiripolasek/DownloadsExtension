// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using JPSoftworks.DownloadsExtension.Files;
using JPSoftworks.DownloadsExtension.Helpers;
using Windows.System;

namespace JPSoftworks.DownloadsExtension.Pages;

internal sealed partial class DownloadListItem : ListItem
{
    private readonly DownloadsService _service;
    private readonly Action _changed;
    private readonly ICommandContextItem _viewShortcut;
    private readonly ICommandContextItem _markAllSeen;
    private readonly ICommandContextItem? _browseFolders;
    private readonly Lazy<IContextItem[]> _actions;
    private readonly Lazy<Details> _details;
    private readonly IconInfo? _previewIcon;
    private DownloadImagePreviewPage? _previewPage;
    private DownloadViewPreferences _view;

    internal DownloadEntry Entry { get; }

    internal string SourceRoot { get; }

    internal bool ShowsRoot { get; }

    internal bool ShowsLocation { get; }

    internal bool IsUnseen { get; }

    public override IContextItem[] MoreCommands => this._actions.Value;

    public override IDetails Details => this._details.Value;

    internal DownloadListItem(
        DownloadEntry entry,
        DownloadsService service,
        Action changed,
        string sourceRoot,
        bool showRoot,
        bool showLocation,
        DownloadViewPreferences view,
        bool unseen,
        ICommandContextItem viewShortcut,
        ICommandContextItem markAllSeen,
        ICommandContextItem? browseFolders)
        : base(
            entry.IsDirectory
                ? new DownloadsPage(service, entry.Name, folder: entry.FullPath, viewShortcut: viewShortcut, markAllSeen: markAllSeen)
                : new DownloadAction(
                    "Open file", Icons.File, () => DownloadAction.RunForFile(service, entry.FullPath, DownloadAction.OpenPath)))
    {
        this.Entry = entry;
        this._service = service;
        this._changed = changed;
        this._viewShortcut = viewShortcut;
        this._markAllSeen = markAllSeen;
        this._browseFolders = browseFolders;
        this.SourceRoot = sourceRoot;
        this.ShowsRoot = showRoot;
        this.ShowsLocation = showLocation;
        this._view = view;
        this.IsUnseen = unseen;
        this.Title = entry.Name;
        this._previewIcon = Icons.PreviewIcon(entry);
        this.Icon = this.CreateIcon();
        if (!entry.IsDirectory)
        {
            this.Tags = this.CreateTags();
        }

        var folder = Path.GetDirectoryName(entry.FullPath);
        this.Subtitle = entry.IsDirectory && string.Equals(entry.FullPath, sourceRoot, StringComparison.OrdinalIgnoreCase)
            ?
            entry.FullPath
            : showLocation && folder is not null
                ? showRoot
                    ? DownloadPresentation.FolderTitle(folder, sourceRoot, DownloadPresentation.RootName(sourceRoot, service.Library))
                    : DownloadPresentation.FolderSubtitle(folder, sourceRoot)
                : string.Empty;
        this._actions = new Lazy<IContextItem[]>(this.CreateActions);
        this._details = new Lazy<Details>(this.CreateDetails);
    }

    internal void UpdateView(DownloadViewPreferences view, bool automaticDetailsChanged)
    {
        var previous = this._view;
        this._view = view;
        var fileIconsChanged = previous.UseSystemIcons != view.UseSystemIcons;
        if (previous.Mode != view.Mode || fileIconsChanged)
        {
            this.Icon = this.CreateIcon();
        }

        if (!this.Entry.IsDirectory && previous.Tags != view.Tags)
        {
            this.Tags = this.CreateTags();
        }

        if (!this._details.IsValueCreated)
        {
            return;
        }

        if (fileIconsChanged && this._previewIcon is null)
        {
            var details = this._details.Value;
            var icon = this.CreateFileIcon(jumbo: true);
            if (details is DownloadInlineImageDetails inline)
            {
                inline.Preview.Image = icon;
            }
            else
            {
                details.HeroImage = icon;
            }
        }

        if (automaticDetailsChanged)
        {
            this.OnPropertyChanged(nameof(this.Details));
        }
    }

    private ITag[] CreateTags()
    {
        var visibility = this._view.Tags;
        var showNew = this.IsUnseen && !visibility.HideNew;
        var count = (showNew ? 1 : 0) + (visibility.HideFileType ? 0 : 1) + (visibility.HideFileSize ? 0 : 1);
        if (count == 0)
        {
            return [];
        }

        var tags = new ITag[count];
        var index = 0;
        if (showNew)
        {
            tags[index++] = new Tag("New") { ToolTip = "Unseen download" };
        }

        if (!visibility.HideFileType)
        {
            tags[index++] = new Tag(DownloadPresentation.FileType(this.Entry)) { ToolTip = "File type" };
        }

        if (!visibility.HideFileSize)
        {
            tags[index] = new Tag(DownloadPresentation.FormatSize(this.Entry.Size)) { ToolTip = "File size" };
        }

        return tags;
    }

    private IconInfo CreateIcon()
    {
        var mode = this._view.Mode;
        if (mode == DownloadViewMode.Gallery && this._previewIcon is { } preview)
        {
            return preview;
        }

        if (mode != DownloadViewMode.List && this._view.UseSystemIcons && this._service.SupportsShellIcons &&
            Icons.Thumbnail(this.Entry, mode == DownloadViewMode.Grid ? 96u : 256u) is { } thumbnail)
        {
            return thumbnail;
        }

        return this.CreateFileIcon(jumbo: mode != DownloadViewMode.List);
    }

    private IconInfo CreateFileIcon(bool jumbo)
    {
        return this._view.UseSystemIcons && this._service.SupportsShellIcons
            ? Icons.WindowsFileIcon(this.Entry.FullPath, jumbo)
            : this.Entry.IsDirectory ? Icons.Folder : Icons.ForFile(this.Entry.Name);
    }

    private DownloadImagePreviewPage GetPreviewPage(IconInfo image)
    {
        return LazyInitializer.EnsureInitialized(ref this._previewPage, () => new DownloadImagePreviewPage(this.Entry.Name, image));
    }

    private Details CreateDetails()
    {
        var file = this.Entry;
        var isRootFolder = file.IsDirectory && string.Equals(file.FullPath, this.SourceRoot, StringComparison.OrdinalIgnoreCase);
        var folder = isRootFolder ? this.SourceRoot : Path.GetDirectoryName(file.FullPath)!;
        var metadata = new List<IDetailsElement>
        {
            Detail("Type", file.IsDirectory ? "Folder" : DownloadPresentation.FileType(file)),
            Detail(
                "Folder",
                this.ShowsRoot
                    ? folder
                    : DownloadPresentation.FolderTitle(
                        folder, this.SourceRoot, DownloadPresentation.RootName(this.SourceRoot, this._service.Library))),
        };
        if (!isRootFolder)
        {
            metadata.Add(Detail("Modified", $"{file.ModifiedUtc.ToLocalTime():g}"));
        }

        if (!file.IsDirectory)
        {
            metadata.Insert(1, Detail("Size", DownloadPresentation.FormatSize(file.Size)));
        }

        Details details;
        if (this._service.SupportsInlineImagePreviews)
        {
            details = new DownloadInlineImageDetails(this._previewIcon ?? this.CreateFileIcon(jumbo: true));
        }
        else if (this._previewIcon is { } preview)
        {
            details = new Details { HeroImage = preview };
            metadata.Insert(0, new DetailsElement { Data = new DetailsCommands { Commands = [this.GetPreviewPage(preview)] } });
        }
        else
        {
            details = new Details { HeroImage = this.CreateFileIcon(jumbo: true) };
        }

        details.Title = file.Name;
        details.Size = ContentSize.Medium;
        details.Metadata = [.. metadata];
        return details;

        static DetailsElement Detail(string label, string value)
        {
            return new DetailsElement { Key = label, Data = new DetailsLink { Text = value } };
        }
    }

    private IContextItem[] CreateActions()
    {
        var path = this.Entry.FullPath;
        var reveal = new CommandContextItem(
            new DownloadAction("Show in File Explorer", Icons.Explorer, () => this.RunForEntry(DownloadAction.ShowPath)))
        {
            RequestedShortcut = KeyChords.ShowInExplorer,
        };
        var copy = new CommandContextItem(new DownloadAction("Copy path", Icons.Link, () => this.RunForEntry(DownloadAction.CopyPath)))
        {
            RequestedShortcut = KeyChords.CopyPath,
        };
        var view = new CommandContextItem(new DownloadViewSettingsPage(this._service));
        IContextItem[] viewActions = [this._viewShortcut, view];
        if (this.Entry.IsDirectory)
        {
            var openFolder = DownloadAction.Open(
                "Open folder in File Explorer", Icons.Folder, () =>
                {
                    this._service.Library.EnsureInside(path);
                    return path;
                });
            return [new CommandContextItem(openFolder), reveal, copy, new Separator(), this._markAllSeen, .. viewActions];
        }

        return
        [
            .. this._browseFolders is { } browse ? new[] { browse } : [],
            reveal,
            new CommandContextItem(
                new DownloadAction(
                    "Open with", Icons.OpenWith, () => this.RunForEntry(current =>
                    {
                        ShellLauncher.OpenWith(current);
                        return CommandResult.Dismiss();
                    }))),
            copy,
            .. this._previewIcon is { } image ? new[] { new CommandContextItem(this.GetPreviewPage(image)) } : [],
            .. this.IsUnseen
                ? new[]
                {
                    new CommandContextItem(
                        new DownloadAction("Mark as seen", Icons.Keep, () => this.RunForEntry(_ => CommandResult.KeepOpen())))
                    {
                        RequestedShortcut = KeyChords.MarkSeen,
                    },
                }
                : [],
            this._markAllSeen,
            new Separator(),
            new CommandContextItem(
                new DownloadFormPage(
                    "Rename file", Icons.Rename, "Rename", [new FormField("name", "New file name", this.Entry.Name)], form =>
                    {
                        var renamed = this._service.Organizer.Rename(this.Entry, form["name"]?.ToString() ?? "");
                        return this.Complete(renamed, "File renamed.", "The file already has that name.");
                    })) { RequestedShortcut = KeyChords.Rename, },
            new CommandContextItem(
                new MoveFilePage(
                    this.Entry, this._service.Library, folder =>
                    {
                        var moved = this._service.Organizer.Move(this.Entry, folder);
                        return this.Complete(moved, "File moved.", "The file is already in that folder.");
                    })) { RequestedShortcut = KeyChords.Move, },
            new CommandContextItem(
                new DownloadAction(
                    "Move to Recycle Bin", Icons.Recycle, () => DownloadAction.ConfirmRecycle(this.Entry.Name, this.Recycle)))
            {
                IsCritical = true, RequestedShortcut = KeyChords.Recycle,
            },
            new Separator(),
            .. viewActions,
        ];
    }

    private CommandResult RunForEntry(Func<string, CommandResult> action)
    {
        if (this.Entry.IsDirectory)
        {
            this._service.Library.EnsureInside(this.Entry.FullPath);
            return action(this.Entry.FullPath);
        }

        return DownloadAction.RunForFile(this._service, this.Entry.FullPath, action);
    }

    private CommandResult Recycle()
    {
        if (!this._service.Organizer.Recycle(this.Entry, ShellLauncher.Recycle))
        {
            return CommandResult.KeepOpen();
        }

        this.NotifyChanged();
        return DownloadAction.Toast("File moved to the Recycle Bin.");
    }

    private CommandResult Complete(bool changed, string success, string unchanged)
    {
        if (changed)
        {
            this.NotifyChanged();
        }

        return DownloadAction.Toast(changed ? success : unchanged, CommandResult.GoBack());
    }

    private void NotifyChanged()
    {
        this._service.RefreshSoon();
        this._changed();
    }
}
