// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;
using JPSoftworks.DownloadsExtension.Helpers;

namespace JPSoftworks.DownloadsExtension.Files;

internal sealed partial class DownloadsService : IDisposable
{
    internal event Action? Changed;

    internal event Action? UnseenChanged;

    internal const int RecentLimit = 100;
    private const int WatcherBatchDelay = 350;
    private const int RetryDelay = 20_000;
    private const long IdleScanAllowance = 2 * 1024 * 1024;
    private const long Unscheduled = long.MaxValue;
    private readonly Timer _timer;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Lock _recentGate = new();
    private readonly Lock _scheduleGate = new();
    private readonly string? _unseenPath;
    private readonly string? _unseenMutexName;
    private readonly Dictionary<string, UnseenDownloads> _unseen = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, FileSystemWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase);
    private FileSystemWatcher? _unseenWatcher;
    private RecentDownloads? _recent;
    private string[] _recentRoots = [];
    private long _nextAutomaticRun;
    private long _refreshDue = Unscheduled;
    private long _timerDue = Unscheduled;
    private bool _restartWatcher;
    private bool _running;
    private int _presentationCaches;
    private int _reclaimingIdleMemory;
    private long _managedBytesAfterReclaim;
    private int _disposed;

    internal DownloadLibrary Library { get; }

    internal RuleStore Rules { get; }

    internal DownloadOrganizer Organizer { get; }

    internal bool SupportsShellIcons { get; }

    internal bool SupportsInlineImagePreviews { get; }

    internal bool SortingAndOrganizationEnabled { get; }

    internal CancellationToken Lifetime { get; }

    private bool IsDisposed => Volatile.Read(ref this._disposed) != 0;

    internal RecentDownloads? Recent => Volatile.Read(ref this._recent);

    internal DownloadsService(
        DownloadLibrary library,
        RuleStore rules,
        string? unseenPath = null,
        bool supportsShellIcons = false,
        bool? sortingAndOrganizationEnabled = null,
        bool supportsInlineImagePreviews = false)
    {
        this.SortingAndOrganizationEnabled = sortingAndOrganizationEnabled ?? FeatureFlags.SortingAndOrganization;
        this.Library = library;
        this.Library.SetLocations(rules.Read().DownloadFolders);
        this.Rules = rules;
        this.Organizer = new DownloadOrganizer(library);
        this.SupportsShellIcons = supportsShellIcons;
        this.SupportsInlineImagePreviews = supportsInlineImagePreviews;
        if (unseenPath is not null)
        {
            this._unseenPath = Path.GetFullPath(unseenPath);
            var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(this._unseenPath.ToUpperInvariant())));
            this._unseenMutexName = @"Local\JPSoftworks.DownloadsExtension.Unseen." + key;
        }

        this.Lifetime = this._lifetime.Token;
        this._timer = new Timer(this.Tick, null, Timeout.Infinite, Timeout.Infinite);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref this._disposed, 1) != 0)
        {
            return;
        }

        this._lifetime.Cancel();
        this._lifetime.Dispose();
        bool stopWatchers;
        lock (this._scheduleGate)
        {
            this._timer.Dispose();
            stopWatchers = !this._running;
        }

        if (stopWatchers)
        {
            this.StopWatchers();
        }
    }

    internal void RetainPresentationCache()
    {
        Interlocked.Increment(ref this._presentationCaches);
    }

    internal void ReleasePresentationCache()
    {
        if (Interlocked.Decrement(ref this._presentationCaches) == 0)
        {
            this.ReclaimIdleMemory(presentationExpired: true);
        }
    }

    private void ReclaimIdleMemory(bool presentationExpired)
    {
        if (this.IsDisposed
            || Volatile.Read(ref this._presentationCaches) != 0
            || Interlocked.CompareExchange(ref this._reclaimingIdleMemory, 1, 0) != 0)
        {
            return;
        }

        try
        {
            var baseline = this._managedBytesAfterReclaim;
            if (!presentationExpired && (baseline == 0 || GC.GetTotalMemory(false) < baseline + IdleScanAllowance))
            {
                return;
            }

            if (!this.IsDisposed && Volatile.Read(ref this._presentationCaches) == 0)
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                this._managedBytesAfterReclaim = GC.GetTotalMemory(false);
            }
        }
        finally
        {
            Volatile.Write(ref this._reclaimingIdleMemory, 0);
        }
    }

    internal void ChangeView(DownloadViewPreferences preferences, bool? groupNewDownloads)
    {
        this.Rules.Change(settings => settings with
        {
            View = preferences, GroupNewDownloads = groupNewDownloads ?? settings.GroupNewDownloads,
        });
        this.Changed?.Invoke();
    }

    internal void ChangeLayout(DownloadViewMode mode)
    {
        this.Rules.Change(settings => settings with { View = settings.View with { Mode = mode } });
        this.Changed?.Invoke();
    }

    internal void ChangeLocations(string[] paths)
    {
        var locations = DownloadLibrary.NormalizeLocations(paths);
        foreach (var location in locations.Except(this.Library.Locations, StringComparer.OrdinalIgnoreCase))
        {
            var attributes = File.GetAttributes(location);
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
            {
                throw new ArgumentException($"Choose an existing folder: {location}");
            }
        }

        lock (this._recentGate)
        {
            if (locations.SequenceEqual(this.Rules.Read().DownloadFolders, StringComparer.OrdinalIgnoreCase))
            {
                return;
            }

            this.Rules.Change(settings => settings with { DownloadFolders = locations });
            this.Library.SetLocations(locations);
            foreach (var removed in this._unseen.Keys.Except(this.Library.Locations, StringComparer.OrdinalIgnoreCase).ToArray())
            {
                this._unseen.Remove(removed);
            }

            this._recentRoots = [];
            Volatile.Write(ref this._recent, null);
        }

        this.RequestRefresh(0, restartWatcher: true);
        this.RefreshSeenState();
    }

    internal bool IsUnseen(DownloadEntry file)
    {
        lock (this._recentGate)
        {
            return !file.IsDirectory
                   && this.Library.FindRoot(file.FullPath) is { } root
                   && this._unseen.TryGetValue(root, out var state)
                   && state.IsUnseen(root, file);
        }
    }

    internal void MarkSeen(DownloadEntry file)
    {
        var changed = this.WithUnseenLock(() =>
        {
            lock (this._recentGate)
            {
                if (this.IsDisposed
                    || this.Library.FindRoot(file.FullPath) is not { } root
                    || !string.Equals(Path.GetDirectoryName(file.FullPath), root, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                var state = this.GetUnseenState(root);
                var before = state.UnseenCount;
                var wasUnseen = state.MarkSeen(root, file);
                var difference = state.UnseenCount - before;
                this.RetryUnseenSaveIfNeeded();
                if (difference != 0 && this.Recent is { } snapshot && this._recentRoots.Contains(root, StringComparer.OrdinalIgnoreCase))
                {
                    Volatile.Write(ref this._recent, snapshot with { UnseenCount = snapshot.UnseenCount + difference });
                }

                return wasUnseen || difference != 0;
            }
        });

        if (changed)
        {
            this.RefreshSeenState();
        }
    }

    internal void MarkAllSeen()
    {
        var changed = this.WithUnseenLock(() =>
        {
            lock (this._recentGate)
            {
                if (this.IsDisposed)
                {
                    return false;
                }

                var changed = false;
                foreach (var root in this.Library.Locations)
                {
                    var state = this.GetUnseenState(root);
                    changed |= state.UnseenCount > 0;
                    state.MarkAllSeen();
                }

                this.RetryUnseenSaveIfNeeded();
                if (this.Recent is { UnseenCount: > 0 } snapshot)
                {
                    Volatile.Write(ref this._recent, snapshot with { UnseenCount = 0 });
                    return true;
                }

                return changed;
            }
        });

        if (changed)
        {
            this.RefreshSeenState();
        }
    }

    private void RefreshSeenState()
    {
        this.UnseenChanged?.Invoke();
        this.Changed?.Invoke();
    }

    internal void RefreshSoon()
    {
        this.RequestRefresh(0);
    }

    private void RequestRefresh(int delay, bool restartWatcher = false)
    {
        lock (this._scheduleGate)
        {
            if (this.IsDisposed)
            {
                return;
            }

            var now = Environment.TickCount64;
            this._refreshDue = Math.Min(this._refreshDue, now + delay);
            this._restartWatcher |= restartWatcher;
            this.ScheduleNextTick(now, this.Rules.Read());
        }
    }

    private void ScheduleNextTick(long now, DownloadRules settings)
    {
        if (this._running)
        {
            return;
        }

        var due = this.CanSortAutomatically(settings) ? Math.Min(this._refreshDue, this._nextAutomaticRun) : this._refreshDue;
        if (due != this._timerDue)
        {
            this._timerDue = due;
            this._timer.Change(due == Unscheduled ? Timeout.Infinite : (int)Math.Max(0, due - now), Timeout.Infinite);
        }
    }

    private bool CanSortAutomatically(DownloadRules settings)
    {
        return this.SortingAndOrganizationEnabled && settings.Automatic && settings.Rules.Length > 0;
    }

    private void Tick(object? state)
    {
        DownloadRules settings;
        bool refresh;
        bool runAutomatic;
        bool restartWatcher;
        lock (this._scheduleGate)
        {
            if (this.IsDisposed || this._running)
            {
                return;
            }

            var now = Environment.TickCount64;
            this._timerDue = Unscheduled;
            settings = this.Rules.Read();
            refresh = this._refreshDue <= now;
            runAutomatic = this.CanSortAutomatically(settings) && this._nextAutomaticRun <= now;
            if (!refresh && !runAutomatic)
            {
                this.ScheduleNextTick(now, settings);
                return;
            }

            this._running = true;
            restartWatcher = refresh && this._restartWatcher;
            if (refresh)
            {
                this._refreshDue = Unscheduled;
                this._restartWatcher = false;
            }

            if (runAutomatic)
            {
                this._nextAutomaticRun = now + RetryDelay;
            }
        }

        try
        {
            if (restartWatcher)
            {
                this.StopWatchers();
            }

            this.EnsureWatchers();
            if (runAutomatic && !this.IsDisposed)
            {
                try
                {
                    var plan = this.Organizer.Plan(settings.Rules, DateTime.UtcNow);
                    refresh |= this.Organizer.Apply(plan, () => !this.IsDisposed && ReferenceEquals(this.Rules.Read(), settings)) > 0;
                }
                catch (Exception ex) when (DownloadOrganizer.IsFileOperationError(ex))
                {
                    // Retry when Downloads is available again.
                }
            }

            if (refresh && !this.IsDisposed)
            {
                this.RefreshRecent();
                if (!this.IsDisposed)
                {
                    this.Changed?.Invoke();
                    // The watcher has published the badge and released its scan buffers.
                    this.ReclaimIdleMemory(presentationExpired: false);
                }
            }
        }
        catch (Exception ex)
        {
            Logger.LogWarning($"Unable to refresh Downloads {ExceptionDiagnostics.Summarize(ex)}");
        }
        finally
        {
            lock (this._scheduleGate)
            {
                this._running = false;
                if (!this.IsDisposed)
                {
                    var now = Environment.TickCount64;
                    if (this._watchers.Count < this.Library.Locations.Length
                        || (this._unseenPath is not null && this._unseenWatcher is null))
                    {
                        this._refreshDue = Math.Min(this._refreshDue, now + RetryDelay);
                    }

                    this.ScheduleNextTick(now, this.Rules.Read());
                }
            }

            if (this.IsDisposed)
            {
                this.StopWatchers();
            }
        }
    }

    private void RefreshRecent()
    {
        string[] locations;
        Dictionary<string, UnseenDownloads.ScanVersion> versions;
        lock (this._recentGate)
        {
            locations = this.Library.Locations;
            versions = locations.ToDictionary(root => root, root => this.GetUnseenState(root).GetScanVersion(),
                StringComparer.OrdinalIgnoreCase);
        }

        var available = this.Library.ReadRecentFolders(locations).ToArray();
        var entries = DownloadLibrary.Newest(available.SelectMany(folder => folder.Files), RecentLimit);
        var countChanged = this.WithUnseenLock(() =>
        {
            lock (this._recentGate)
            {
                if (this.IsDisposed || !ReferenceEquals(locations, this.Library.Locations))
                {
                    return false;
                }

                // Acknowledgments and other providers' saves can make the directory listing stale.
                if (available.Any(folder => this.GetUnseenState(folder.Root).GetScanVersion() != versions[folder.Root]))
                {
                    this.RequestRefresh(0);
                    return false;
                }

                var count = available.Sum(folder =>
                    this.GetUnseenState(folder.Root).Scan(folder.Root, folder.Files, versions[folder.Root].CanRead));
                this.RetryUnseenSaveIfNeeded();
                var changed = count != (this.Recent?.UnseenCount ?? 0);
                this._recentRoots = [.. available.Select(folder => folder.Root)];
                Volatile.Write(
                    ref this._recent,
                    new RecentDownloads(entries, count, available.Length == 0 ? "The configured Downloads folders are unavailable." : null));
                return changed;
            }
        });

        if (available.Length < locations.Length)
        {
            this.RequestRefresh(RetryDelay);
        }

        if (countChanged)
        {
            this.UnseenChanged?.Invoke();
        }
    }

    private bool WithUnseenLock(Func<bool> update)
    {
        if (this._unseenMutexName is null)
        {
            return update();
        }

        using var mutex = new Mutex(initiallyOwned: false, this._unseenMutexName);
        try
        {
            mutex.WaitOne();
        }
        catch (AbandonedMutexException)
        {
            // Replacement saves leave the published snapshot intact.
        }

        try
        {
            return update();
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    private void RetryUnseenSaveIfNeeded()
    {
        if (this._unseen.Values.Any(state => state.NeedsSaveRetry))
        {
            this.RequestRefresh(RetryDelay);
        }
    }

    private UnseenDownloads GetUnseenState(string root)
    {
        if (!this._unseen.TryGetValue(root, out var state))
        {
            var path = this._unseenPath;
            if (path is not null && !string.Equals(root, this.Library.DefaultRoot, StringComparison.OrdinalIgnoreCase))
            {
                var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root.ToUpperInvariant())));
                path = Path.ChangeExtension(path, key + ".json");
            }

            state = new UnseenDownloads(path);
            this._unseen.Add(root, state);
        }

        return state;
    }

    private void EnsureWatchers()
    {
        if (this._unseenPath is { } path && this._unseenWatcher is null)
        {
            this.StartUnseenWatcher(path);
        }

        foreach (var root in this.Library.Locations)
        {
            if (!this._watchers.ContainsKey(root) && Directory.Exists(root))
            {
                this.StartWatcher(root);
            }
        }
    }

    private void StartUnseenWatcher(string path)
    {
        FileSystemWatcher? watcher = null;
        try
        {
            var directory = Directory.CreateDirectory(Path.GetDirectoryName(path)!).FullName;
            watcher = new FileSystemWatcher(directory)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
            };
            watcher.Filters.Add(Path.GetFileName(path));
            watcher.Filters.Add(Path.GetFileNameWithoutExtension(path) + ".*" + Path.GetExtension(path));
            watcher.Changed += (_, _) => this.RequestRefresh(WatcherBatchDelay);
            watcher.Created += (_, _) => this.RequestRefresh(WatcherBatchDelay);
            watcher.Deleted += (_, _) => this.RequestRefresh(WatcherBatchDelay);
            watcher.Renamed += (_, _) => this.RequestRefresh(WatcherBatchDelay);
            watcher.Error += (_, _) => this.RequestRefresh(WatcherBatchDelay, restartWatcher: true);
            watcher.EnableRaisingEvents = true;
            this._unseenWatcher = watcher;
        }
        catch (Exception ex) when (DownloadOrganizer.IsFileOperationError(ex))
        {
            watcher?.Dispose();
        }
    }

    private void StartWatcher(string root)
    {
        FileSystemWatcher? watcher = null;
        try
        {
            watcher = new FileSystemWatcher(root)
            {
                IncludeSubdirectories = true,
                NotifyFilter
                    = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Attributes,
            };
            watcher.Changed += (_, change) =>
            {
                if (!DownloadLibrary.IsIgnoredFileName(Path.GetFileName(change.Name.AsSpan())))
                {
                    this.RequestRefresh(WatcherBatchDelay);
                }
            };
            watcher.Created += (_, _) => this.RequestRefresh(WatcherBatchDelay);
            watcher.Deleted += (_, _) => this.RequestRefresh(WatcherBatchDelay);
            watcher.Renamed += (_, _) => this.RequestRefresh(WatcherBatchDelay);
            watcher.Error += (_, _) => this.RequestRefresh(WatcherBatchDelay, restartWatcher: true);
            watcher.EnableRaisingEvents = true;
            this._watchers.Add(root, watcher);
        }
        catch (Exception ex) when (DownloadOrganizer.IsFileOperationError(ex))
        {
            watcher?.Dispose();
        }
    }

    private void StopWatchers()
    {
        Interlocked.Exchange(ref this._unseenWatcher, null)?.Dispose();
        var watchers = Interlocked.Exchange(ref this._watchers, new(StringComparer.OrdinalIgnoreCase));
        foreach (var watcher in watchers.Values)
        {
            watcher.Dispose();
        }
    }
}
