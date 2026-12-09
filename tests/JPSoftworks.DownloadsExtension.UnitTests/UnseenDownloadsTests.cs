// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using JPSoftworks.DownloadsExtension.Files;
using Microsoft.CommandPalette.Extensions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Windows.System;

namespace JPSoftworks.DownloadsExtension.UnitTests;

[TestClass]
public sealed class UnseenDownloadsTests
{
    private static readonly string[] CompletedFiles = ["existing.txt", "report.zip"];
    private DirectoryInfo _temp = null!;
    private DownloadLibrary _library = null!;

    [TestInitialize]
    public void CreateLibrary()
    {
        this._temp = Directory.CreateTempSubdirectory("cmdpal-unseen-");
        this._library = new DownloadLibrary(this._temp.CreateSubdirectory("Downloads").FullName);
    }

    [TestCleanup]
    public void RemoveLibrary()
    {
        this._temp.Delete(recursive: true);
    }

    [TestMethod]
    public void PartialAndMetadataFilesStayUncountedUntilTheDownloadHasItsFinalName()
    {
        var state = this.OpenState();
        this.WriteFile("existing.txt");
        Assert.AreEqual(0, this.Scan(state));
        var partial = this.WriteFile("report.zip.CRDOWNLOAD");
        this.WriteFile("movie.mp4.part");
        this.WriteFile("setup.exe.fdmdownload");
        this.WriteFile("desktop.ini");
        this.WriteFile("THUMBS.DB");
        this.WriteFile("~$report.docx");
        this.WriteFile("._report.pdf");
        var hidden = this.WriteFile("hidden.pdf");
        File.SetAttributes(hidden, FileAttributes.Hidden);
        Assert.AreEqual(0, this.Scan(state));

        var final = Path.Combine(this._library.GetRoot(), "report.zip");
        File.Move(partial, final);

        Assert.AreEqual(1, this.Scan(state));
        Assert.AreEqual(1, this.Scan(state));
        Assert.IsNull(this._library.ReadFile(Path.Combine(this._library.GetRoot(), "desktop.ini")));
        CollectionAssert.AreEquivalent(CompletedFiles, this._library.ReadRecent(10).Select(file => file.Name).ToArray());
    }

