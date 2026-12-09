// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using JPSoftworks.DownloadsExtension.Helpers;

namespace JPSoftworks.DownloadsExtension.Pages;

internal sealed partial class DownloadsSettingsPage : ContentPage, ICommandSettings
{
    private readonly DownloadSettingsManager _settings;
    private readonly DownloadViewSettingsPage _view;
    private readonly bool _sortingAndOrganizationEnabled;
    private readonly bool _reviewDownloadsEnabled;

    public override string Name => "Settings";

    public override string Title => this.Name;

    public override IconInfo Icon => Icons.Settings;

    public DownloadsSettingsPage(
        DownloadSettingsManager settings,
        DownloadViewSettingsPage view,
        bool sortingAndOrganizationEnabled,
        bool reviewDownloadsEnabled)
    {
        this._settings = settings;
        this._view = view;
        this._sortingAndOrganizationEnabled = sortingAndOrganizationEnabled;
        this._reviewDownloadsEnabled = reviewDownloadsEnabled;
    }

    IContentPage ICommandSettings.SettingsPage => this;

    public override IContent[] GetContent()
    {
        return
        [
            new MarkdownContent("## View options"),
            .. this._view.GetContent(),
            new MarkdownContent(
                (this._sortingAndOrganizationEnabled, this._reviewDownloadsEnabled) switch
                {
                    (true, true) =>
                        "## Download folders\n\nRecent downloads uses every folder. Sorting rules, cleanup, and review use the first.",
                    (true, false) => "## Download folders\n\nRecent downloads uses every folder. Sorting rules and cleanup use the first.",
                    (false, true) => "## Download folders\n\nRecent downloads uses every folder. Review uses the first.",
                    _ => "## Download folders\n\nRecent downloads uses every folder.",
                }),
            new FolderSettingsForm(this._settings),
        ];
    }
}
