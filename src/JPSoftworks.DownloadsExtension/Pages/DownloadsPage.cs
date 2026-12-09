// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using JPSoftworks.DownloadsExtension.Files;
using JPSoftworks.DownloadsExtension.Helpers;

namespace JPSoftworks.DownloadsExtension.Pages;

[SuppressMessage(
    "Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "The one-shot timer disposes itself when the cache lease ends.")]
internal sealed partial class DownloadsPage : DynamicListPage
{
    private const int PageSize = 32;
    private const int IncrementalRefresh = -2;
    private const int CacheLifetimeMs = 30_000;

    private static readonly StringComparer NameComparer = StringComparer.Create(
        CultureInfo.CurrentCulture, CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);

    private static readonly MediumGridLayout GridLayout = new() { ShowTitle = true };
    private static readonly GalleryGridLayout GalleryLayout = new() { ShowTitle = true, ShowSubtitle = true };

    private readonly DownloadsService _service;
    private readonly string? _folder;
    private readonly int _recentLimit;
    private readonly DownloadSort _sort;
    private readonly ICommandContextItem _viewShortcut;
    private readonly ICommandContextItem _markAllSeen;
    private readonly ICommandContextItem? _browseFolders;
    private readonly Action _refresh;
    private readonly Lock _gate = new();
    private readonly CommandItem _empty;
    private RecentDownloads? _recentSnapshot;
    private DownloadEntry[]? _entries;
    private DownloadEntry[]? _matches;
    private CancellationTokenSource? _lookup;
    private IListItem[] _items = [];
    private WeakReference<IListItem>[]? _inactiveItems;
    private Timer? _cacheTimer;
    private long _cacheDeadline;
    private string? _error;
    private string? _searchError;
    private string[] _terms = [];
    private int _visibleCount = PageSize;
    private bool _itemsRequested;
    private bool _searchNeedsNotification;
    private bool _watching;

    internal DownloadsPage(
        DownloadsService service,
        string title,
        string? folder = null,
        int recentLimit = 0,
        ICommandContextItem? viewShortcut = null,
        ICommandContextItem? markAllSeen = null,
        ICommandContextItem? browseFolders = null)
    {
        this._service = service;
        this._folder = folder;
        this._recentLimit = recentLimit;
        var sourceRoot = folder is null ? null : service.Library.FindRoot(folder);
        var nested = folder is not null
                     && (service.Library.Locations.Length > 1
                         || !string.Equals(folder, service.Library.Root, StringComparison.OrdinalIgnoreCase));
        this.Name = nested ? "Browse folder" : "Open";
        this.Title = nested && sourceRoot is not null
            ? DownloadPresentation.FolderTitle(folder!, sourceRoot, DownloadPresentation.RootName(sourceRoot, service.Library))
            : title;
        this.Icon = recentLimit > 0 ? Icons.DownloadsArtwork : Icons.Folder;
        this.PlaceholderText = recentLimit > 0 ? "Search recent downloads" :
            nested ? "Search this folder and subfolders" : "Search Downloads and subfolders";
        this._empty = new CommandItem { Title = "This folder is empty", Icon = this.Icon };
        if (browseFolders is not null)
        {
            this._empty.MoreCommands = [browseFolders];
        }

        this.EmptyContent = this._empty;
        this._viewShortcut = viewShortcut ?? DownloadLayoutPickerPage.CreateShortcut(service);
        this._markAllSeen = markAllSeen ?? DownloadAction.CreateMarkAllSeenShortcut(service);
        this._browseFolders = browseFolders;
        this._refresh = () => this.Refresh();
        this._sort = new DownloadSort(this.SelectLayout, () => this.Refresh(reload: false, resetCount: true));
        this.Filters = this._sort;
        this.ApplyView();
    }

    private void SelectLayout(DownloadViewMode mode)
    {
        if (this._service.Rules.Read().View.Mode == mode)
        {
            this.OnPropertyChanged(nameof(this.Filters));
            return;
        }

        this._service.ChangeLayout(mode);
        lock (this._gate)
        {
            this.ApplyView();
        }
    }

    public override IListItem[] GetItems()
    {
        lock (this._gate)
        {
            this.TouchCache();
            var restored = this.RestoreCachedRows();
            if (!this._watching
                && this._recentLimit == 0
                && this._folder is not null
                && (this._service.Library.Locations.Length > 1
                    || !string.Equals(this._folder, this._service.Library.Root, StringComparison.OrdinalIgnoreCase)))
            {
                this._watching = true;
                WatchNestedFolder(this._service, new WeakReference<DownloadsPage>(this));
            }

            if (this._entries is null || (this._recentLimit > 0 && !ReferenceEquals(this._recentSnapshot, this._service.Recent)))
            {
                this.ReadEntries();
                if (restored)
                {
                    this.StartSearch();
                }

                if (this._lookup is null || this._items.Length == 0)
                {
                    this.UpdateItems();
                }
            }

            return this._items;
        }
    }

    public override void UpdateSearchText(string oldSearch, string newSearch)
    {
        bool changed;
        int count;
        lock (this._gate)
        {
            var terms = newSearch.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (terms.SequenceEqual(this._terms, StringComparer.OrdinalIgnoreCase))
            {
                return;
            }

            this.TouchCache();
            this.RestoreCachedRows();
            this._terms = terms;
            this._visibleCount = PageSize;
            this._matches = null;
            this._searchError = null;
            if (this._entries is null || terms.Length == 0)
            {
                this.ReadEntries();
            }

            this.StartSearch();
            changed = this.UpdateItems();
            count = this._items.Length;
        }

        if (changed)
        {
            this.RaiseItemsChanged(count);
        }
    }

    public override void LoadMore()
    {
        lock (this._gate)
        {
            this._visibleCount += PageSize;
        }

        this.Refresh(reload: false);
    }

    internal void Refresh(bool reload = true, bool resetCount = false)
    {
        bool changed;
        lock (this._gate)
        {
            this.TouchCache();
            changed = this.RefreshCore(reload, resetCount);
        }

        if (changed)
        {
            this.RaiseItemsChanged(IncrementalRefresh);
        }
    }

    internal void RefreshIfLoaded()
    {
        bool changed;
        lock (this._gate)
        {
            if (!this._itemsRequested && this._entries is null)
            {
                this.ApplyView();
                return;
            }

            changed = this._inactiveItems is not null || this.RefreshCore(reload: true, resetCount: false);
        }

        if (changed)
        {
            this.RaiseItemsChanged(IncrementalRefresh);
        }
    }

    private bool RefreshCore(bool reload, bool resetCount)
    {
        var restored = this.RestoreCachedRows();
        if (reload || this._entries is null)
        {
            this.ReadEntries();
        }

        if ((reload || restored) && this._lookup is null)
        {
            this.StartSearch();
        }

        if (resetCount)
        {
            this._visibleCount = PageSize;
        }

        if (restored && this._lookup is not null && this._items.Length > 0 && !resetCount)
        {
            this._searchNeedsNotification = true;
            return false;
        }

        return this.UpdateItems();
    }

    private void TouchCache()
    {
        this._itemsRequested = true;
        if (this._service.Lifetime.IsCancellationRequested)
        {
            return;
        }

        this._cacheDeadline = Environment.TickCount64 + CacheLifetimeMs;
        if (this._cacheTimer is null)
        {
            this._cacheTimer = new Timer(
                static state => ((DownloadsPage)state!).ExpireCache(Environment.TickCount64), this, CacheLifetimeMs, Timeout.Infinite);
            this._service.RetainPresentationCache();
        }
    }

    internal void ExpireCache(long now)
    {
        lock (this._gate)
        {
            if (this._cacheTimer is null)
            {
                return;
            }

            var remaining = this._cacheDeadline - now;
            if (!this._service.Lifetime.IsCancellationRequested && (remaining > 0 || this._lookup is not null))
            {
                this._cacheTimer.Change(remaining > 0 ? (int)remaining : CacheLifetimeMs, Timeout.Infinite);
                return;
            }

            this._cacheTimer.Dispose();
            this._cacheTimer = null;
            this._inactiveItems = Array.ConvertAll(this._items, item => new WeakReference<IListItem>(item));
            this._items = [];
            this._entries = null;
            this._matches = null;
            this._recentSnapshot = null;
        }

        this._service.ReleasePresentationCache();
    }

    private bool RestoreCachedRows()
    {
        if (this._inactiveItems is not { } rows)
        {
            return false;
        }

        // Reuse live rows when CmdPal still holds the page open.
        this._items = [.. rows.Select(row => row.TryGetTarget(out var item) ? item : null).OfType<IListItem>()];
        this._inactiveItems = null;
        return true;
    }

    private static void WatchNestedFolder(DownloadsService service, WeakReference<DownloadsPage> page)
    {
        service.Changed += OnChanged;

        void OnChanged()
        {
            if (page.TryGetTarget(out var target))
            {
                target.RefreshIfLoaded();
            }
            else
            {
                service.Changed -= OnChanged;
            }
        }
    }

    private void ReadEntries()
    {
        this._error = null;
        if (this._recentLimit > 0)
        {
            var recent = this._service.Recent;
            this._recentSnapshot = recent;
            var entries = recent?.Entries;
            this._entries = entries is not null && entries.Length > this._recentLimit ? entries[..this._recentLimit] : entries;
            this._error = recent?.Error;
            return;
        }

        try
        {
            var library = this._service.Library;
            var locations = library.Locations;
            this._entries = this._folder is null && locations.Length > 1
                ?
                [
                    .. locations.Select(location => new DownloadEntry(
                        location, DownloadPresentation.RootName(location, library), true, default, default, 0))
                ]
                : library.ReadFolder(this._folder ?? library.GetRoot());
        }
        catch (Exception ex) when (DownloadOrganizer.IsFileOperationError(ex))
        {
            this._error = "This Downloads folder is unavailable.";
            this._entries = [];
            this._matches = null;
            this._lookup?.Cancel();
        }
    }

    private void StartSearch()
    {
        this._lookup?.Cancel();
        this._lookup = null;
        this._searchNeedsNotification = false;
        if (this._recentLimit > 0 || this._terms.Length == 0 || this._error is not null || this._service.Lifetime.IsCancellationRequested)
        {
            return;
        }

        var lookup = CancellationTokenSource.CreateLinkedTokenSource(this._service.Lifetime);
        this._lookup = lookup;
        _ = this.SearchAsync(this._folder is { } folder ? [folder] : this._service.Library.Locations, this._terms, lookup);
    }

    private async Task SearchAsync(string[] folders, string[] terms, CancellationTokenSource lookup)
    {
        using var search = lookup;
        DownloadEntry[] matches = [];
        string? error = null;
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(120), search.Token).ConfigureAwait(false);
            if (folders.Length == 1)
            {
                matches = this._service.Library.SearchTree(folders[0], terms, search.Token);
            }
            else
            {
                var results = new List<DownloadEntry>();
                var searched = false;
                foreach (var folder in folders)
                {
                    try
                    {
                        results.AddRange(this._service.Library.SearchTree(folder, terms, search.Token));
                        searched = true;
                    }
                    catch (Exception ex) when (DownloadOrganizer.IsFileOperationError(ex))
                    {
                    }
                }

                matches = [.. results.DistinctBy(entry => entry.FullPath, StringComparer.OrdinalIgnoreCase)];
                if (!searched)
                {
                    error = "Could not search the configured Downloads folders.";
                }
            }
        }
        catch (OperationCanceledException) when (search.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (DownloadOrganizer.IsFileOperationError(ex))
        {
            error = "Could not finish searching subfolders.";
        }

        bool changed = false;
        lock (this._gate)
        {
            if (ReferenceEquals(this._lookup, lookup))
            {
                this._lookup = null;
                if (!search.IsCancellationRequested)
                {
                    this._matches = error is null ? matches : null;
                    this._searchError = error;
                    changed = this.UpdateItems() || this._searchNeedsNotification;
                    this._searchNeedsNotification = false;
                }
            }
        }

        if (changed)
        {
            this.RaiseItemsChanged(IncrementalRefresh);
        }
    }

    private bool UpdateItems()
    {
        var oldShowDetails = this.ShowDetails;
        var view = this.ApplyView();
        var automaticDetailsChanged = this.ShowDetails != oldShowDetails;
        var showRoot = this._service.Library.Locations.Length > 1;
        var showLocation = this._recentLimit == 0 ? this._terms.Length > 0 : showRoot;
        var matches = this._matches ?? (this._entries ?? []).Where(entry => DownloadLibrary.MatchesName(entry.Name, this._terms));
        var folders = matches.Where(static entry => entry.IsDirectory).OrderBy(static entry => entry.Name, NameComparer);
        var files = matches.Where(static entry => !entry.IsDirectory);
        var sort = this._sort.CurrentFilterId;
        var sorted = sort switch
        {
            DownloadSort.NameOrder => files.OrderBy(static entry => entry.Name, NameComparer),
            DownloadSort.OldestOrder => DownloadLibrary.OrderByModifiedTime(files, oldestFirst: true),
            DownloadSort.SizeOrder => files.OrderByDescending(static entry => entry.Size),
            _ => DownloadLibrary.OrderByModifiedTime(files),
        };
        var order = folders.ThenBy(static entry => entry.FullPath, NameComparer).Concat(
            sorted.ThenBy(static entry => entry.Name, NameComparer).ThenBy(static entry => entry.FullPath, NameComparer));
        var groupNew = this._recentLimit > 0 && this._service.Rules.Read().GroupNewDownloads;
        var visible = groupNew
            ? order.Select(WithUnseen).OrderByDescending(static item => item.Unseen).Take(this._visibleCount + 1).ToArray()
            : order.Take(this._visibleCount + 1).Select(WithUnseen).ToArray();

        var groupByDate = sort is not (DownloadSort.NameOrder or DownloadSort.SizeOrder);
        var fileSection = this._recentLimit == 0 ? "Files" : groupNew && visible.Any(item => item.Unseen) ? "Seen" : string.Empty;
        var today = DateOnly.FromDateTime(DateTime.Today);
        var existing = this._items.OfType<DownloadListItem>().ToDictionary(item => item.Entry.FullPath, StringComparer.Ordinal);
        var headers = this._items.OfType<Separator>().ToDictionary(item => item.Section!, StringComparer.Ordinal);
        var items = new List<IListItem>(visible.Length);
        var sections = visible.Take(this._visibleCount).GroupBy(item => item switch
        {
            { Entry.IsDirectory: true } => "Folders",
            { Unseen: true } when groupNew => "New",
            _ when groupByDate => DownloadPresentation.ModifiedDateSection(item.Entry.ModifiedUtc, today),
            _ => fileSection,
        });
        foreach (var section in sections)
        {
            if (section.Key.Length > 0)
            {
                items.Add(headers.TryGetValue(section.Key, out var header) ? header : new Separator(section.Key));
            }

            foreach (var (entry, unseen) in section)
            {
                if (this._service.Library.FindRoot(entry.FullPath) is not { } sourceRoot)
                {
                    continue;
                }

                if (existing.TryGetValue(entry.FullPath, out var item)
                    && entry == item.Entry
                    && item.ShowsLocation == showLocation
                    && item.IsUnseen == unseen
                    && item.SourceRoot == sourceRoot
                    && item.ShowsRoot == showRoot)
                {
                    item.UpdateView(view, automaticDetailsChanged);
                }
                else
                {
                    item = new DownloadListItem(
                        entry, this._service, this._refresh, sourceRoot, showRoot, showLocation, view, unseen, this._viewShortcut,
                        this._markAllSeen, this._browseFolders);
                }

                items.Add(item);
            }
        }

        var changed = !items.SequenceEqual(this._items);
        if (changed)
        {
            this._items = [.. items];
        }

        this.HasMoreItems = visible.Length > this._visibleCount;
        this.IsLoading = this._entries is null || this._lookup is not null;
        this.UpdateEmptyContent();
        return changed;

        (DownloadEntry Entry, bool Unseen) WithUnseen(DownloadEntry entry)
        {
            return (entry, this._service.IsUnseen(entry));
        }
    }

    private DownloadViewPreferences ApplyView()
    {
        var preferences = this._service.Rules.Read().View;
        this.ShowDetails = preferences.ShowDetails && preferences.Mode == DownloadViewMode.List;
        this.GridProperties = preferences.Mode switch
        {
            DownloadViewMode.Grid => GridLayout,
            DownloadViewMode.Gallery => GalleryLayout,
            _ => null,
        };
        if (this._sort.UpdateLayout(preferences.Mode))
        {
            this.OnPropertyChanged(nameof(this.Filters));
        }

        return preferences;
    }

    private void UpdateEmptyContent()
    {
        var error = this._error ?? this._searchError;
        if (error is not null)
        {
            this._empty.Title = error;
            this._empty.Subtitle
                = this._error is not null ? "Check that the folder is accessible, then try again." : "Try searching again.";
        }
        else if (this.IsLoading)
        {
            this._empty.Title = this._recentLimit > 0 ? "Loading recent downloads..." : "Searching subfolders...";
            this._empty.Subtitle = "";
        }
        else if (this._terms.Length > 0)
        {
            this._empty.Title = "No matches";
            this._empty.Subtitle = "Try another name or file extension.";
        }
        else
        {
            this._empty.Title = this._recentLimit > 0 ? "No recent downloads" : "This folder is empty";
            this._empty.Subtitle = "";
        }
    }
}
