// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Globalization;
using JPSoftworks.DownloadsExtension.Files;
using JPSoftworks.DownloadsExtension.Helpers;

namespace JPSoftworks.DownloadsExtension.Pages;

internal sealed partial class CleanupPreviewPage : ListPage
{
    private readonly DownloadsService _service;

    internal CleanupPreviewPage(DownloadsService service)
    {
        this._service = service;
        this.Name = "Preview cleanup";
        this.Title = this.Name;
        this.Icon = Icons.Preview;
        this.PlaceholderText = "Find a file in the cleanup preview";
    }

    public override IListItem[] GetItems()
    {
        var settings = this._service.Rules.Read();
        DownloadEntry[] files;
        try
        {
            files = this._service.Organizer.PlanCleanup(settings.CleanupRules, DateTime.UtcNow);
        }
        catch (Exception ex) when (DownloadOrganizer.IsFileOperationError(ex))
        {
            return [new ListItem(new NoOpCommand()) { Title = "The Downloads folder is unavailable." }];
        }

        if (files.Length == 0)
        {
            var title = settings.CleanupRules.Length == 0 ? "Add a cleanup rule first" : "No files match the cleanup rules";
            return [new ListItem(new NoOpCommand()) { Title = title }];
        }

        var fileCount = $"{files.Length} {(files.Length == 1 ? "file" : "files")}";
        var apply = new DownloadAction(
            $"Recycle {fileCount}", Icons.Recycle, () => CommandResult.Confirm(
                new ConfirmationArgs
                {
                    Title = $"Move {fileCount} to the Recycle Bin?",
                    Description
                        = "This applies to the files shown in the cleanup preview. Files that changed or are being written are skipped.",
                    IsPrimaryCommandCritical = true,
                    PrimaryCommand = new DownloadAction(
                        "Move to Recycle Bin", Icons.Recycle, () =>
                        {
                            if (!ReferenceEquals(this._service.Rules.Read(), settings))
                            {
                                this.RaiseItemsChanged(0);
                                return DownloadAction.Toast("The rules changed. Review the updated preview.");
                            }

                            var recycled = this._service.Organizer.ApplyCleanup(
                                files, ShellLauncher.Recycle, () => ReferenceEquals(this._service.Rules.Read(), settings));
                            this._service.RefreshSoon();
                            this.RaiseItemsChanged(0);
                            return DownloadAction.Toast($"Sent {recycled} of {files.Length} files to the Recycle Bin.");
                        }),
                }));
        return
        [
            new ListItem(apply),
            .. files.Select(file => new ListItem(new ShowFileInFolderCommand(file.FullPath))
            {
                Title = file.Name, Subtitle = Path.GetRelativePath(this._service.Library.GetRoot(), file.FullPath), Icon = Icons.File,
            }),
        ];
    }
}