    [TestMethod]
    public void UnseenCountAndAcknowledgmentSurviveReload()
    {
        var state = this.OpenState();
        Assert.AreEqual(0, this.Scan(state));
        this.WriteFile("first.pdf");
        Assert.AreEqual(1, this.Scan(state));

        var reloaded = this.OpenState();
        this.WriteFile("arrived-while-closed.zip");
        Assert.AreEqual(2, this.Scan(reloaded));
        reloaded.MarkAllSeen();

        var afterAcknowledgment = this.OpenState();
        Assert.AreEqual(0, this.Scan(afterAcknowledgment));
        this.WriteFile("next.pdf");
        Assert.AreEqual(1, this.Scan(afterAcknowledgment));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void MarkAllSeenAfterFailedScanSaveSurvivesReload(bool anotherInstanceSaves)
    {
        var state = this.OpenState();
        Assert.AreEqual(0, this.Scan(state));
        var saved = this.WriteFile("saved.pdf");
        Assert.AreEqual(1, this.Scan(state));

        using (File.OpenRead(Path.Combine(this._temp.FullName, "unseen.json")))
        {
            this.WriteFile("pending.pdf");
            Assert.AreEqual(2, this.Scan(state));
            Assert.IsTrue(state.NeedsSaveRetry);
        }

        if (anotherInstanceSaves)
        {
            Assert.IsTrue(this.OpenState().MarkSeen(this._library.GetRoot(), this._library.ReadFile(saved)!));
        }

        state.MarkAllSeen();
        Assert.AreEqual(0, this.Scan(this.OpenState()));
        Assert.AreEqual(0, this.Scan(state));
        this.WriteFile("later.pdf");
        Assert.AreEqual(1, this.Scan(state));
    }

    [TestMethod]
    public void ReplacingASnapshotWithTheSameSizeAndTimestampUpdatesSeenFiles()
    {
        var state = this.OpenState();
        Assert.AreEqual(0, this.Scan(state));
        var root = this._library.GetRoot();
        var first = this._library.ReadFile(this.WriteFile("first.pdf"))!;
        var second = this._library.ReadFile(this.WriteFile("second.pdf"))!;
        Assert.AreEqual(2, this.Scan(state));

        var path = Path.Combine(this._temp.FullName, "unseen.json");
        var replacement = Path.Combine(this._temp.FullName, "replacement.json");
        File.Copy(path, replacement);
        Assert.IsTrue(state.MarkSeen(root, first));
        Assert.IsTrue(new UnseenDownloads(replacement).MarkSeen(root, second));
        var version = state.GetScanVersion();
        File.SetLastWriteTimeUtc(replacement, File.GetLastWriteTimeUtc(path));
        Assert.AreEqual(new FileInfo(path).Length, new FileInfo(replacement).Length);
        File.Move(replacement, path, overwrite: true);

        Assert.AreNotEqual(version, state.GetScanVersion());
        Assert.AreEqual(1, this.Scan(state));
        Assert.IsTrue(state.IsUnseen(root, first));
        Assert.IsFalse(state.IsUnseen(root, second));
    }

    [TestMethod]
    public void RetriedAcknowledgmentPreservesAnotherInstancesChange()
    {
        var first = this.OpenState();
        var second = this.OpenState();
        Assert.AreEqual(0, this.Scan(first));
        var firstPath = this.WriteFile("first.pdf");
        var secondPath = this.WriteFile("second.pdf");
        Assert.AreEqual(2, this.Scan(first));
        Assert.AreEqual(2, this.Scan(second));

        var scanVersion = first.GetScanVersion();
        using (File.OpenRead(Path.Combine(this._temp.FullName, "unseen.json")))
        {
            Assert.IsTrue(first.MarkSeen(this._library.GetRoot(), this._library.ReadFile(firstPath)!));
            Assert.IsTrue(first.NeedsSaveRetry);
            Assert.AreNotEqual(scanVersion, first.GetScanVersion());
        }

        Assert.IsTrue(second.MarkSeen(this._library.GetRoot(), this._library.ReadFile(secondPath)!));
        Assert.AreEqual(0, this.Scan(first));
        Assert.IsFalse(first.NeedsSaveRetry);
        Assert.AreEqual(0, this.Scan(this.OpenState()));
    }

    [TestMethod]
    public void RenamingPreservesSeenStateAndMovingToASubfolderClearsTheCount()
    {
        var state = this.OpenState();
        var seen = this.WriteFile("seen.pdf");
        File.SetCreationTimeUtc(seen, new DateTime(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc));
        Assert.AreEqual(0, this.Scan(state));
        var unseen = this.WriteFile("unseen.pdf");
        Assert.AreEqual(1, this.Scan(state));

        var renamed = Path.Combine(this._library.GetRoot(), "renamed.pdf");
        File.Move(seen, renamed);
        Assert.AreEqual(1, this.Scan(state));

        var folder = Directory.CreateDirectory(Path.Combine(this._library.GetRoot(), "Documents"));
        File.Move(renamed, Path.Combine(folder.FullName, "renamed.pdf"));
        File.Move(unseen, Path.Combine(folder.FullName, "unseen.pdf"));
        Assert.AreEqual(0, this.Scan(state));
    }

    [TestMethod]
    [DataRow(false, DisplayName = "Opening the Dock page preserves unseen files")]
    [DataRow(true, DisplayName = "Opening the palette page preserves unseen files")]
    public void RecentDownloadsOnlyClearsTheFilesMarkedSeen(bool openFromPalette)
    {
        var statePath = Path.Combine(this._temp.FullName, "unseen.json");
        using var provider = new DownloadsCommandsProvider(
            this._library, new RuleStore(Path.Combine(this._temp.FullName, "rules.json")), this._temp.FullName);
        var home = provider.TopLevelCommands()[0];
        var band = (IListPage)provider.GetDockBands().Single().Command;
        var button = band.GetItems().Single();
        var originalIcon = button.Icon;
        AssertBadge(string.Empty, "DownloadFolder_Empty.svg");
        Assert.IsTrue(SpinWait.SpinUntil(() => File.Exists(statePath), TimeSpan.FromSeconds(10)));

        var extractedFolder = Directory.CreateDirectory(Path.Combine(this._library.GetRoot(), "Extracted"));
        File.WriteAllText(Path.Combine(extractedFolder.FullName, "extracted.pdf"), "archive contents");
        this.WriteFile("received.pdf");
        this.WriteFile("attachment.zip");

        Assert.IsTrue(
            SpinWait.SpinUntil(() => button.Subtitle == "2 new downloads" && home.Subtitle == button.Subtitle, TimeSpan.FromSeconds(10)));
        Assert.AreSame(button, band.GetItems().Single());
        Assert.AreNotSame(originalIcon, button.Icon);
        Assert.IsTrue(File.Exists(new Uri(button.Icon.Light.Icon).LocalPath));

        var page = openFromPalette ? home.Command : button.Command;
        var recentPage = (IListPage)page;
        var items = recentPage.GetItems();
        Assert.IsFalse(items.Any(item => item.Title == "extracted.pdf"));
        var row = items.Single(item => item.Title == "received.pdf");
        AssertBadge("2 new downloads", "2.png");
        Assert.IsTrue(row.Tags.Any(tag => tag.Text == "New"));
        var acknowledge = row.MoreCommands.OfType<ICommandContextItem>().Single(item => item.Command.Name == "Mark as seen");
        Assert.AreEqual((int)VirtualKey.S, acknowledge.RequestedShortcut.Vkey);
        Assert.AreEqual(VirtualKeyModifiers.Menu, acknowledge.RequestedShortcut.Modifiers);
        Assert.AreEqual(CommandResultKind.KeepOpen, ((IInvokableCommand)acknowledge.Command).Invoke(recentPage).Kind);
        AssertBadge("1 new download", "1.png");
        Assert.AreEqual(1, this.Scan(this.OpenState()));
        var seenRow = recentPage.GetItems().Single(item => item.Title == "received.pdf");
        Assert.IsFalse(seenRow.Tags.Any(tag => tag.Text == "New"));
        Assert.IsTrue(recentPage.GetItems().Single(item => item.Title == "attachment.zip").Tags.Any(tag => tag.Text == "New"));

        var markAll = seenRow.MoreCommands.OfType<ICommandContextItem>().Single(item => item.Command.Name == "Mark all as seen");
        Assert.AreSame(markAll, button.MoreCommands.OfType<ICommandContextItem>().Single(item => item.Command.Name == "Mark all as seen"));
        Assert.AreSame(markAll, home.MoreCommands.OfType<ICommandContextItem>().Single(item => item.Command.Name == "Mark all as seen"));
        Assert.AreEqual((int)VirtualKey.S, markAll.RequestedShortcut.Vkey);
        Assert.AreEqual(VirtualKeyModifiers.Menu | VirtualKeyModifiers.Shift, markAll.RequestedShortcut.Modifiers);
        Assert.AreEqual(CommandResultKind.ShowToast, ((IInvokableCommand)markAll.Command).Invoke(recentPage).Kind);
        AssertBadge(string.Empty, "DownloadFolder_Empty.svg");
        Assert.AreSame(originalIcon, button.Icon);
        Assert.AreEqual(0, this.Scan(this.OpenState()));

        void AssertBadge(string subtitle, string asset)
        {
            Assert.AreEqual(subtitle, home.Subtitle);
            Assert.AreEqual(subtitle, button.Subtitle);
            Assert.AreEqual(asset, Path.GetFileName(new Uri(button.Icon.Light.Icon).LocalPath));
            Assert.AreSame(button.Icon, home.Icon);
        }
    }

    [TestMethod]
    [DataRow(false, DisplayName = "Separate providers share the default folder's read state")]
    [DataRow(true, DisplayName = "Separate providers share a configured folder's read state")]
    public void SeparateProvidersRefreshBadgesWhenEitherMarksDownloadsSeen(bool useConfiguredFolder)
    {
        var root = this._library.GetRoot();
        var rulesPath = Path.Combine(this._temp.FullName, "rules.json");
        var rules = new RuleStore(rulesPath);
        if (useConfiguredFolder)
        {
            var folder = this._temp.CreateSubdirectory("Extra downloads");
            rules.Change(settings => settings with { DownloadFolders = [folder.FullName] });
        }

        using var first = new DownloadsCommandsProvider(this._library, rules, this._temp.FullName);
        using var second = new DownloadsCommandsProvider(new DownloadLibrary(root), new RuleStore(rulesPath), this._temp.FullName);
        var firstHome = first.TopLevelCommands()[0];
        var firstDock = ((IListPage)first.GetDockBands().Single().Command).GetItems().Single();
        var secondHome = second.TopLevelCommands()[0];
        var secondDock = ((IListPage)second.GetDockBands().Single().Command).GetItems().Single();
        Assert.IsTrue(
            SpinWait.SpinUntil(() => Directory.EnumerateFiles(this._temp.FullName, "unseen*.json").Any(), TimeSpan.FromSeconds(10)));

        this.WriteFile("first.pdf");
        this.WriteFile("second.pdf");
        WaitForBadges("2 new downloads", "2.png");

        var firstPage = (IListPage)firstHome.Command;
        var secondPage = (IListPage)secondDock.Command;
        var firstFile = firstPage.GetItems().Single(item => item.Title == "first.pdf");
        Assert.IsTrue(secondPage.GetItems().Single(item => item.Title == "first.pdf").Tags.Any(tag => tag.Text == "New"));
        var acknowledge = firstFile.MoreCommands.OfType<ICommandContextItem>().Single(item => item.Command.Name == "Mark as seen");
        Assert.AreEqual(CommandResultKind.KeepOpen, ((IInvokableCommand)acknowledge.Command).Invoke(firstPage).Kind);
        WaitForBadges("1 new download", "1.png");
        Assert.IsTrue(
            SpinWait.SpinUntil(
                () => !secondPage.GetItems().Single(item => item.Title == "first.pdf").Tags.Any(tag => tag.Text == "New"),
                TimeSpan.FromSeconds(10)));

        var markAll = secondDock.MoreCommands.OfType<ICommandContextItem>().Single(item => item.Command.Name == "Mark all as seen");
        Assert.AreEqual(CommandResultKind.ShowToast, ((IInvokableCommand)markAll.Command).Invoke(secondPage).Kind);
        WaitForBadges(string.Empty, "DownloadFolder_Empty.svg");

        void WaitForBadges(string subtitle, string asset)
        {
            Assert.IsTrue(
                SpinWait.SpinUntil(
                    () => HasBadge(firstHome) && HasBadge(firstDock) && HasBadge(secondHome) && HasBadge(secondDock),
                    TimeSpan.FromSeconds(10)),
                $"Both providers should publish the {asset} badge and '{subtitle}' subtitle.");

            bool HasBadge(ICommandItem item)
            {
                return item.Subtitle == subtitle && Path.GetFileName(new Uri(item.Icon.Light.Icon).LocalPath) == asset;
            }
        }
    }

    private UnseenDownloads OpenState()
    {
        return new(Path.Combine(this._temp.FullName, "unseen.json"));
    }

    private int Scan(UnseenDownloads state)
    {
        return state.Scan(this._library.GetRoot(), [.. this._library.ReadFiles(includeSubfolders: false)]);
    }

    private string WriteFile(string name)
    {
        var path = Path.Combine(this._library.GetRoot(), name);
        File.WriteAllText(path, "download fixture");
        return path;
    }
}
