// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using JPSoftworks.DownloadsExtension.Files;
using JPSoftworks.DownloadsExtension.Helpers;

namespace JPSoftworks.DownloadsExtension.Pages;

internal sealed partial class DownloadViewSettingsPage : ContentPage
{
    private static readonly string[] ViewNames = Enum.GetNames<DownloadViewMode>();
    private readonly DownloadsService _service;

    public override string Name => "View options";

    public override string Title => "Downloads view options";

    public override IconInfo Icon => Icons.View;

    public DownloadViewSettingsPage(DownloadsService service)
    {
        this._service = service;
    }

    public override IContent[] GetContent()
    {
        var settings = this._service.Rules.Read();
        var current = settings.View;
        return
        [
            new DownloadForm(
                "Apply", [
                    new FormField("layout", "Layout", current.Mode.ToString(), Choices: ViewNames),
                    new FormField("details", "Open Details automatically in List", current.ShowDetails ? "true" : "false", IsToggle: true),
                    new FormField("systemIcons", "Use Windows file icons", current.UseSystemIcons ? "true" : "false", IsToggle: true),
                    new FormField(
                        "groupNew", "Group new files at the top of Recent downloads", settings.GroupNewDownloads ? "true" : "false",
                        IsToggle: true),
                    new FormField("tagNew", "Show New tag", current.Tags.HideNew ? "false" : "true", IsToggle: true),
                    new FormField("tagFileType", "Show file type tags", current.Tags.HideFileType ? "false" : "true", IsToggle: true),
                    new FormField("tagFileSize", "Show file size tags", current.Tags.HideFileSize ? "false" : "true", IsToggle: true),
                ], form =>
                {
                    if (!Enum.TryParse<DownloadViewMode>(form["layout"]?.ToString(), out var mode) || !Enum.IsDefined(mode))
                    {
                        return DownloadAction.Toast("Choose List, Grid, or Gallery.");
                    }

                    var tags = this._service.Rules.Read().View.Tags;
                    var preferences
                        = new DownloadViewPreferences(
                            mode, form["details"]?.ToString() == "true", form["systemIcons"]?.ToString() == "true")
                        {
                            Tags = new DownloadTagVisibility(
                                ReadHiddenTag("tagNew", tags.HideNew), ReadHiddenTag("tagFileType", tags.HideFileType),
                                ReadHiddenTag("tagFileSize", tags.HideFileSize)),
                        };
                    this._service.ChangeView(preferences, bool.TryParse(form["groupNew"]?.ToString(), out var groupNew) ? groupNew : null);
                    return CommandResult.GoBack();

                    bool ReadHiddenTag(string id, bool fallback)
                    {
                        return bool.TryParse(form[id]?.ToString(), out var visible) ? !visible : fallback;
                    }
                }),
        ];
    }
}
