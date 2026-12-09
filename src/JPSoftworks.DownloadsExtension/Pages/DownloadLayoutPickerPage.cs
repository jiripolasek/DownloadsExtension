// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using JPSoftworks.DownloadsExtension.Files;
using JPSoftworks.DownloadsExtension.Helpers;
using Windows.System;

namespace JPSoftworks.DownloadsExtension.Pages;

internal sealed partial class DownloadLayoutPickerPage : ListPage
{
    private readonly DownloadsService _service;

    internal static DownloadLayoutChoice[] Choices { get; } =
    [
        new(DownloadViewMode.List, "view-list", Icons.List),
        new(DownloadViewMode.Grid, "view-grid", Icons.Grid),
        new(DownloadViewMode.Gallery, "view-gallery", Icons.Gallery),
    ];

    public override string Name => "Change view";

    public override string Title => "Downloads layout";

    public override IconInfo Icon => Icons.View;

    public DownloadLayoutPickerPage(DownloadsService service)
    {
        this._service = service;
    }

    internal static CommandContextItem CreateShortcut(DownloadsService service)
    {
        return new CommandContextItem(new DownloadLayoutPickerPage(service)) { RequestedShortcut = KeyChords.ChangeView };
    }

    public override IListItem[] GetItems()
    {
        var current = this._service.Rules.Read().View.Mode;
        return
        [
            .. Choices.Select(choice => new ListItem(
                new DownloadAction(
                    choice.Mode.ToString(), choice.Icon, () =>
                    {
                        this._service.ChangeLayout(choice.Mode);
                        return CommandResult.GoBack();
                    })) { Tags = choice.Mode == current ? [new Tag("Current view")] : [], })
        ];
    }
}
