// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Text.Json;

namespace JPSoftworks.DownloadsExtension.Files;

internal sealed class UnseenDownloads
{
    private readonly string? _path;
    private Dictionary<string, DateTime>? _pendingAcknowledgments;
    private DownloadSnapshot? _current;
    private DownloadSnapshotVersion? _loadedVersion;
    private long _acknowledgments;
    private bool _savePending;

    internal bool NeedsSaveRetry => this._path is not null && this._savePending;

    internal int UnseenCount { get; private set; }

    public UnseenDownloads(string? path)
    {
        this._path = path;
    }

    internal ScanVersion GetScanVersion()
    {
        try
        {
            return new(this._acknowledgments, this._path is null ? null : DownloadSnapshotVersion.Read(this._path));
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return new(this._acknowledgments, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(this._acknowledgments, null, CanRead: false);
        }
    }

    internal int Scan(string root, DownloadEntry[] files, bool canReadSnapshot = true)
    {
        var canSave = canReadSnapshot && this.Reload();
        this._savePending |= !canSave;
        var previous = string.Equals(this._current?.Root, root, StringComparison.OrdinalIgnoreCase) ? this._current : null;
        var rootPrefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        if (previous is not null && Matches(previous.Files, rootPrefix, files))
        {
            this.Save(canSave, afterScan: true);
            return this.UnseenCount;
        }

        var next = new Dictionary<string, ObservedDownload>(files.Length, StringComparer.OrdinalIgnoreCase);
        var knownFiles = previous?.Files.GetAlternateLookup<ReadOnlySpan<char>>() ?? default;
        foreach (var file in files)
        {
            var relativePath = RelativePath(rootPrefix, file.FullPath);
            if (previous is not null && knownFiles.TryGetValue(relativePath, out var key, out var known))
            {
                next[key] = known.CreatedUtc == file.CreatedUtc ? known : new ObservedDownload(file.CreatedUtc, Unseen: true);
            }
            else
            {
                next[relativePath.ToString()] = new ObservedDownload(file.CreatedUtc, previous is not null);
            }
        }

        if (previous is not null)
        {
            // Carry seen state across a move when it has a single possible match.
            var missing = previous.Files.Where(file => !next.ContainsKey(file.Key)).ToLookup(file => file.Value.CreatedUtc);
            var added = next.Where(file => !previous.Files.ContainsKey(file.Key)).ToLookup(file => file.Value.CreatedUtc);
            foreach (var group in added)
            {
                if (group.Count() == 1 && missing[group.Key].Count() == 1)
                {
                    next[group.First().Key] = missing[group.Key].First().Value;
                }
            }
        }

        this.ApplyPendingAcknowledgments(next);
        if (previous is null
            || previous.Files.Count != next.Count
            || next.Any(file => !previous.Files.TryGetValue(file.Key, out var old) || old != file.Value))
        {
            this._current = new DownloadSnapshot(root, next);
            this.UnseenCount = next.Values.Count(file => file.Unseen);
            this._savePending = true;
        }

        this.Save(canSave, afterScan: true);
        return this.UnseenCount;
    }

    private static bool Matches(Dictionary<string, ObservedDownload> observed, string rootPrefix, DownloadEntry[] files)
    {
        if (observed.Count != files.Length)
        {
            return false;
        }

        var knownFiles = observed.GetAlternateLookup<ReadOnlySpan<char>>();
        foreach (var file in files)
        {
            var path = RelativePath(rootPrefix, file.FullPath);
            if (!knownFiles.TryGetValue(path, out var key, out var known)
                || !path.SequenceEqual(key)
                || known.CreatedUtc != file.CreatedUtc)
            {
                return false;
            }
        }

        return true;
    }

    private static ReadOnlySpan<char> RelativePath(string rootPrefix, string fullPath)
    {
        return fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)
            ? fullPath.AsSpan(rootPrefix.Length)
            : Path.GetRelativePath(rootPrefix, fullPath);
    }

    internal bool IsUnseen(string root, DownloadEntry file)
    {
        return string.Equals(this._current?.Root, root, StringComparison.OrdinalIgnoreCase)
               && this._current!.Files.TryGetValue(Path.GetRelativePath(root, file.FullPath), out var known)
               && known.Unseen
               && known.CreatedUtc == file.CreatedUtc;
    }

