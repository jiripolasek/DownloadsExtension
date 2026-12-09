// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Text.Json.Nodes;
using JPSoftworks.DownloadsExtension.Files;
using JPSoftworks.DownloadsExtension.Helpers;
using JPSoftworks.DownloadsExtension.Pages;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Windows.Graphics.Imaging;

namespace JPSoftworks.DownloadsExtension.UnitTests;

[TestClass]
public sealed class DownloadOrganizationTests
{
    private static readonly DateTime Now = new(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc);
    private static readonly string[] RootItems = ["old.pdf", "new.pdf", "future.pdf", "Reports"];
    private static readonly string[] NormalizedExtensions = [".pdf", ".docx"];
    private DirectoryInfo _temp = null!;
    private DownloadLibrary _library = null!;
    private DownloadOrganizer _organizer = null!;

    [TestInitialize]
    public void CreateLibrary()
    {
        this._temp = Directory.CreateTempSubdirectory("cmdpal-downloads-");
        this._library = new DownloadLibrary(this._temp.CreateSubdirectory("Downloads").FullName);
        this._organizer = new DownloadOrganizer(this._library);
    }

    [TestCleanup]
    public void RemoveLibrary()
    {
        this._temp.Delete(recursive: true);
    }

    [TestMethod]
    public void RecentIncludesOnlyRootFilesAndUsesModifiedTime()
    {
        var now = DateTime.UtcNow;
        var old = this.WriteFile("old.pdf", time: now.AddDays(-1));
        var recent = this.WriteFile("new.pdf", time: now.AddHours(-2));
        var future = this.WriteFile("future.pdf", time: now.AddYears(10));
        this.WriteFile("Reports/extracted.pdf", time: now);
        File.SetCreationTimeUtc(old, now.AddYears(10));
        this.WriteFile("working.zip.crdownload");

        CollectionAssert.AreEquivalent(RootItems, this._library.ReadFolder(this._library.GetRoot()).Select(file => file.Name).ToArray());
        CollectionAssert.AreEqual(new[] { recent, old, future }, this._library.ReadRecent(10).Select(file => file.FullPath).ToArray());
        Assert.AreEqual(recent, this._library.ReadRecent(1).Single().FullPath);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "The text settings field persists download folders")]
    [DataRow(true, DisplayName = "The CmdPal folder list persists download folders")]
    public void FolderSettingsReplaceTheDefaultAndExposeEachConfiguredLocation(bool supportsFolderList)
    {
        var rulesPath = Path.Combine(this._temp.FullName, "rules.json");
        var primary = this._temp.CreateSubdirectory("Primary").FullName;
        var secondary = this._temp.CreateSubdirectory("Secondary").FullName;
        var defaultRoot = this._library.GetRoot();
        var rules = new RuleStore(rulesPath);
        rules.Change(settings => settings with { DownloadFolders = [primary] });
        using var provider = new DownloadsCommandsProvider(this._library, rules, supportsFolderList: supportsFolderList);
        var commands = provider.TopLevelCommands();
        var settings = provider.Settings!.SettingsPage;
        Assert.AreEqual("Settings", settings.Title);
        Assert.AreSame(settings, ((ICommandContextItem)commands[0].MoreCommands[0]).Command);
        Assert.IsFalse(commands.Any(item => item.Title == "Download folders"));
        var (form, body) = settings.GetContent().OfType<IFormContent>()
            .Select(form => (Form: form, Body: JsonNode.Parse(form.TemplateJson)!["body"]!.AsArray())).Single(candidate =>
                candidate.Body.Any(field => field?["id"]?.GetValue<string>() == "folders"));
        var field = body.Single()!;
        var value = field["value"]!.GetValue<string>();
        if (supportsFolderList)
        {
            Assert.AreEqual("Input.CommandPalette.FilePathList", field["type"]!.GetValue<string>());
            Assert.IsFalse(field["allowFiles"]!.GetValue<bool>());
            Assert.IsTrue(field["allowFolders"]!.GetValue<bool>());
            Assert.AreEqual(primary, JsonNode.Parse(value)!.AsArray().Single()!["value"]!.GetValue<string>());
        }
        else
        {
            Assert.AreEqual("Input.Text", field["type"]!.GetValue<string>());
            Assert.AreEqual(primary, value);
            Assert.IsTrue(field["isMultiline"]!.GetValue<bool>());
        }

        Assert.AreEqual(CommandResultKind.ShowToast, SubmitFolders(primary, secondary, primary + "\\").Kind);
        Assert.AreEqual(primary, this._library.GetRoot());
        string[] configured = [primary, secondary];
        CollectionAssert.AreEqual(configured, new RuleStore(rulesPath).Read().DownloadFolders);
        var browse = (IListPage)commands[1].Command;
        CollectionAssert.AreEquivalent(
            configured, browse.GetItems().OfType<DownloadListItem>().Select(item => item.Entry.FullPath).ToArray());
        Assert.ThrowsExactly<ArgumentException>(() => this._library.EnsureInside(defaultRoot));

        Assert.AreEqual(CommandResultKind.ShowToast, SubmitFolders("relative").Kind);
        CollectionAssert.AreEqual(configured, new RuleStore(rulesPath).Read().DownloadFolders);
        Assert.AreEqual(CommandResultKind.ShowToast, SubmitFolders().Kind);
        Assert.AreEqual(defaultRoot, this._library.GetRoot());
        Assert.IsEmpty(new RuleStore(rulesPath).Read().DownloadFolders);

        ICommandResult SubmitFolders(params string[] paths)
        {
            var input = supportsFolderList
                ? new JsonArray(paths.Select(path => (JsonNode)new JsonObject { ["value"] = path }).ToArray()).ToJsonString()
                : string.Join(Environment.NewLine, paths);
            return form.SubmitForm(new JsonObject { ["folders"] = input }.ToJsonString(), "");
        }
    }

    [TestMethod]
    public void SecondaryFoldersContributeToRecentAndKeepTheirOwnFileDestinations()
    {
        var primaryFile = this.WriteFile("primary.zip");
        var secondary = this._temp.CreateSubdirectory("Other downloads").FullName;
        var initial = Path.Combine(secondary, "existing.txt");
        File.WriteAllText(initial, "existing");
        var nested = Directory.CreateDirectory(Path.Combine(secondary, "Extracted"));
        File.WriteAllText(Path.Combine(nested.FullName, "nested.txt"), "extracted");
        using var service = new DownloadsService(this._library, new RuleStore(Path.Combine(this._temp.FullName, "rules.json")));
        service.ChangeLocations([this._library.GetRoot(), secondary]);
        Assert.IsTrue(SpinWait.SpinUntil(() => service.Recent?.Entries.Length == 2, TimeSpan.FromSeconds(10)));
        Assert.AreEqual(0, service.Recent!.UnseenCount);
        string[] initialEntries = [primaryFile, initial];
        CollectionAssert.AreEquivalent(initialEntries, service.Recent.Entries.Select(item => item.FullPath).ToArray());

        var incoming = Path.Combine(secondary, "incoming.txt");
        File.WriteAllText(incoming, "incoming");
        File.SetLastWriteTimeUtc(incoming, DateTime.UtcNow);
        Assert.IsTrue(SpinWait.SpinUntil(() => service.Recent?.UnseenCount == 1, TimeSpan.FromSeconds(10)));
        Assert.AreEqual(incoming, this._library.ReadRecent(1).Single().FullPath);
        var entry = service.Recent!.Entries.Single(item => item.FullPath == incoming);
        Assert.IsTrue(service.IsUnseen(entry));
        service.MarkSeen(entry);
        Assert.AreEqual(0, service.Recent.UnseenCount);
        Assert.IsTrue(service.Organizer.Move(entry, "Done"));
        Assert.IsTrue(File.Exists(Path.Combine(secondary, "Done", "incoming.txt")));
        Assert.IsFalse(File.Exists(Path.Combine(this._library.GetRoot(), "Done", "incoming.txt")));
    }

    [TestMethod]
    public void RulesUseFirstMatchAndSkipYoungModifiedPartialAndNestedFiles()
    {
        var boundary = Now - DownloadOrganizer.MinimumAge;
        var ready = this.WriteFile("ready.PDF", time: boundary);
        this.WriteFile("new.pdf", time: boundary.AddSeconds(1));
        var modified = this.WriteFile("modified.pdf", time: boundary.AddMinutes(-1));
        File.SetLastWriteTimeUtc(modified, boundary.AddSeconds(1));
        this.WriteFile("current.crdownload", time: boundary);
        this.WriteFile("subfolder/nested.pdf", time: boundary);
        DownloadRule[] rules =
        [
            DownloadRule.Create(Guid.NewGuid(), "PDF, crdownload, .pdf", "Documents/PDF"),
            DownloadRule.Create(Guid.NewGuid(), "pdf", "Other"),
        ];

        var plan = this._organizer.Plan(rules, Now);

        Assert.AreEqual(ready, plan.Single().Source.FullPath);
        Assert.AreEqual(Path.Combine("Documents", "PDF"), plan[0].Folder);
        Assert.IsTrue(File.Exists(ready));
        Assert.IsFalse(Directory.Exists(Path.Combine(this._library.GetRoot(), "Documents")));
    }

    [TestMethod]
    public void ApplyPreservesConflictsAndDefersActiveWriters()
    {
        var original = this.WriteFile("report.pdf", "original");
        var conflict = this.WriteFile("Documents/report.pdf", "existing");
        var writing = this.WriteFile("writing.pdf");
        var ready = this.WriteFile("ready.pdf");
        var plan = this._organizer.Plan([DownloadRule.Create(Guid.NewGuid(), "pdf", "Documents")], Now);

        using (File.Open(writing, FileMode.Open, FileAccess.Write, FileShare.Read | FileShare.Write | FileShare.Delete))
        {
            Assert.AreEqual(1, this._organizer.Apply(plan));
        }

        Assert.AreEqual("original", File.ReadAllText(original));
        Assert.AreEqual("existing", File.ReadAllText(conflict));
        Assert.IsTrue(File.Exists(writing));
        Assert.IsFalse(File.Exists(ready));
        Assert.AreEqual("test data", File.ReadAllText(Path.Combine(this._library.GetRoot(), "Documents", "ready.pdf")));
        Assert.AreEqual(1, this._organizer.Apply(this._organizer.Plan([DownloadRule.Create(Guid.NewGuid(), ".pdf", "Documents")], Now)));
    }

    [TestMethod]
    public void ApplySkipsAFileModifiedAfterPreview()
    {
        var original = this.WriteFile("report.pdf");
        var plan = this._organizer.Plan([DownloadRule.Create(Guid.NewGuid(), "pdf", "Documents")], Now);
        File.AppendAllText(original, " updated");

        Assert.AreEqual(0, this._organizer.Apply(plan));
        Assert.AreEqual("test data updated", File.ReadAllText(original));
        Assert.IsFalse(Directory.Exists(Path.Combine(this._library.GetRoot(), "Documents")));
    }

    [TestMethod]
    public void BrowseLoadsRowsInBatchesAndRetainsExistingRows()
    {
        for (var index = 0; index < 70; index++)
        {
            this.WriteFile($"Report {index}.pdf");
        }

        using var service = new DownloadsService(this._library, new RuleStore(Path.Combine(this._temp.FullName, "rules.json")));
        var page = new DownloadsPage(service, "Downloads", this._library.GetRoot());
        var first = page.GetItems().OfType<DownloadListItem>().ToArray();
        Assert.HasCount(32, first);
        Assert.IsTrue(page.HasMoreItems);

        page.LoadMore();
        var second = page.GetItems().OfType<DownloadListItem>().ToArray();
        Assert.HasCount(64, second);
        CollectionAssert.AreEqual(first, second.Take(first.Length).ToArray());
        Assert.IsTrue(page.HasMoreItems);

        page.LoadMore();
        Assert.HasCount(70, [.. page.GetItems().OfType<DownloadListItem>()]);
        Assert.IsFalse(page.HasMoreItems);
    }

    [TestMethod]
    public void ExpiredBrowseCacheReloadsOnDemandAndReusesLiveRows()
    {
        this.WriteFile("Original.pdf");
        using var service = new DownloadsService(this._library, new RuleStore(Path.Combine(this._temp.FullName, "rules.json")));
        var page = new DownloadsPage(service, "Downloads", this._library.GetRoot());
        var original = page.GetItems().OfType<DownloadListItem>().Single();

        page.ExpireCache(long.MaxValue);
        this.WriteFile("Arrived.pdf");
        page.RefreshIfLoaded();
        this.WriteFile("Latest.pdf");

        var restored = page.GetItems().OfType<DownloadListItem>().ToArray();
        string[] titles = ["Original.pdf", "Arrived.pdf", "Latest.pdf"];
        CollectionAssert.AreEquivalent(titles, restored.Select(item => item.Title).ToArray());
        Assert.AreSame(original, restored.Single(item => item.Title == "Original.pdf"));
    }

    [TestMethod]
    public async Task RecentGroupsNewFilesAndDockBadgeUpdatesAfterTheCacheExpires()
    {
        var seen = this.WriteFile("A seen.pdf", time: Now);
        var path = Path.Combine(this._temp.FullName, "rules.json");
        File.WriteAllText(path, """{"Automatic":false,"Rules":[],"View":{"Mode":0,"ShowDetails":true}}""");
        var rules = new RuleStore(path);
        Assert.IsTrue(rules.Read().GroupNewDownloads);
        using var service = new DownloadsService(this._library, rules, sortingAndOrganizationEnabled: true);
        var recent = new DownloadsPage(service, "Recent downloads", recentLimit: DownloadsService.RecentLimit);
        var dockPage = new DownloadsPage(service, "Recent downloads", recentLimit: DownloadsService.RecentLimit);
        var dock = new RecentDownloadsItem(dockPage, service);
        var initialized = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var noticed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.UnseenChanged += () =>
        {
            dock.UpdateBadge();
            if (dock.Subtitle == "1 new download")
            {
                noticed.TrySetResult();
            }
        };
        service.Changed += () =>
        {
            recent.RefreshIfLoaded();
            dockPage.RefreshIfLoaded();
            initialized.TrySetResult();
        };
        service.RefreshSoon();
        await initialized.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(seen, recent.GetItems().OfType<DownloadListItem>().Single().Entry.FullPath);
        recent.Filters!.CurrentFilterId = DownloadSort.NameOrder;
        recent.ExpireCache(long.MaxValue);

        var unseen = this.WriteFile("Z unread.pdf", time: Now.AddDays(-2));
        await noticed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var grouped = recent.GetItems();
        string[] sections = ["New", "Seen"];
        CollectionAssert.AreEqual(sections, grouped.OfType<Separator>().Select(item => item.Section).ToArray());
        CollectionAssert.AreEqual(new[] { unseen, seen }, grouped.OfType<DownloadListItem>().Select(item => item.Entry.FullPath).ToArray());
        Assert.AreEqual("New", dockPage.GetItems().OfType<Separator>().First().Section);
        Assert.AreEqual(unseen, dockPage.GetItems().OfType<DownloadListItem>().First().Entry.FullPath);
        dockPage.UpdateSearchText("", "A seen");
        Assert.AreEqual(seen, dockPage.GetItems().OfType<DownloadListItem>().Single().Entry.FullPath);
        Assert.AreEqual(2, recent.GetItems().OfType<DownloadListItem>().Count());
        dockPage.UpdateSearchText("A seen", "");

        var recentRow = grouped.OfType<DownloadListItem>().First();
        var dockRow = dockPage.GetItems().OfType<DownloadListItem>().First();
        Assert.AreEqual("New", recentRow.Tags.Single().Text);
        Assert.AreEqual("New", dockRow.Tags.Single().Text);
        var options = new DownloadViewSettingsPage(service);
        Assert.AreEqual(
            CommandResultKind.GoBack,
            options.GetContent().OfType<DownloadForm>().Single()
                .SubmitForm("""{"layout":"List","details":"true","tagNew":false,"tagFileSize":true}""").Kind);
        Assert.AreSame(recentRow, recent.GetItems().OfType<DownloadListItem>().First());
        Assert.AreSame(dockRow, dockPage.GetItems().OfType<DownloadListItem>().First());
        Assert.AreEqual("9 B", recentRow.Tags.Single().Text);
        Assert.AreEqual("9 B", dockRow.Tags.Single().Text);
        Assert.AreEqual("New", recent.GetItems().OfType<Separator>().First().Section);
        Assert.AreEqual("1 new download", dock.Subtitle);

        Assert.AreEqual(
            CommandResultKind.GoBack,
            options.GetContent().OfType<DownloadForm>().Single().SubmitForm("""{"layout":"List","details":"true","tagFileSize":false}""")
                .Kind);
        service.ChangeLayout(DownloadViewMode.Grid);
        Assert.AreEqual(new DownloadTagVisibility(true, true, true), new RuleStore(path).Read().View.Tags);
        Assert.IsEmpty(recentRow.Tags);
        Assert.IsEmpty(dockRow.Tags);

        Assert.AreEqual(
            CommandResultKind.GoBack,
            options.GetContent().OfType<DownloadForm>().Single()
                .SubmitForm("""{"layout":"List","details":"true","tagNew":true,"tagFileType":true}""").Kind);
        string[] enabledTags = ["New", "PDF"];
        CollectionAssert.AreEqual(enabledTags, recentRow.Tags.Select(tag => tag.Text).ToArray());
        Assert.AreEqual(new DownloadTagVisibility(false, false, true), new RuleStore(path).Read().View.Tags);

        service.ChangeView(rules.Read().View, groupNewDownloads: false);
        Assert.IsFalse(new RuleStore(path).Read().GroupNewDownloads);
        Assert.IsEmpty(recent.GetItems().OfType<Separator>().ToArray());
        Assert.AreEqual(seen, recent.GetItems().OfType<DownloadListItem>().First().Entry.FullPath);
        Assert.IsFalse(dockPage.GetItems().OfType<Separator>().Any(item => item.Section == "New"));

        service.ChangeView(rules.Read().View, groupNewDownloads: true);
        service.MarkSeen(this._library.ReadFile(unseen)!);
        Assert.IsEmpty(recent.GetItems().OfType<Separator>().ToArray());
        Assert.AreEqual(string.Empty, dock.Subtitle);
    }

    [TestMethod]
    public void RenameAndMovePreserveContentsAndRecentOnlyShowsRootFiles()
    {
        var original = this.WriteFile("report.pdf");
        var entry = this._library.ReadRecent(10).Single();

        Assert.IsTrue(this._organizer.Rename(entry, "Report.PDF"));
        Assert.AreEqual("Report.PDF", this._library.ReadRecent(10).Single().Name);
        Assert.IsTrue(this._organizer.Move(this._library.ReadRecent(10).Single(), "Documents/Reports"));

        Assert.IsEmpty(this._library.ReadRecent(10));
        var target = Path.Combine(this._library.GetRoot(), "Documents", "Reports");
        var moved = this._library.ReadFolder(target).Single();
        Assert.AreEqual(Path.Combine(target, "Report.PDF"), moved.FullPath);
        Assert.AreEqual(entry.CreatedUtc, moved.CreatedUtc);
        Assert.AreEqual("test data", File.ReadAllText(moved.FullPath));
        Assert.IsFalse(File.Exists(original));

        Assert.IsTrue(this._organizer.Move(moved, ""));
        Assert.AreEqual(Path.Combine(this._library.GetRoot(), "Report.PDF"), this._library.ReadRecent(10).Single().FullPath);
    }

    [TestMethod]
    [DataRow("..\\Outside")]
    [DataRow("Nested/../Outside")]
    [DataRow("C:Outside")]
    [DataRow("Nested/NUL.txt")]
    public void RuleDestinationsRejectTraversalAndInvalidNames(string folder)
    {
        Assert.ThrowsExactly<ArgumentException>(() => DownloadRule.Create(Guid.NewGuid(), "pdf", folder));
    }

    [TestMethod]
    public void RulesPersistAndAnUnreadableRuleFileKeepsAutomaticSortingOff()
    {
        var path = Path.Combine(this._temp.FullName, "config", "rules.json");
        var store = new RuleStore(path);
        var rule = DownloadRule.Create(Guid.NewGuid(), "PDF, .docx", "Documents");
        Assert.IsFalse(store.Read().Automatic);

        var cleanup = CleanupRule.Create(Guid.NewGuid(), "ZIP", 30, true);
        store.Change(_ => new DownloadRules(true, [rule]) { CleanupRules = [cleanup] });
        var reloaded = new RuleStore(path).Read();
        Assert.IsTrue(reloaded.Automatic);
        Assert.AreEqual(rule.Id, reloaded.Rules.Single().Id);
        Assert.AreEqual("Documents", reloaded.Rules[0].Folder);
        CollectionAssert.AreEqual(NormalizedExtensions, reloaded.Rules[0].Extensions);
        var savedCleanup = reloaded.CleanupRules.Single();
        Assert.AreEqual(cleanup.Id, savedCleanup.Id);
        Assert.AreEqual(".zip", savedCleanup.Extensions.Single());
        Assert.AreEqual(30, savedCleanup.Days);
        Assert.IsTrue(savedCleanup.IncludeSubfolders);

        File.WriteAllText(path, "{\"Automatic\":true,\"Rules\":null}");
        var invalid = new RuleStore(path);
        Assert.IsFalse(invalid.Read().Automatic);
        Assert.IsNotNull(invalid.LoadError);
    }

    [TestMethod]
    public void ExistingSortingSettingsLoadWithNoCleanupRules()
    {
        var path = Path.Combine(this._temp.FullName, "rules.json");
        File.WriteAllText(
            path, """
                  {
                      "Automatic": true,
                      "Rules": [{
                          "Id": "e3ec8f4b-5ca6-46ce-98ee-80200f5d1555",
                          "Extensions": [".pdf"],
                          "Folder": "Reports"
                      }]
                  }
                  """);

        var store = new RuleStore(path);
        Assert.IsTrue(store.Read().Automatic);
        Assert.AreEqual("Reports", store.Read().Rules.Single().Folder);
        Assert.IsEmpty(store.Read().CleanupRules);
        Assert.IsNull(store.LoadError);
    }

    [TestMethod]
    public void CleanupMatchesZipAgeAndSubfolderScopeWithoutChangingFiles()
    {
        var cutoff = Now.AddDays(-30);
        var expired = this.WriteFile("expired.ZIP", time: cutoff);
        var nested = this.WriteFile("Archives/nested.zip", time: cutoff.AddDays(-1));
        var updated = this.WriteFile("updated.zip", time: cutoff.AddDays(-1));
        File.SetLastWriteTimeUtc(updated, cutoff.AddSeconds(1));
        var copied = this.WriteFile("copied.zip", time: cutoff.AddSeconds(1));
        File.SetLastWriteTimeUtc(copied, cutoff.AddDays(-1));
        var other = this.WriteFile("old.7z", time: cutoff.AddDays(-1));
        var partial = this.WriteFile("incomplete.zip.part", time: cutoff.AddDays(-1));

        var rule = CleanupRule.Create(Guid.NewGuid(), "zip", 30, false);
        Assert.AreEqual(expired, this._organizer.PlanCleanup([rule], Now).Single().FullPath);
        var recursiveRule = rule with { IncludeSubfolders = true };
        CollectionAssert.AreEqual(
            new[] { nested, expired }, this._organizer.PlanCleanup([rule, recursiveRule], Now).Select(file => file.FullPath).ToArray());
        foreach (var path in new[] { expired, nested, updated, copied, other, partial })
        {
            Assert.IsTrue(File.Exists(path), path);
        }
    }

    [TestMethod]
    public void CleanupOnlyHandsUnchangedFilesFromThePreviewToTheRecycleOperation()
    {
        var expired = Now.AddDays(-60);
        var ready = this.WriteFile("ready.zip", time: expired);
        var updated = this.WriteFile("updated.zip", time: expired);
        var writing = this.WriteFile("writing.zip", time: expired);
        var plan = this._organizer.PlanCleanup([CleanupRule.Create(Guid.NewGuid(), ".zip", 30, false)], Now);
        File.AppendAllText(updated, " changed");
        var added = this.WriteFile("added.zip", time: expired);
        var requested = new List<string>();
        using (File.Open(writing, FileMode.Open, FileAccess.Write, FileShare.Read | FileShare.Write | FileShare.Delete))
        {
            Assert.AreEqual(
                1, this._organizer.ApplyCleanup(
                    plan, path =>
                    {
                        requested.Add(path);
                        return true;
                    }, () => true));
        }

        Assert.AreEqual(ready, requested.Single());
        Assert.IsTrue(File.Exists(updated));
        Assert.IsTrue(File.Exists(writing));
        Assert.IsTrue(File.Exists(added));
    }

    [TestMethod]
    public void CleanupStopsAfterTheShellCancelsAnOperation()
    {
        var first = this.WriteFile("first.zip", time: Now.AddDays(-60));
        this.WriteFile("second.zip", time: Now.AddDays(-40));
        var plan = this._organizer.PlanCleanup([CleanupRule.Create(Guid.NewGuid(), "zip", 30, false)], Now);
        var requested = new List<string>();

        Assert.AreEqual(
            0, this._organizer.ApplyCleanup(
                plan, path =>
                {
                    requested.Add(path);
                    return false;
                }, () => true));

        Assert.AreEqual(first, requested.Single());
    }

    [TestMethod]
    public async Task WatcherFindsCompletedDownloadsAfterStartup()
    {
        var partial = this.WriteFile("transferring.zip.crdownload");
        var finished = Path.Combine(this._library.GetRoot(), "transferring.zip");
        using var service = new DownloadsService(this._library, new RuleStore(Path.Combine(this._temp.FullName, "rules.json")));
        var initial = new TaskCompletionSource<RecentDownloads>(TaskCreationOptions.RunContinuationsAsynchronously);
        var updated = new TaskCompletionSource<RecentDownloads>(TaskCreationOptions.RunContinuationsAsynchronously);
        service.Changed += () =>
        {
            if (service.Recent is { } recent)
            {
                initial.TrySetResult(recent);
                if (recent.Entries.Any(entry => entry.FullPath == finished))
                {
                    updated.TrySetResult(recent);
                }
            }
        };

        service.RefreshSoon();
        Assert.IsEmpty((await initial.Task.WaitAsync(TimeSpan.FromSeconds(10))).Entries);

        File.Move(partial, finished);

        var snapshot = await updated.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(finished, snapshot.Entries.Single().FullPath);
        Assert.AreEqual(1, snapshot.UnseenCount);
    }

    [TestMethod]
    public async Task DisabledOrganizationDoesNotRunSavedAutomaticRules()
    {
        var source = this.WriteFile("report.pdf", time: DateTime.UtcNow.AddMinutes(-5));
        var target = Path.Combine(this._library.GetRoot(), "Documents", "report.pdf");
        var store = new RuleStore(Path.Combine(this._temp.FullName, "rules.json"));
        store.Change(settings => settings with { Automatic = true, Rules = [DownloadRule.Create(Guid.NewGuid(), "pdf", "Documents")], });
        using var service = new DownloadsService(this._library, store);
        var refreshed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.Changed += () => refreshed.TrySetResult();
        service.RefreshSoon();
        await refreshed.Task.WaitAsync(TimeSpan.FromSeconds(15));

        Assert.IsTrue(File.Exists(source));
        Assert.IsFalse(File.Exists(target));
        Assert.IsTrue(store.Read().Automatic);
        Assert.HasCount(1, store.Read().Rules);
    }

    [TestMethod]
    public void DisabledOrganizationKeepsSortAndLayoutOptions()
    {
        using var provider = new DownloadsCommandsProvider(this._library, new RuleStore(Path.Combine(this._temp.FullName, "rules.json")));
        var commands = provider.TopLevelCommands();
        Assert.IsFalse(commands.Any(item => item.Title == "Organize downloads"));
        var browseItem = commands.Single(item => item.Title == "Browse download folders");
        Assert.IsFalse(browseItem.MoreCommands.OfType<ICommandContextItem>().Any(item => item.Command.Name == "Organize downloads"));
        Assert.IsFalse(commands.Any(item => item.Title == "Review downloads"));
        Assert.IsFalse(browseItem.MoreCommands.OfType<ICommandContextItem>().Any(item => item.Command.Name == "Review downloads"));
        var browse = (DownloadsPage)browseItem.Command;
        var filters = browse.Filters!.GetFilters().OfType<IFilter>().Select(item => item.Id).ToArray();
        string[] expectedFilters =
        [
            "date", DownloadSort.OldestOrder, DownloadSort.NameOrder, DownloadSort.SizeOrder, "view-list", "view-grid", "view-gallery",
        ];
        CollectionAssert.AreEqual(expectedFilters, filters);
        browse.Filters.CurrentFilterId = DownloadSort.NameOrder;
        Assert.AreEqual(DownloadSort.NameOrder, browse.Filters.CurrentFilterId);
        browse.Filters.CurrentFilterId = "view-grid";
        Assert.AreEqual(DownloadSort.NameOrder, browse.Filters.CurrentFilterId);
        Assert.AreEqual("View as grid (current)", browse.Filters.GetFilters().OfType<IFilter>().Single(filter => filter.Id == "view-grid").Name);
        Assert.IsInstanceOfType<IMediumGridLayout>(browse.GridProperties);
    }

    [TestMethod]
    public void OrganizationDoesNotExposeReviewWhenOnlyOrganizationIsEnabled()
    {
        using var provider = new DownloadsCommandsProvider(
            this._library, new RuleStore(Path.Combine(this._temp.FullName, "rules.json")), sortingAndOrganizationEnabled: true,
            reviewDownloadsEnabled: false);
        var commands = provider.TopLevelCommands();
        Assert.IsFalse(commands.Any(item => item.Title == "Review downloads"));
        var organize = (IListPage)commands.Single(item => item.Title == "Organize downloads").Command;
        Assert.IsFalse(organize.GetItems().Any(item => item.Title == "Review downloads"));
        Assert.IsTrue(organize.GetItems().Any(item => item.Title == "Clean up old downloads"));
    }

    [TestMethod]
    public async Task BackgroundSortingMovesReadyFilesOnlyAfterItIsEnabled()
    {
        var source = this.WriteFile("report.pdf", time: DateTime.UtcNow.AddMinutes(-5));
        var oldArchive = this.WriteFile("old.zip", time: DateTime.UtcNow.AddDays(-60));
        var target = Path.Combine(this._library.GetRoot(), "Documents", "report.pdf");
        var store = new RuleStore(Path.Combine(this._temp.FullName, "rules.json"));
        store.Change(settings => settings with
        {
            Rules = [DownloadRule.Create(Guid.NewGuid(), "pdf", "Documents")],
            CleanupRules = [CleanupRule.Create(Guid.NewGuid(), "zip", 30, false)],
        });
        using var service = new DownloadsService(this._library, store, sortingAndOrganizationEnabled: true);
        var firstScan = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var moved = new TaskCompletionSource<RecentDownloads>(TaskCreationOptions.RunContinuationsAsynchronously);
        service.Changed += () =>
        {
            firstScan.TrySetResult();
            if (service.Recent is { } recent && File.Exists(target))
            {
                moved.TrySetResult(recent);
            }
        };
        service.RefreshSoon();
        await firstScan.Task.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.IsTrue(File.Exists(source));
        Assert.IsFalse(File.Exists(target));

        store.Change(settings => settings with { Automatic = true });
        service.RefreshSoon();
        var snapshot = await moved.Task.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.AreEqual(oldArchive, snapshot.Entries.Single().FullPath);
        Assert.IsFalse(File.Exists(source));
        Assert.AreEqual("test data", File.ReadAllText(target));
        Assert.IsTrue(File.Exists(oldArchive));
    }

    [TestMethod]
    public async Task ProviderExposesBrowseRecentOrganizeAndARecentDockPage()
    {
        this.WriteFile("A.pdf");
        this.WriteFile("B.zip");
        for (var index = 0; index < 8; index++)
        {
            this.WriteFile($"Older {index}.txt", time: Now.AddDays(-index - 1));
        }

        using var provider = new DownloadsCommandsProvider(
            this._library, new RuleStore(Path.Combine(this._temp.FullName, "rules.json")), sortingAndOrganizationEnabled: true,
            reviewDownloadsEnabled: true);
        var commands = provider.TopLevelCommands();
        Assert.AreEqual(8, commands.Length);
        Assert.AreEqual("Downloads", commands[0].Title);
        Assert.AreEqual("Recent downloads", ((IListPage)commands[0].Command).Title);
        Assert.AreEqual("Browse download folders", commands[1].Title);
        Assert.IsInstanceOfType<DownloadsPage>(commands[1].Command);
        var browse = (DownloadsPage)commands[1].Command;
        browse.UpdateSearchText("", "zip");
        Assert.AreEqual("B.zip", browse.GetItems().OfType<DownloadListItem>().Single().Title);
        Assert.AreEqual("Organize downloads", commands[2].Title);
        Assert.AreEqual("Review downloads", commands[3].Title);
        Assert.IsInstanceOfType<IContentPage>(commands[3].Command);
        string[] latestCommands = ["Copy latest download", "Copy path to latest download", "Open latest download", "Show latest download"];
        CollectionAssert.AreEqual(latestCommands, commands.Skip(4).Take(4).Select(command => command.Title).ToArray());
        Assert.AreEqual(4, commands.Skip(4).Take(4).Select(command => command.Command.Id).Distinct().Count());

        var band = provider.GetDockBands().Single();
        Assert.AreEqual("Recent downloads", band.Title);
        Assert.AreEqual("com.jpsoftworks.cmdpal.downloads.recent", commands[0].Command.Id);
        Assert.AreEqual("com.jpsoftworks.cmdpal.downloads.dock", band.Command.Id);
        Assert.IsInstanceOfType<IExtendedAttributesProvider>(commands[0]);
        var pinAttributes = ((IExtendedAttributesProvider)commands[0]).GetProperties();
        Assert.AreEqual(band.Command.Id, pinAttributes["Microsoft.CommandPalette.DockCommandId"]);
        Assert.IsInstanceOfType<IListPage>(band.Command);
        var dockButton = ((IListPage)band.Command).GetItems().Single();
        Assert.AreEqual(commands[0].Title, dockButton.Title);
        Assert.IsInstanceOfType<DownloadsPage>(dockButton.Command);
        Assert.AreNotSame(commands[0].Command, dockButton.Command);
        CollectionAssert.AreEqual(commands[0].MoreCommands, dockButton.MoreCommands);

        var actions = commands[0].MoreCommands.Cast<ICommandContextItem>().ToArray();
        string[] expectedActions = ["Settings", "Browse folders", "Mark all as seen", "Refresh Downloads"];
        CollectionAssert.AreEqual(expectedActions, actions.Select(action => action.Title).ToArray());
        var browseActions = commands[1].MoreCommands.OfType<ICommandContextItem>().ToArray();
        string[] expectedBrowseActions =
        [
            "Open primary download folder", "Review downloads", "Organize downloads", "Settings", "Refresh Downloads",
        ];
        CollectionAssert.AreEqual(expectedBrowseActions, browseActions.Select(action => action.Title).ToArray());
        Assert.AreSame(actions[^1], browseActions[^1]);
        var browseShortcut = actions[1];
        Assert.AreEqual((int)Windows.System.VirtualKey.B, browseShortcut.RequestedShortcut.Vkey);
        Assert.AreEqual(Windows.System.VirtualKeyModifiers.Menu, browseShortcut.RequestedShortcut.Modifiers);
        Assert.AreSame(browse, browseShortcut.Command);

        var recentPage = (DownloadsPage)commands[0].Command;
        var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        recentPage.ItemsChanged += (_, _) =>
        {
            if (!recentPage.IsLoading)
            {
                loaded.TrySetResult();
            }
        };

        recentPage.GetItems();
        if (recentPage.IsLoading)
        {
            await loaded.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }

        var recentItems = recentPage.GetItems().OfType<DownloadListItem>().ToArray();
        var dockItems = ((IListPage)dockButton.Command).GetItems().OfType<DownloadListItem>().ToArray();
        Assert.HasCount(10, recentItems);
        CollectionAssert.AreEqual(recentItems.Select(item => item.Title).ToArray(), dockItems.Select(item => item.Title).ToArray());
        Assert.IsTrue(recentItems.All(item => item.Subtitle.Length == 0));
        Assert.IsTrue(dockItems.All(item => item.Subtitle.Length == 0));
        Assert.AreSame(browseShortcut, recentItems[0].MoreCommands.First());
        Assert.AreSame(browseShortcut, dockItems[0].MoreCommands.First());
        var emptyContent = recentPage.EmptyContent;
        Assert.IsNotNull(emptyContent);
        Assert.AreSame(browseShortcut, emptyContent.MoreCommands.First());
    }

    [TestMethod]
    public void HomeAndDockArtworkIsSeparateFromContextMenuGlyphs()
    {
        using var provider = new DownloadsCommandsProvider(
            this._library, new RuleStore(Path.Combine(this._temp.FullName, "rules.json")), sortingAndOrganizationEnabled: true,
            reviewDownloadsEnabled: true);
        var home = provider.TopLevelCommands().ToDictionary(item => item.Title);
        var band = provider.GetDockBands().Single();
        var dock = ((IListPage)band.Command).GetItems().Single();

        AssertArtwork(provider.Icon, "Extension.png");
        AssertArtwork(home["Downloads"].Icon, "DownloadFolder_Empty.svg");
        AssertArtwork(home["Browse download folders"].Icon, "Browse.svg");
        AssertArtwork(home["Organize downloads"].Icon, "Organize.svg");
        AssertArtwork(home["Review downloads"].Icon, "Walk.svg");
        AssertArtwork(home["Copy latest download"].Icon, "Copy.svg");
        AssertArtwork(home["Copy path to latest download"].Icon, "CopyPath.svg");
        AssertArtwork(home["Open latest download"].Icon, "OpenFile.svg");
        AssertArtwork(home["Show latest download"].Icon, "OpenFolder.svg");
        AssertArtwork(band.Icon, "DownloadFolder_Empty.svg");
        AssertArtwork(dock.Icon, "DownloadFolder_Empty.svg");
        Assert.AreEqual("\uE805", home["Review downloads"].Command.Icon.Light.Icon);
        Assert.AreEqual("\uE8A7", home["Show latest download"].Command.Icon.Light.Icon);

        foreach (var item in home.Values.Append(dock))
        {
            if (item.Title == "Downloads")
            {
                AssertArtwork(item.Command.Icon, "DownloadFolder_Empty.svg");
            }
            else
            {
                AssertGlyph(item.Command.Icon, item.Title);
            }

            foreach (var action in item.MoreCommands.OfType<ICommandContextItem>())
            {
                AssertGlyph(action.Icon ?? action.Command.Icon, action.Title);
            }
        }

        static void AssertArtwork(IIconInfo? icon, string file)
        {
            Assert.IsNotNull(icon, file);
            var path = Path.Combine(AppContext.BaseDirectory, "Assets", file);
            Assert.AreEqual(path, new Uri(icon.Light.Icon).LocalPath);
            Assert.AreEqual(path, new Uri(icon.Dark.Icon).LocalPath);
            Assert.IsTrue(File.Exists(path), path);
        }

        static void AssertGlyph(IIconInfo icon, string title)
        {
            Assert.IsTrue(icon.Light.Icon is [>= '\uE000' and <= '\uF8FF'], title);
            Assert.IsTrue(icon.Dark.Icon is [>= '\uE000' and <= '\uF8FF'], title);
        }
    }

    [TestMethod]
    [DataRow(null, null, false, DisplayName = "Unknown host uses the fallback preview")]
    [DataRow("0.0.1.0", "JPSoftworks.DownloadsExtension.UnitTests.dll", false, DisplayName = "Development host without IDetails2")]
    [DataRow("0.0.1.0", "Microsoft.CommandPalette.Extensions.winmd", true, DisplayName = "Development host with IDetails2")]
    [DataRow("0.13.3290.0", null, false, DisplayName = "CmdPal 0.13 uses the fallback preview")]
    [DataRow("0.14.0.0", null, true, DisplayName = "CmdPal 0.14 uses the inline preview")]
    [DataRow("0.15.0.0", null, true, DisplayName = "Newer hosts use the inline preview")]
    public void DownloadImageDetailsUsesThePreviewSupportedByTheHost(string? version, string? contract, bool inline)
    {
        var imagePath = this.WriteFile("figure.png");
        this.WriteFile("document.pdf");
        var rules = new RuleStore(Path.Combine(this._temp.FullName, "rules.json"));
        var host = new CmdPalHost(version is null ? null : Version.Parse(version),
            contract is not null && CmdPalHost.HasInlineDetailsContract(Path.Combine(AppContext.BaseDirectory, contract)));
        using var provider = new DownloadsCommandsProvider(this._library, rules, host: host);
        var browse = (IListPage)provider.TopLevelCommands().Single(item => item.Title == "Browse download folders").Command;
        var rows = browse.GetItems().OfType<DownloadListItem>().ToDictionary(item => item.Title);
        var imageRow = rows["figure.png"];
        var details = imageRow.Details;

        var stubs = ((ICommandProvider2)provider).GetApiExtensionStubs();
        Assert.AreEqual(inline, stubs.Any(stub => stub is IDetails2));
        var document = rows["document.pdf"];
        Assert.AreEqual(inline, document.Details is IDetails2);
        Assert.IsEmpty(document.Details.Metadata.Select(element => element.Data).OfType<IDetailsCommands>());
        if (document.Details is IDetails2 inlineDocument)
        {
            Assert.AreEqual(document.Icon!.Light.Icon, inlineDocument.GetContent().OfType<IImageContent>().Single().Image.Light.Icon);
            Assert.IsTrue(string.IsNullOrEmpty(document.Details.HeroImage?.Light?.Icon));
        }
        else
        {
            Assert.AreEqual(document.Icon!.Light.Icon, document.Details.HeroImage.Light.Icon);
        }

        var preview = imageRow.MoreCommands.OfType<ICommandContextItem>().Single(item => item.Command.Name == "Preview image").Command;
        var previewPage = (IContentPage)preview;
        Assert.AreEqual(imagePath, previewPage.GetContent().OfType<IImageContent>().Single().Image.Light.Icon);

        if (inline)
        {
            Assert.IsInstanceOfType<IDetails2>(details);
            var imageContent = ((IDetails2)details).GetContent().OfType<IImageContent>().Single();
            Assert.AreEqual(imagePath, imageContent.Image.Light.Icon);
            Assert.AreEqual(250, imageContent.MaxHeight);
            Assert.AreNotEqual(imagePath, details.HeroImage?.Light.Icon);
            Assert.IsFalse(details.Metadata.Any(element => element.Data is IDetailsCommands));
        }
        else
        {
            Assert.IsFalse(details is IDetails2);
            Assert.AreEqual(imagePath, details.HeroImage.Light.Icon);
            var commands = details.Metadata.Select(element => element.Data).OfType<IDetailsCommands>().Single();
            Assert.AreSame(preview, commands.Commands.Single());
        }
    }

    [TestMethod]
    public void ViewOptionsPersistAcrossDockAndPalette()
    {
        var imagePath = this.WriteFile("figure.png");
        var path = Path.Combine(this._temp.FullName, "rules.json");
        using var provider = new DownloadsCommandsProvider(this._library, new RuleStore(path), sortingAndOrganizationEnabled: true);
        var browse = (DownloadsPage)provider.TopLevelCommands()[1].Command;
        var dock = (DownloadsPage)((IListPage)provider.GetDockBands().Single().Command).GetItems().Single().Command;
        var settings = provider.Settings!.SettingsPage;

        var original = browse.GetItems().OfType<DownloadListItem>().Single();
        Assert.IsNull(browse.GridProperties);
        Assert.IsTrue(browse.ShowDetails);
        Assert.IsTrue(dock.ShowDetails);
        Assert.IsEmpty(original.Tags);
        Assert.IsTrue(original.Details.Metadata.Any(element => element.Key == "Type"));
        Assert.IsTrue(original.Details.Metadata.Any(element => element.Key == "Size"));
        Assert.IsTrue(original.Details.Metadata.Any(element => element.Key == "Modified"));
        Assert.AreEqual(ContentSize.Medium, ((Details)original.Details).Size);
        var preview = original.MoreCommands.OfType<ICommandContextItem>().Single(item => item.Command.Name == "Preview image").Command;
        Assert.AreEqual("Preview image", preview.Name);
        Assert.AreEqual(imagePath, ((IContentPage)preview).GetContent().OfType<IImageContent>().Single().Image.Light.Icon);
        Assert.IsTrue(browse.Filters!.GetFilters().OfType<IFilter>().All(filter => !string.IsNullOrEmpty(filter.Icon.Light.Icon)));
        Assert.AreEqual(
            CommandResultKind.GoBack,
            settings.GetContent().OfType<DownloadForm>().Single().SubmitForm("""{"layout":"Grid","details":"false","systemIcons":"true"}""")
                .Kind);
        Assert.IsInstanceOfType<IMediumGridLayout>(browse.GridProperties);
        Assert.IsFalse(browse.ShowDetails);
        Assert.IsInstanceOfType<IMediumGridLayout>(dock.GridProperties);
        Assert.IsFalse(dock.ShowDetails);

        var filters = (DownloadSort)browse.Filters;
        Assert.AreEqual("date", filters.CurrentFilterId);
        Assert.AreEqual("View as grid (current)", filters.GetFilters().OfType<IFilter>().Single(filter => filter.Id == "view-grid").Name);
        filters.CurrentFilterId = DownloadSort.OldestOrder;
        filters.CurrentFilterId = "view-gallery";
        Assert.AreEqual(DownloadSort.OldestOrder, filters.CurrentFilterId);
        Assert.AreEqual("date", dock.Filters!.CurrentFilterId);
        Assert.AreEqual("View as gallery (current)", filters.GetFilters().OfType<IFilter>().Single(filter => filter.Id == "view-gallery").Name);
        Assert.AreEqual("View as gallery (current)", dock.Filters.GetFilters().OfType<IFilter>().Single(filter => filter.Id == "view-gallery").Name);
        Assert.IsInstanceOfType<IGalleryGridLayout>(browse.GridProperties);
        Assert.IsInstanceOfType<IGalleryGridLayout>(dock.GridProperties);
        var galleryRow = browse.GetItems().OfType<DownloadListItem>().Single();
        Assert.AreEqual(imagePath, galleryRow.Icon?.Light.Icon);
        Assert.AreEqual(new DownloadViewPreferences(DownloadViewMode.Gallery, false, true), new RuleStore(path).Read().View);
        var shortcut = galleryRow.MoreCommands.OfType<ICommandContextItem>().Single(item => item.Command.Name == "Change view");
        Assert.AreEqual((int)Windows.System.VirtualKey.V, shortcut.RequestedShortcut.Vkey);
        Assert.AreEqual(Windows.System.VirtualKeyModifiers.Menu, shortcut.RequestedShortcut.Modifiers);
        var picker = (IListPage)shortcut.Command;
        var list = (IInvokableCommand)picker.GetItems().Single(item => item.Title == "List").Command;
        Assert.AreEqual(CommandResultKind.GoBack, list.Invoke(picker).Kind);
        Assert.AreEqual(DownloadSort.OldestOrder, filters.CurrentFilterId);
        Assert.AreEqual("date", dock.Filters.CurrentFilterId);
        Assert.AreEqual("View as list (current)", filters.GetFilters().OfType<IFilter>().Single(filter => filter.Id == "view-list").Name);
        Assert.IsNull(browse.GridProperties);
        Assert.IsNull(dock.GridProperties);
        Assert.IsFalse(dock.ShowDetails);
        Assert.AreEqual(new DownloadViewPreferences(DownloadViewMode.List, false, true), new RuleStore(path).Read().View);
    }

    [TestMethod]
    public void OnlyListOpensDetailsAutomaticallyAndLayoutChangesReuseTheFileRow()
    {
        var imagePath = this.WriteFile("figure.png");
        using var provider = new DownloadsCommandsProvider(this._library, new RuleStore(Path.Combine(this._temp.FullName, "rules.json")));
        var browse = (DownloadsPage)provider.TopLevelCommands()[1].Command;
        Assert.IsTrue(browse.ShowDetails);
        var original = browse.GetItems().OfType<DownloadListItem>().Single();
        var details = original.Details;
        var fileIcon = original.Icon;

        browse.Filters!.CurrentFilterId = "view-grid";
        Assert.IsInstanceOfType<IMediumGridLayout>(browse.GridProperties);
        Assert.IsFalse(browse.ShowDetails);
        Assert.AreSame(original, browse.GetItems().OfType<DownloadListItem>().Single());

        browse.Filters.CurrentFilterId = "view-gallery";
        Assert.IsInstanceOfType<IGalleryGridLayout>(browse.GridProperties);
        Assert.IsFalse(browse.ShowDetails);
        var galleryRow = browse.GetItems().OfType<DownloadListItem>().Single();
        Assert.AreSame(original, galleryRow);
        Assert.AreSame(details, galleryRow.Details);
        Assert.AreEqual(imagePath, galleryRow.Icon?.Light.Icon);

        browse.Filters.CurrentFilterId = "view-list";
        Assert.IsNull(browse.GridProperties);
        Assert.IsTrue(browse.ShowDetails);
        Assert.AreSame(original, browse.GetItems().OfType<DownloadListItem>().Single());
        Assert.AreSame(fileIcon, original.Icon);
    }

    [TestMethod]
    [DataRow("view-grid", DisplayName = "Grid loads sized thumbnails for files and folders")]
    [DataRow("view-gallery", DisplayName = "Gallery loads sized thumbnails for files and folders")]
    public async Task GridAndGalleryUseSizedDownloadThumbnailsAsync(string viewId)
    {
        this.WriteFile("budget.CsV");
        this.WriteFile("notes.txt");
        this.WriteFile("receipt.pdf");
        this.WriteFile("archive.zip");
        this._temp.CreateSubdirectory("Downloads/Reports");
        var rules = new RuleStore(Path.Combine(this._temp.FullName, "rules.json"));
        rules.Change(settings => settings with { View = settings.View with { UseSystemIcons = true } });
        using var provider = new DownloadsCommandsProvider(this._library, rules, supportsShellIcons: true);
        var browse = (DownloadsPage)provider.TopLevelCommands()[1].Command;
        browse.Filters!.CurrentFilterId = viewId;

        var rows = browse.GetItems().OfType<DownloadListItem>().ToArray();
        Assert.HasCount(5, rows);
        foreach (var row in rows)
        {
            var thumbnail = row.Icon?.Light.Data;
            Assert.IsNotNull(thumbnail, row.Title);
            using var stream = await thumbnail.OpenReadAsync();
            var decoder = await BitmapDecoder.CreateAsync(stream);
            var pixelData = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight,
                new BitmapTransform(), ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
            var pixels = pixelData.DetachPixelData();
            var width = (int)decoder.PixelWidth;
            var height = (int)decoder.PixelHeight;
            var inset = Math.Min(width, height) / 10;
            var left = width;
            var top = height;
            var right = -1;
            var bottom = -1;

            // Measure the artwork inside the outer margin, excluding any Shell frame.
            for (var y = inset; y < height - inset; y++)
            {
                for (var x = inset; x < width - inset; x++)
                {
                    if (pixels[((y * width) + x) * 4 + 3] < 64)
                    {
                        continue;
                    }

                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
            }

            var artworkWidth = right - left + 1;
            var artworkHeight = bottom - top + 1;
            Assert.IsGreaterThanOrEqualTo(Math.Min(width, height) / 2, Math.Max(artworkWidth, artworkHeight),
                $"{row.Title} has only {artworkWidth} x {artworkHeight} artwork in a {width} x {height} thumbnail.");
        }
    }

    [TestMethod]
    public void DetailsShowsTheFileIconAndFollowsTheIconPreference()
    {
        var path = this.WriteFile("archive.zip");
        this._temp.CreateSubdirectory("Downloads/Reports");
        var rules = new RuleStore(Path.Combine(this._temp.FullName, "rules.json"));
        using var provider = new DownloadsCommandsProvider(this._library, rules, supportsShellIcons: true);
        var browse = (DownloadsPage)provider.TopLevelCommands()[1].Command;
        var items = browse.GetItems().OfType<DownloadListItem>().ToArray();
        var file = items.Single(item => item.Title == "archive.zip");
        var folder = items.Single(item => item.Title == "Reports");
        var fileDetails = file.Details;
        var folderDetails = folder.Details;
        var fileIcon = fileDetails.HeroImage.Light.Icon;
        var folderIcon = folderDetails.HeroImage.Light.Icon;
        Assert.IsFalse(string.IsNullOrEmpty(fileIcon));
        Assert.IsFalse(string.IsNullOrEmpty(folderIcon));
        Assert.AreEqual(file.Icon!.Light.Icon, fileIcon);
        Assert.AreEqual(folder.Icon!.Light.Icon, folderIcon);
        Assert.IsEmpty(fileDetails.Metadata.Select(element => element.Data).OfType<IDetailsCommands>());
        Assert.IsEmpty(folderDetails.Metadata.Select(element => element.Data).OfType<IDetailsCommands>());

        var settings = provider.Settings!.SettingsPage;
        var form = settings.GetContent().OfType<DownloadForm>().Single();
        Assert.AreEqual(CommandResultKind.GoBack, form.SubmitForm("""{"layout":"List","details":"true","systemIcons":"true"}""").Kind);

        Assert.AreSame(fileDetails, file.Details);
        Assert.AreSame(folderDetails, folder.Details);
        Assert.AreEqual($"|JumboShellItemIcon|v1;{path.Length}:{path}", fileDetails.HeroImage.Light.Icon);
        Assert.AreEqual(
            $"|JumboShellItemIcon|v1;{folder.Entry.FullPath.Length}:{folder.Entry.FullPath}", folderDetails.HeroImage.Light.Icon);

        form = settings.GetContent().OfType<DownloadForm>().Single();
        Assert.AreEqual(CommandResultKind.GoBack, form.SubmitForm("""{"layout":"List","details":"true","systemIcons":"false"}""").Kind);
        Assert.AreEqual(fileIcon, fileDetails.HeroImage.Light.Icon);
        Assert.AreEqual(folderIcon, folderDetails.HeroImage.Light.Icon);
    }

    [TestMethod]
    public void LatestCommandSubtitlesFollowRecentDownloads()
    {
        var now = DateTime.UtcNow;
        var older = this.WriteFile("older.pdf", time: now.AddMinutes(-5));
        this.WriteFile("unfinished.zip.crdownload", time: now);
        using var provider = new DownloadsCommandsProvider(this._library, new RuleStore(Path.Combine(this._temp.FullName, "rules.json")));
        var commands = provider.TopLevelCommands();
        var latest = commands[^4..];
        var refresh = commands[0].MoreCommands.OfType<ICommandContextItem>().Single(item => item.Title == "Refresh Downloads");
        Assert.IsTrue(SpinWait.SpinUntil(() => latest.All(item => item.Subtitle == "older.pdf"), TimeSpan.FromSeconds(10)));

        var newest = this.WriteFile("latest.zip", time: now.AddMinutes(-1));
        var refreshResult = ((IInvokableCommand)refresh.Command).Invoke(null);
        Assert.AreEqual(CommandResultKind.KeepOpen, refreshResult.Kind);
        Assert.IsTrue(SpinWait.SpinUntil(() => latest.All(item => item.Subtitle == "latest.zip"), TimeSpan.FromSeconds(10)));

        File.Delete(newest);
        File.Delete(older);
        Assert.IsTrue(SpinWait.SpinUntil(() => latest.All(item => string.IsNullOrEmpty(item.Subtitle)), TimeSpan.FromSeconds(10)));
    }

    [TestMethod]
    public void LatestCommandsGiveFeedbackWhenOnlyPartialDownloadsExist()
    {
        this.WriteFile("working.zip.crdownload");
        using var provider = new DownloadsCommandsProvider(this._library, new RuleStore(Path.Combine(this._temp.FullName, "rules.json")));
        foreach (var command in provider.TopLevelCommands().Where(item =>
                     item.Command.Id is "com.jpsoftworks.cmdpal.downloads.copy-latest"
                         or "com.jpsoftworks.cmdpal.downloads.copy-latest-path" or "com.jpsoftworks.cmdpal.downloads.open-latest"
                         or "com.jpsoftworks.cmdpal.downloads.show-latest").Select(item => (IInvokableCommand)item.Command))
        {
            var result = command.Invoke(null);
            Assert.AreEqual(CommandResultKind.ShowToast, result.Kind);
            Assert.AreEqual("No completed downloads found.", ((IToastArgs)result.Args!).Message);
        }
    }

    [TestMethod]
    public void BrowseGroupsFoldersAndSortsNumberedNamesNumerically()
    {
        this.WriteFile("Folder 10/hidden.pdf");
        this.WriteFile("Folder 2/hidden.pdf");
        this.WriteFile("Report 10.pdf", time: Now);
        this.WriteFile("Report 2.pdf", time: Now.AddDays(-1));
        using var service = new DownloadsService(
            this._library, new RuleStore(Path.Combine(this._temp.FullName, "rules.json")), sortingAndOrganizationEnabled: true);
        var page = new DownloadsPage(service, "Downloads", this._library.GetRoot());
        var filters = (DownloadSort)page.Filters!;
        filters.CurrentFilterId = DownloadSort.NameOrder;

        var items = page.GetItems();
        string[] names = ["Folders", "Folder 2", "Folder 10", "Files", "Report 2.pdf", "Report 10.pdf"];
        CollectionAssert.AreEqual(names, items.Select(item => item.Title).ToArray());
        Assert.IsNull(items[0].Command);
        Assert.IsNull(items[3].Command);
        var nested = (DownloadsPage)items[1].Command;
        Assert.AreEqual("Downloads / Folder 2", nested.Title);
        Assert.AreEqual("Search this folder and subfolders", nested.PlaceholderText);
        Assert.AreEqual("hidden.pdf", nested.GetItems().OfType<DownloadListItem>().Single().Title);

        filters.CurrentFilterId = DownloadSort.OldestOrder;
        Assert.AreEqual("Report 2.pdf", page.GetItems().OfType<DownloadListItem>().First(item => !item.Entry.IsDirectory).Title);
    }

    [TestMethod]
    public void DateSortUsesLocalModifiedDateForSectionHeadingsAndOrder()
    {
        var today = DateTime.Today.AddHours(12);
        var yesterday = today.AddDays(-1);
        this.WriteFile("today.pdf", time: today.ToUniversalTime());
        var older = this.WriteFile("yesterday.pdf", time: yesterday.ToUniversalTime());
        File.SetCreationTimeUtc(older, today.ToUniversalTime().AddYears(10));
        this.WriteFile("future.pdf", time: today.AddDays(1).ToUniversalTime());
        using var service = new DownloadsService(
            this._library, new RuleStore(Path.Combine(this._temp.FullName, "rules.json")), sortingAndOrganizationEnabled: true);
        var page = new DownloadsPage(service, "Downloads", this._library.GetRoot());

        var items = page.GetItems();
        string[] newestFirst = ["Today", "today.pdf", "Yesterday", "yesterday.pdf", "Future dates", "future.pdf"];
        CollectionAssert.AreEqual(newestFirst, items.Select(item => item.Title).ToArray());
        Assert.AreEqual("Today", items[0].Section);
        Assert.AreEqual("Yesterday", items[2].Section);
        Assert.IsNull(items[0].Command);
        Assert.IsNull(items[2].Command);
        Assert.AreEqual(string.Empty, items[3].Subtitle);
        var modified = items[3].Details.Metadata.Single(element => element.Key == "Modified");
        Assert.AreEqual($"{yesterday:g}", ((IDetailsLink)modified.Data).Text);

        ((DownloadSort)page.Filters!).CurrentFilterId = DownloadSort.OldestOrder;
        string[] oldestFirst = ["Yesterday", "yesterday.pdf", "Today", "today.pdf", "Future dates", "future.pdf"];
        CollectionAssert.AreEqual(oldestFirst, page.GetItems().Select(item => item.Title).ToArray());
    }

    [TestMethod]
    public async Task SubfolderSearchKeepsOnlyTheCurrentQueryAndShowsEachResultLocation()
    {
        this.WriteFile("Finance/2026/Annual Budget.pdf");
        this.WriteFile("Finance/2027/Annual Budget.pdf");
        this.WriteFile("Finance/2026/Report.pdf");
        this.WriteFile("Other/Annual Budget.pdf");
        using var service = new DownloadsService(this._library, new RuleStore(Path.Combine(this._temp.FullName, "rules.json")));
        var page = new DownloadsPage(service, "Finance", Path.Combine(this._library.GetRoot(), "Finance"));
        page.GetItems();
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        page.ItemsChanged += (_, _) =>
        {
            if (!page.IsLoading && page.GetItems().OfType<DownloadListItem>().Count() == 2)
            {
                completed.TrySetResult();
            }
        };

        page.SearchText = "report";
        page.SearchText = "budget pdf";
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var results = page.GetItems().OfType<DownloadListItem>().ToArray();
        Assert.HasCount(2, results);
        Assert.IsTrue(results.All(item => item.Title == "Annual Budget.pdf"));
        string[] subtitles = ["Finance / 2026", "Finance / 2027"];
        CollectionAssert.AreEquivalent(subtitles, results.Select(item => item.Subtitle).ToArray());
        page.SearchText = "";
        Assert.IsFalse(page.IsLoading);
        string[] immediateFolders = ["2026", "2027"];
        CollectionAssert.AreEqual(immediateFolders, page.GetItems().OfType<DownloadListItem>().Select(item => item.Title).ToArray());
    }

    [TestMethod]
    public void BrowserFolderPickerCanMoveAFileBackToTheDownloadsRoot()
    {
        var file = this.WriteFile("Reports/Budget.pdf");
        var folder = Path.GetDirectoryName(file)!;
        using var service = new DownloadsService(this._library, new RuleStore(Path.Combine(this._temp.FullName, "rules.json")));
        var page = new DownloadsPage(service, "Reports", folder);
        var row = page.GetItems().OfType<DownloadListItem>().Single();
        var move = row.MoreCommands.OfType<ICommandContextItem>().Single(item => item.Command is MoveFilePage);
        var form = ((MoveFilePage)move.Command).GetContent().OfType<MoveFileForm>().Single();
        using var data = System.Text.Json.JsonDocument.Parse(form.DataJson);
        Assert.AreEqual("Downloads (top level)", data.RootElement.GetProperty("folders")[0].GetProperty("folderName").GetString());
        Assert.AreEqual(CommandResultKind.ShowToast, form.SubmitForm("""{"destination":"."}""", "").Kind);
        Assert.IsFalse(File.Exists(file));
        Assert.AreEqual("test data", File.ReadAllText(Path.Combine(this._library.GetRoot(), "Budget.pdf")));
    }

    private string WriteFile(string relative, string text = "test data", DateTime? time = null)
    {
        var path = Path.GetFullPath(relative, this._library.GetRoot());
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        File.SetCreationTimeUtc(path, time ?? Now.AddHours(-1));
        File.SetLastWriteTimeUtc(path, time ?? Now.AddHours(-1));
        return path;
    }
}
