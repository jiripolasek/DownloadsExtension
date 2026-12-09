// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using JPSoftworks.DownloadsExtension.Files;
using JPSoftworks.DownloadsExtension.Helpers;
using JPSoftworks.DownloadsExtension.Pages;

namespace JPSoftworks.DownloadsExtension;

public sealed partial class DownloadsCommandsProvider : CommandProvider
{
    private static readonly string StateFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JPSoftworks", "DownloadsExtension");

    private readonly DownloadsService _service;
    private readonly DownloadsPage _browse;
    private readonly DownloadsPage _recent;
    private readonly DownloadsPage _dockRecent;
    private readonly RecentDownloadsItem _recentItem;
    private readonly RecentDownloadsItem _dockItem;
    private readonly Lock _latestCommandsGate = new();
    private readonly CommandItem[] _latestCommands;
    private readonly ICommandItem[] _commands;
    private readonly WrappedDockItem _dockBand;

    public DownloadsCommandsProvider()
        : this(CmdPalHost.Detect())
    {
    }

    private DownloadsCommandsProvider(CmdPalHost host)
        : this(
            new DownloadLibrary(DownloadsKnownFolder.Resolve()), new RuleStore(Path.Combine(StateFolder, "rules.json")), StateFolder,
            host.SupportsShellIcons, host.SupportsFolderList, host: host)
    {
    }

    internal DownloadsCommandsProvider(
        DownloadLibrary library,
        RuleStore rules,
        string? stateFolder = null,
        bool supportsShellIcons = false,
        bool supportsFolderList = false,
        bool? sortingAndOrganizationEnabled = null,
        bool? reviewDownloadsEnabled = null,
        CmdPalHost host = default)
    {
        this.Id = CommandIds.Provider;
        this.DisplayName = "Downloads";
        this.Icon = Icons.LogoArtwork;
        this._service = new DownloadsService(
            library, rules, stateFolder is null ? null : Path.Combine(stateFolder, "unseen.json"), supportsShellIcons,
            sortingAndOrganizationEnabled, host.SupportsInlineImagePreviews);

        var reviewEnabled = reviewDownloadsEnabled ?? FeatureFlags.ReviewDownloads;
        var viewSettings = new DownloadViewSettingsPage(this._service);
        var viewShortcut = DownloadLayoutPickerPage.CreateShortcut(this._service);
        var markAllSeen = DownloadAction.CreateMarkAllSeenShortcut(this._service);
        var settings = new DownloadsSettingsPage(
            new DownloadSettingsManager(this._service, supportsFolderList), viewSettings, this._service.SortingAndOrganizationEnabled,
            reviewEnabled) { Id = CommandIds.Settings };
        this.Settings = settings;

        this._browse = new DownloadsPage(this._service, "Browse download folders", viewShortcut: viewShortcut, markAllSeen: markAllSeen)
        {
            Id = CommandIds.Browse, Name = "Browse folders",
        };
        var browseFolders = new CommandContextItem(this._browse) { RequestedShortcut = KeyChords.BrowseFolders };
        this._recent = this.CreateRecentPage(CommandIds.Recent, viewShortcut, markAllSeen, browseFolders);
        this._dockRecent = this.CreateRecentPage(CommandIds.DockRecent, viewShortcut, markAllSeen, browseFolders);

        var review = reviewEnabled ? new ReviewDownloadsPage(this._service) : null;
        var organize = this._service.SortingAndOrganizationEnabled ? new OrganizeDownloadsPage(this._service, review) : null;
        var refresh = new CommandContextItem(new DownloadAction("Refresh Downloads", Icons.Refresh, this.RefreshDownloads));
        IContextItem[] recentActions = [new CommandContextItem(settings) { Title = "Settings" }, browseFolders, markAllSeen, refresh];
        this._recentItem = new RecentDownloadsItem(this._recent, this._service) { MoreCommands = recentActions };
        this._recentItem.GetProperties()["Microsoft.CommandPalette.DockCommandId"] = CommandIds.Dock;

        var browseCommand = this.CreateBrowseCommand(settings, review, organize, refresh);
        this._latestCommands =
        [
            this.CreateLatestFileCommand(
                CommandIds.CopyLatest, "Copy latest download", Icons.Copy, DownloadAction.CopyFile, Icons.CopyArtwork),
            this.CreateLatestFileCommand(
                CommandIds.CopyLatestPath, "Copy path to latest download", Icons.Link, DownloadAction.CopyPath, Icons.CopyPathArtwork),
            this.CreateLatestFileCommand(
                CommandIds.OpenLatest, "Open latest download", Icons.Open, DownloadAction.OpenPath, Icons.OpenFileArtwork),
            this.CreateLatestFileCommand(
                CommandIds.ShowLatest, "Show latest download", Icons.Open, DownloadAction.ShowPath, Icons.OpenFolderArtwork),
        ];
        this._commands = this.CreateTopLevelCommands(browseCommand, organize, review);

        this._dockItem = new RecentDownloadsItem(this._dockRecent, this._service) { MoreCommands = recentActions };
        this._dockBand = new WrappedDockItem([this._dockItem], CommandIds.Dock, "Recent downloads")
        {
            Icon = Icons.DownloadsArtwork, Subtitle = "Search and open recent files",
        };

        this._service.Changed += this.RefreshPages;
        this._service.UnseenChanged += this._recentItem.UpdateBadge;
        this._service.UnseenChanged += this._dockItem.UpdateBadge;
        this._service.RefreshSoon();
    }