    internal bool MarkSeen(string root, DownloadEntry file)
    {
        var wasUnseen = this.IsUnseen(root, file);
        var canSave = this.Reload();
        if (this._current is not { } current || !string.Equals(current.Root, root, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var relativePath = Path.GetRelativePath(root, file.FullPath);
        var known = current.Files.GetValueOrDefault(relativePath);
        var seen = new ObservedDownload(file.CreatedUtc, Unseen: false);
        if (known == seen)
        {
            this.Save(canSave);
            return wasUnseen;
        }

        this.Acknowledge(current.Files, relativePath, seen);
        if (known.Unseen)
        {
            this.UnseenCount--;
        }

        this.Save(canSave);
        return wasUnseen || (known.Unseen && known.CreatedUtc == file.CreatedUtc);
    }

    internal void MarkAllSeen()
    {
        // A failed save can leave locally visible files out of the disk snapshot.
        this.AcknowledgeAll();
        var canSave = this.Reload();
        this.AcknowledgeAll();
        this.Save(canSave);
    }

    private void AcknowledgeAll()
    {
        if (this.UnseenCount == 0 || this._current is not { } current)
        {
            return;
        }

        foreach (var (name, file) in current.Files)
        {
            if (file.Unseen)
            {
                this.Acknowledge(current.Files, name, file with { Unseen = false });
            }
        }

        this.UnseenCount = 0;
    }

    private void Acknowledge(Dictionary<string, ObservedDownload> files, string name, ObservedDownload seen)
    {
        files[name] = seen;
        this._acknowledgments++;
        if (this._path is not null)
        {
            this._pendingAcknowledgments ??= new(StringComparer.OrdinalIgnoreCase);
            this._pendingAcknowledgments[name] = seen.CreatedUtc;
            this._savePending = true;
        }
    }

    private bool Reload()
    {
        if (this._path is null)
        {
            return true;
        }

        try
        {
            using var stream = DownloadSnapshotVersion.Open(this._path);
            var version = DownloadSnapshotVersion.Read(stream);
            if (this._loadedVersion == version)
            {
                return true;
            }

            var snapshot = JsonSerializer.Deserialize(stream, DownloadSnapshotJsonContext.Default.DownloadSnapshot);
            if (snapshot?.Files is not null && !string.IsNullOrEmpty(snapshot.Root))
            {
                this._current = snapshot with { Files = new(snapshot.Files, StringComparer.OrdinalIgnoreCase) };
                this.ApplyPendingAcknowledgments(this._current.Files, includeMissing: true);
                this.UnseenCount = this._current.Files.Values.Count(file => file.Unseen);
                this._loadedVersion = version;
                return true;
            }
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            Logger.LogWarning($"Unable to read unseen Downloads state {Helpers.ExceptionDiagnostics.Summarize(ex)}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.LogWarning($"Unable to read unseen Downloads state {Helpers.ExceptionDiagnostics.Summarize(ex)}");
            this._savePending = true;
            return false;
        }

        this._loadedVersion = null;
        this._savePending |= this._current is not null;
        return true;
    }

    private void ApplyPendingAcknowledgments(Dictionary<string, ObservedDownload> files, bool includeMissing = false)
    {
        if (this._pendingAcknowledgments is null)
        {
            return;
        }

        foreach (var (name, createdUtc) in this._pendingAcknowledgments)
        {
            if (files.TryGetValue(name, out var file) && file.CreatedUtc == createdUtc)
            {
                files[name] = file with { Unseen = false };
            }
            else if (includeMissing)
            {
                files.TryAdd(name, new ObservedDownload(createdUtc, Unseen: false));
            }
        }
    }

    private void Save(bool canSave, bool afterScan = false)
    {
        if (!canSave || !this._savePending || this._path is null || this._current is not { } current)
        {
            return;
        }

        var temporary = this._path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(this._path)!);
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, current, DownloadSnapshotJsonContext.Default.DownloadSnapshot);
            }

            var version = DownloadSnapshotVersion.Read(temporary);
            File.Move(temporary, this._path, overwrite: true);
            this._loadedVersion = version;
            if (!afterScan && this._pendingAcknowledgments is { } pending)
            {
                foreach (var (name, createdUtc) in pending)
                {
                    if (current.Files.TryGetValue(name, out var file) && file.CreatedUtc == createdUtc && !file.Unseen)
                    {
                        pending.Remove(name);
                    }
                }
            }

            this._savePending = !afterScan && this._pendingAcknowledgments is { Count: > 0 };
            if (!this._savePending)
            {
                this._pendingAcknowledgments = null;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.LogWarning($"Unable to save unseen Downloads state {Helpers.ExceptionDiagnostics.Summarize(ex)}");
            try
            {
                File.Delete(temporary);
            }
            catch (Exception cleanupError) when (cleanupError is IOException or UnauthorizedAccessException)
            {
                // Retry the state save on the next scan.
            }
        }
    }

    internal readonly record struct ScanVersion(long Acknowledgments, DownloadSnapshotVersion? File, bool CanRead = true);
}
