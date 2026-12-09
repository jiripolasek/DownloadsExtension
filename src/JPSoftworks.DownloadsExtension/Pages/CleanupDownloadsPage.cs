// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Globalization;
using JPSoftworks.DownloadsExtension.Files;
using JPSoftworks.DownloadsExtension.Helpers;

namespace JPSoftworks.DownloadsExtension.Pages;

internal sealed partial class CleanupDownloadsPage : ListPage
{
    private readonly DownloadsService _service;
    private readonly CleanupPreviewPage _preview;

    internal CleanupDownloadsPage(DownloadsService service)
    {
        this._service = service;
        this.Name = "Clean up old downloads";
        this.Title = this.Name;
        this.Icon = Icons.Recycle;
        this._preview = new CleanupPreviewPage(service);
    }

    public override IListItem[] GetItems()
    {
        var settings = this._service.Rules.Read();
        return
        [
            new ListItem(this._preview) { Subtitle = "Review matches before sending files to the Recycle Bin" },
            new ListItem(this.EditRule(null)) { Subtitle = "Match by file extension and minimum age" },
            .. settings.CleanupRules.Select(rule => new ListItem(this.EditRule(rule))
            {
                Title = string.Join(", ", rule.Extensions),
                Subtitle = $"{rule.Days} {(rule.Days == 1 ? "day" : "days")} or older  |  "
                           + (rule.IncludeSubfolders ? "Downloads and subfolders" : "Downloads folder"),
                Section = "Cleanup rules",
                MoreCommands =
                [
                    new CommandContextItem(
                        new DownloadAction(
                            "Remove rule", Icons.Recycle, () =>
                            {
                                this.Change(current => [.. current.CleanupRules.Where(candidate => candidate.Id != rule.Id)]);
                                return DownloadAction.Toast("Cleanup rule removed.");
                            })),
                ],
            }),
        ];
    }

    private DownloadFormPage EditRule(CleanupRule? rule)
    {
        return new DownloadFormPage(
            rule is null ? "Add cleanup rule" : "Edit cleanup rule", rule is null ? Icons.Add : Icons.Rename, "Save rule", [
                new FormField(
                    "extensions", "File extensions, separated by commas", rule is null ? "" : string.Join(", ", rule.Extensions),
                    "zip, 7z"),
                new FormField("days", "Minimum age in days", rule?.Days.ToString(CultureInfo.InvariantCulture) ?? "", "30"),
                new FormField("subfolders", "Include subfolders", rule?.IncludeSubfolders == true ? "true" : "false", IsToggle: true),
            ], form =>
            {
                if (!int.TryParse(form["days"]?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var days) || days < 1)
                {
                    return DownloadAction.Toast("Enter a positive whole number of days.");
                }

                var updated = CleanupRule.Create(
                    rule?.Id ?? Guid.NewGuid(), form["extensions"]?.ToString() ?? "", days,
                    bool.TryParse(form["subfolders"]?.ToString(), out var includeSubfolders) && includeSubfolders);
                this.Change(current => rule is null
                    ? [.. current.CleanupRules, updated]
                    : [.. current.CleanupRules.Select(candidate => candidate.Id == updated.Id ? updated : candidate)]);
                return DownloadAction.Toast("Cleanup rule saved.", CommandResult.GoBack());
            });
    }

    private void Change(Func<DownloadRules, CleanupRule[]> update)
    {
        this._service.Rules.Change(current => current with { CleanupRules = update(current) });
        this.RaiseItemsChanged(0);
    }
}
