// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Text.Json;
using JPSoftworks.DownloadsExtension.Files;
using JPSoftworks.DownloadsExtension.Pages;
using Microsoft.CommandPalette.Extensions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Windows.System;

namespace JPSoftworks.DownloadsExtension.UnitTests;

[TestClass]
public sealed class DownloadReviewTests
{
    private static readonly DateTime Now = new(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc);
    private DirectoryInfo _temp = null!;
    private DownloadLibrary _library = null!;

    [TestInitialize]
    public void CreateDownloads()
    {
        this._temp = Directory.CreateTempSubdirectory("cmdpal-review-");
        this._library = new DownloadLibrary(this._temp.CreateSubdirectory("Downloads").FullName);
    }

    [TestCleanup]
    public void RemoveDownloads()
    {
        this._temp.Delete(recursive: true);
    }

    [TestMethod]
    public void ReviewWalksMostRecentlyModifiedFirstAndRevisitsOnlySkippedFiles()
    {
        var older = this.WriteFile("older.pdf", Now.AddDays(-1));
        var newest = this.WriteFile("newest.pdf", Now);
        File.SetCreationTimeUtc(older, Now.AddYears(10));
        this.WriteFile("Working.zip.crdownload", Now.AddHours(1));
        this.WriteFile("Documents/sorted.pdf", Now.AddHours(1));
        using var service = this.CreateService();
        var page = new ReviewDownloadsPage(service);

        Assert.AreEqual("newest.pdf", GetTitle(page));
        var keepFirst = FindCommand(page, "Keep and next");
        Assert.AreEqual((int)VirtualKey.Right, keepFirst.RequestedShortcut.Vkey);
        Assert.AreEqual((int)VirtualKey.Left, FindCommand(page, "Skip for now").RequestedShortcut.Vkey);
        Assert.AreEqual(CommandResultKind.KeepOpen, Act(page, "Skip for now").Kind);

        Assert.AreEqual("older.pdf", GetTitle(page));
        Assert.AreEqual(CommandResultKind.ShowToast, Invoke(keepFirst, page).Kind);
        Assert.AreEqual("older.pdf", GetTitle(page));
        Assert.AreEqual(CommandResultKind.KeepOpen, Act(page, "Keep and next").Kind);

        Assert.AreEqual("First pass complete", GetTitle(page));
        Assert.AreEqual("1 kept  |  1 set aside", ReadCardValue(page, "description"));
        Assert.AreEqual(CommandResultKind.KeepOpen, Act(page, "Review skipped files").Kind);
        Assert.AreEqual("newest.pdf", GetTitle(page));
        Assert.AreEqual(CommandResultKind.KeepOpen, Act(page, "Keep and next").Kind);
        Assert.AreEqual("Review complete", GetTitle(page));
        Assert.IsTrue(File.Exists(newest));
        Assert.IsTrue(File.Exists(older));
    }

    [TestMethod]
    public void UndoRestoresTheLastKeptOrSkippedFileAndCounts()
    {
        this.WriteFile("first.pdf", Now);
        this.WriteFile("second.pdf", Now.AddDays(-1));
        using var service = this.CreateService();
        var page = new ReviewDownloadsPage(service);

        Act(page, "Keep and next");
        Assert.AreEqual("second.pdf", GetTitle(page));
        Assert.AreEqual(CommandResultKind.KeepOpen, Act(page, "Undo keep").Kind);
        Assert.AreEqual("first.pdf", GetTitle(page));

        Act(page, "Skip for now");
        Assert.AreEqual("1 file left  |  1 set aside", ReadCardValue(page, "progress"));
        Assert.AreEqual(CommandResultKind.KeepOpen, Act(page, "Undo skip").Kind);
        Assert.AreEqual("first.pdf", GetTitle(page));
        Assert.AreEqual("2 files left", ReadCardValue(page, "progress"));
    }

    [TestMethod]
    public void MovePickerKeepsTheFileOnCollisionAndRemembersTheSuccessfulFolder()
    {
        var source = this.WriteFile("source.pdf", Now, "source");
        var existing = this.WriteFile("Documents/source.pdf", Now, "existing");
        this.WriteFile("next.pdf", Now.AddDays(-1));
        using var service = this.CreateService();
        var page = new ReviewDownloadsPage(service);

        Assert.AreEqual(CommandResultKind.KeepOpen, Act(page, "Move to folder").Kind);
        var form = page.GetContent().OfType<MoveFileForm>().Single();
        using (var data = JsonDocument.Parse(form.DataJson))
        {
            Assert.AreEqual("Documents", data.RootElement.GetProperty("folders")[0].GetProperty("folderName").GetString());
        }

        Assert.AreEqual(CommandResultKind.ShowToast, form.SubmitForm("""{"destination":"Documents"}""", "").Kind);
        Assert.AreSame(form, page.GetContent().OfType<MoveFileForm>().Single());
        Assert.AreEqual("source", File.ReadAllText(source));
        Assert.AreEqual("existing", File.ReadAllText(existing));

        Assert.AreEqual(CommandResultKind.ShowToast, form.SubmitForm("""{"destination":"Documents","newFolder":"Archive"}""", "").Kind);
        Assert.AreEqual("next.pdf", GetTitle(page));
        Assert.IsFalse(File.Exists(source));
        Assert.AreEqual("source", File.ReadAllText(Path.Combine(this._library.GetRoot(), "Archive", "source.pdf")));

        Act(page, "Move to folder");
        var nextForm = page.GetContent().OfType<MoveFileForm>().Single();
        using var nextData = JsonDocument.Parse(nextForm.DataJson);
        Assert.AreEqual("Archive", nextData.RootElement.GetProperty("selectedFolder").GetString());
    }

