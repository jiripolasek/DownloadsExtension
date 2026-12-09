// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using JPSoftworks.DownloadsExtension.Files;
using JPSoftworks.DownloadsExtension.Helpers;

namespace JPSoftworks.DownloadsExtension.Pages;

internal sealed partial class OrganizeDownloadsPage : ListPage
{
    private readonly DownloadsService _service;
    private readonly ReviewDownloadsPage? _review;
    private readonly RulePreviewPage _preview;
    private readonly CleanupDownloadsPage _cleanup;

    internal OrganizeDownloadsPage(DownloadsService service, ReviewDownloadsPage? review)
    {
        this._service = service;
        this._review = review;
        this.Name = "Organize downloads";
        this.Title = this.Name;
        this.Id = CommandIds.Organize;
        this.Icon = Icons.Organize;
        this._preview = new RulePreviewPage(service);
        this._cleanup = new CleanupDownloadsPage(service);
    }

    public override IListItem[] GetItems()
    {
        var settings = this._service.Rules.Read();
        var automaticTitle = settings.Automatic ? "Turn off automatic sorting" : "Turn on automatic sorting";
        var automatic = new DownloadAction(
            automaticTitle, Icons.Automatic, () =>
            {
                this.Change(current => current with { Automatic = !settings.Automatic });
                return DownloadAction.Toast(settings.Automatic ? "Automatic sorting is off." : "Automatic sorting is on.");
            });
        List<IListItem> items =
        [
            .. (this._review is null
                ? Array.Empty<IListItem>()
                : [new ListItem(this._review) { Section = "Manual review", Subtitle = "Decide what to do with one file at a time" }]),
            new ListItem(this._cleanup) { Section = "Manual review", Subtitle = "Preview older files that match your cleanup rules" },
            new ListItem(this._preview) { Section = "Sorting rules", Subtitle = "See where your rules would move each file" },
            new ListItem(this.EditRule(null)) { Section = "Sorting rules", Subtitle = "Move matching file extensions to a subfolder" },
            new ListItem(automatic)
            {
                Section = "Sorting rules",
                Subtitle = settings.Automatic
                    ? "On while the Downloads extension is running"
                    : "Off. Apply rules to existing and future files in the Downloads folder",
            },
        ];

        if (this._service.Rules.LoadError is { } error)
        {
            items.Add(new ListItem(new NoOpCommand()) { Title = error });
        }

        for (var index = 0; index < settings.Rules.Length; index++)
        {
            var rule = settings.Rules[index];
            var actions = new List<IContextItem>
            {
                new CommandContextItem(
                    new DownloadAction(
                        "Remove rule", Icons.Recycle, () =>
                        {
                            this.Change(current =>
                                current with { Rules = [.. current.Rules.Where(candidate => candidate.Id != rule.Id)] });
                            return DownloadAction.Toast("Rule removed.");
                        })),
            };
            if (index > 0)
            {
                actions.Add(new CommandContextItem(this.ReorderRule(rule, -1, "Move rule up")));
            }

            if (index < settings.Rules.Length - 1)
            {
                actions.Add(new CommandContextItem(this.ReorderRule(rule, 1, "Move rule down")));
            }

            items.Add(
                new ListItem(this.EditRule(rule))
                {
                    Title = string.Join(", ", rule.Extensions),
                    Subtitle = rule.Folder,
                    Section = "Rules in priority order",
                    MoreCommands = [.. actions],
                });
        }

        return [.. items];
    }

    private DownloadFormPage EditRule(DownloadRule? rule)
    {
        return new DownloadFormPage(
            rule is null ? "Add sorting rule" : "Edit sorting rule", rule is null ? Icons.Add : Icons.Rename, "Save rule", [
                new FormField(
                    "extensions", "File extensions, separated by commas", rule is null ? "" : string.Join(", ", rule.Extensions),
                    "pdf, docx"),
                new FormField("folder", "Subfolder in Downloads", rule?.Folder ?? "", "Documents"),
            ], form =>
            {
                var updated = DownloadRule.Create(
                    rule?.Id ?? Guid.NewGuid(), form["extensions"]?.ToString() ?? "", form["folder"]?.ToString() ?? "");
                this._service.Library.ResolveDestination(updated.Folder);
                this.Change(current => current with
                {
                    Rules = rule is null
                        ? [.. current.Rules, updated]
                        : [.. current.Rules.Select(candidate => candidate.Id == updated.Id ? updated : candidate)],
                });
                return DownloadAction.Toast("Sorting rule saved.", CommandResult.GoBack());
            });
    }

    private DownloadAction ReorderRule(DownloadRule rule, int offset, string title)
    {
        return new DownloadAction(
            title, Icons.Move, () =>
            {
                this.Change(current =>
                {
                    var rules = current.Rules.ToArray();
                    var index = Array.FindIndex(rules, candidate => candidate.Id == rule.Id);
                    var destination = index + offset;
                    if (index >= 0 && destination >= 0 && destination < rules.Length)
                    {
                        (rules[index], rules[destination]) = (rules[destination], rules[index]);
                    }

                    return current with { Rules = rules };
                });
                return CommandResult.KeepOpen();
            });
    }

    private void Change(Func<DownloadRules, DownloadRules> update)
    {
        this._service.Rules.Change(update);
        this._service.RefreshSoon();
        this.RaiseItemsChanged(0);
    }
}