    public override ICommandItem[] TopLevelCommands()
    {
        return this._commands;
    }

    public override ICommandItem[] GetDockBands()
    {
        return [this._dockBand];
    }

    public override void Dispose()
    {
        this._service.Changed -= this.RefreshPages;
        this._service.UnseenChanged -= this._recentItem.UpdateBadge;
        this._service.UnseenChanged -= this._dockItem.UpdateBadge;
        this._service.Dispose();
        base.Dispose();
    }

    private DownloadsPage CreateRecentPage(
        string id,
        ICommandContextItem viewShortcut,
        ICommandContextItem markAllSeen,
        ICommandContextItem browseFolders)
    {
        return new DownloadsPage(
            this._service, "Recent downloads", recentLimit: DownloadsService.RecentLimit, viewShortcut: viewShortcut,
            markAllSeen: markAllSeen, browseFolders: browseFolders) { Id = id };
    }

    private CommandItem CreateBrowseCommand(
        DownloadsSettingsPage settings,
        ReviewDownloadsPage? review,
        OrganizeDownloadsPage? organize,
        CommandContextItem refresh)
    {
        var openFolder = DownloadAction.Open("Open primary download folder", Icons.Folder, this._service.Library.GetRoot);
        List<IContextItem> actions = [new CommandContextItem(openFolder)];
        if (review is not null)
        {
            actions.Add(new CommandContextItem(review));
        }

        if (organize is not null)
        {
            actions.Add(new CommandContextItem(organize));
        }

        actions.Add(new CommandContextItem(settings));
        actions.Add(refresh);

        return new CommandItem(this._browse)
        {
            Title = "Browse download folders", Icon = Icons.BrowseArtwork, MoreCommands = [.. actions],
        };
    }

    private ICommandItem[] CreateTopLevelCommands(CommandItem browse, OrganizeDownloadsPage? organize, ReviewDownloadsPage? review)
    {
        List<ICommandItem> commands = [this._recentItem, browse];
        if (organize is not null)
        {
            commands.Add(new CommandItem(organize) { Subtitle = "Manage sorting and cleanup rules", Icon = Icons.OrganizeArtwork });
        }

        if (review is not null)
        {
            commands.Add(
                new CommandItem(review) { Subtitle = "Keep, skip, move, or recycle one file at a time", Icon = Icons.ReviewArtwork, });
        }

        return [.. commands, .. this._latestCommands];
    }

    private CommandItem CreateLatestFileCommand(
        string id,
        string name,
        IconInfo glyph,
        Func<string, CommandResult> invoke,
        IconInfo homeIcon)
    {
        var action = new DownloadAction(
            name, glyph, () =>
            {
                var snapshot = this._service.Recent;
                var file = snapshot is null ? this._service.Library.ReadRecent(1).FirstOrDefault() : snapshot.Entries.FirstOrDefault();
                if (file is null)
                {
                    return DownloadAction.Toast("No completed downloads found.");
                }

                return DownloadAction.RunForFile(this._service, file.FullPath, invoke);
            }) { Id = id };
        return new CommandItem(action) { Icon = homeIcon };
    }

    private CommandResult RefreshDownloads()
    {
        this._service.RefreshSoon();
        this._browse.Refresh();
        return CommandResult.KeepOpen();
    }

    private void RefreshPages()
    {
        lock (this._latestCommandsGate)
        {
            var name = this._service.Recent?.Entries.FirstOrDefault()?.Name ?? string.Empty;
            foreach (var command in this._latestCommands)
            {
                command.Subtitle = name;
            }
        }

        this._browse.RefreshIfLoaded();
        this._recent.RefreshIfLoaded();
        this._dockRecent.RefreshIfLoaded();
    }
}