    [TestMethod]
    public void CancellingTheMoveRejectsTheDiscardedForm()
    {
        var source = this.WriteFile("source.pdf", Now);
        using var service = this.CreateService();
        var page = new ReviewDownloadsPage(service);
        var previousKeep = FindCommand(page, "Keep and next");

        Act(page, "Move to folder");
        var form = page.GetContent().OfType<MoveFileForm>().Single();
        Assert.AreEqual(CommandResultKind.ShowToast, Invoke(previousKeep, page).Kind);
        Assert.AreEqual(CommandResultKind.KeepOpen, form.SubmitForm("{}", """{"action":"cancel"}""").Kind);
        Assert.AreEqual(CommandResultKind.ShowToast, form.SubmitForm("""{"newFolder":"Archive"}""", "").Kind);
        Assert.AreEqual("source.pdf", GetTitle(page));
        Assert.IsTrue(File.Exists(source));
        Assert.IsFalse(Directory.Exists(Path.Combine(this._library.GetRoot(), "Archive")));
    }

    [TestMethod]
    public void RecycleRequiresConfirmationAndRejectsAnOutdatedCard()
    {
        var source = this.WriteFile("current.zip", Now);
        this.WriteFile("next.zip", Now.AddDays(-1));
        var accepted = new List<string>();
        using var service = this.CreateService();
        var page = new ReviewDownloadsPage(
            service, path =>
            {
                accepted.Add(path);
                return true;
            });
        var confirmation = Act(page, "Move to Recycle Bin");
        Assert.AreEqual(CommandResultKind.Confirm, confirmation.Kind);
        Assert.IsEmpty(accepted);
        Assert.AreEqual("current.zip", GetTitle(page));

        File.AppendAllText(source, " changed");
        var confirmCommand = (IInvokableCommand)((IConfirmationArgs)confirmation.Args!).PrimaryCommand;
        Assert.AreEqual(CommandResultKind.ShowToast, confirmCommand.Invoke(page).Kind);
        Assert.IsEmpty(accepted);

        var refreshedConfirmation = Act(page, "Move to Recycle Bin");
        var refreshedCommand = (IInvokableCommand)((IConfirmationArgs)refreshedConfirmation.Args!).PrimaryCommand;
        Assert.AreEqual(CommandResultKind.ShowToast, refreshedCommand.Invoke(page).Kind);
        Assert.AreEqual(source, accepted.Single());
        Assert.AreEqual("next.zip", GetTitle(page));
    }

    [TestMethod]
    public void RefreshFindsNewFilesAndPlacesAnImagePreviewBelowTheFileDetails()
    {
        using var service = this.CreateService();
        var page = new ReviewDownloadsPage(service);
        Assert.AreEqual("No files to review", GetTitle(page));
        this.WriteFile("new.png", Now);
        Assert.AreEqual(CommandResultKind.KeepOpen, Act(page, "Refresh").Kind);

        var contents = page.GetContent();
        Assert.HasCount(2, contents);
        Assert.IsInstanceOfType<DownloadReviewCard>(contents[0]);
        Assert.IsInstanceOfType<IImageContent>(contents[1]);
        Assert.AreEqual("new.png", GetTitle(page));
    }

    private static ICommandResult Act(ReviewDownloadsPage page, string title)
    {
        return Invoke(FindCommand(page, title), page);
    }

    private static ICommandResult Invoke(ICommandContextItem item, ReviewDownloadsPage page)
    {
        return ((IInvokableCommand)item.Command).Invoke(page);
    }

    private static ICommandContextItem FindCommand(ReviewDownloadsPage page, string title)
    {
        return page.Commands.OfType<ICommandContextItem>().Single(item => item.Command.Name == title);
    }

    private static string? GetTitle(ReviewDownloadsPage page)
    {
        return ReadCardValue(page, "title");
    }

    private static string? ReadCardValue(ReviewDownloadsPage page, string property)
    {
        var card = page.GetContent().OfType<DownloadReviewCard>().Single();
        using var data = JsonDocument.Parse(card.DataJson);
        return data.RootElement.GetProperty(property).GetString();
    }

    private string WriteFile(string relative, DateTime timestampUtc, string text = "test data")
    {
        var path = Path.GetFullPath(relative, this._library.GetRoot());
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        File.SetCreationTimeUtc(path, timestampUtc);
        File.SetLastWriteTimeUtc(path, timestampUtc);
        return path;
    }

    private DownloadsService CreateService()
    {
        return new(this._library, new RuleStore(Path.Combine(this._temp.FullName, "rules.json")));
    }
}
