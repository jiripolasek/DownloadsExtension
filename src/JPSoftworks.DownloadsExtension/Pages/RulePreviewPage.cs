// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using JPSoftworks.DownloadsExtension.Files;
using JPSoftworks.DownloadsExtension.Helpers;

namespace JPSoftworks.DownloadsExtension.Pages;

internal sealed partial class RulePreviewPage : ListPage
{
    private readonly DownloadsService _service;

    internal RulePreviewPage(DownloadsService service)
    {
        this._service = service;
        this.Name = "Preview sorting";
        this.Title = this.Name;
        this.Icon = Icons.Preview;
        this.PlaceholderText = "Find a file in the preview";
    }

    public override IListItem[] GetItems()
    {
        var settings = this._service.Rules.Read();
        PlannedMove[] plan;
        try
        {
            plan = this._service.Organizer.Plan(settings.Rules, DateTime.UtcNow);
        }
        catch (Exception ex) when (DownloadOrganizer.IsFileOperationError(ex))
        {
            return [new ListItem(new NoOpCommand()) { Title = "The Downloads folder is unavailable." }];
        }

        if (plan.Length == 0)
        {
            return
            [
                new ListItem(new NoOpCommand())
                {
                    Title = settings.Rules.Length == 0 ? "Add a sorting rule first" : "No files are ready to move",
                    Subtitle = settings.Rules.Length > 0 ? "Rules check files in Downloads after one minute without changes" : "",
                },
            ];
        }

        var apply = new DownloadAction(
            "Apply sorting rules", Icons.Organize, () =>
            {
                var moved = this._service.Organizer.Apply(plan, () => ReferenceEquals(this._service.Rules.Read(), settings));
                this._service.RefreshSoon();
                this.RaiseItemsChanged(0);
                return DownloadAction.Toast($"Moved {moved} of {plan.Length} matching files.");
            });
        return
        [
            new ListItem(apply) { Title = $"Apply sorting to {plan.Length} {(plan.Length == 1 ? "file" : "files")}" },
            .. plan.Select(move => new ListItem(new ShowFileInFolderCommand(move.Source.FullPath))
            {
                Title = move.Source.Name, Subtitle = $"Move to {move.Folder}", Icon = Icons.File,
            }),
        ];
    }
}
