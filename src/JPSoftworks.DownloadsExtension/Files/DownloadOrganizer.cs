// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using Microsoft.Win32.SafeHandles;

namespace JPSoftworks.DownloadsExtension.Files;

internal sealed class DownloadOrganizer
{
    internal static readonly TimeSpan MinimumAge = TimeSpan.FromMinutes(1);
    private readonly Lock _gate = new();
    private readonly DownloadLibrary _library;

    public DownloadOrganizer(DownloadLibrary library)
    {
        this._library = library;
    }

    internal PlannedMove[] Plan(DownloadRule[] rules, DateTime utcNow)
    {
        if (rules.Length == 0)
        {
            return [];
        }

        var cutoff = utcNow - MinimumAge;
        var result = new List<PlannedMove>();
        foreach (var entry in this._library.ReadFolder(this._library.GetRoot()))
        {
            if (entry.IsDirectory || entry.CreatedUtc > cutoff || entry.ModifiedUtc > cutoff)
            {
                continue;
            }

            var extension = Path.GetExtension(entry.Name);
            var rule = Array.Find(rules, candidate => candidate.Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase));
            if (rule is not null)
            {
                result.Add(new PlannedMove(entry, rule.Folder));
            }
        }

        return
        [
            .. result.OrderByDescending(move => move.Source.CreatedUtc).ThenBy(move => move.Source.Name, StringComparer.OrdinalIgnoreCase)
        ];
    }

    internal int Apply(IEnumerable<PlannedMove> plan, Func<bool>? shouldContinue = null)
    {
        var moved = 0;
        foreach (var move in plan)
        {
            if (shouldContinue is not null && !shouldContinue())
            {
                break;
            }

            try
            {
                if (this.Move(move.Source, move.Folder))
                {
                    moved++;
                }
            }
            catch (Exception ex) when (IsFileOperationError(ex))
            {
                // Leave locked or conflicting files in place.
            }
        }

        return moved;
    }

    internal DownloadEntry[] PlanCleanup(CleanupRule[] rules, DateTime utcNow)
    {
        if (rules.Length == 0)
        {
            return [];
        }

        var root = this._library.GetRoot();
        var includeSubfolders = rules.Any(rule => rule.IncludeSubfolders);
        return
        [
            .. this._library.ReadFiles(includeSubfolders).Where(file => rules.Any(rule => Matches(file, rule, root, utcNow)))
                .OrderBy(file => file.ModifiedUtc).ThenBy(file => file.FullPath, StringComparer.OrdinalIgnoreCase)
        ];
    }

    private static bool Matches(DownloadEntry file, CleanupRule rule, string root, DateTime utcNow)
    {
        var lastActivity = file.CreatedUtc > file.ModifiedUtc ? file.CreatedUtc : file.ModifiedUtc;
        return (utcNow - lastActivity).TotalDays >= rule.Days
               && (rule.IncludeSubfolders || string.Equals(Path.GetDirectoryName(file.FullPath), root, StringComparison.OrdinalIgnoreCase))
               && rule.Extensions.Contains(Path.GetExtension(file.Name), StringComparer.OrdinalIgnoreCase);
    }

    internal int ApplyCleanup(IEnumerable<DownloadEntry> files, Func<string, bool> recycleFile, Func<bool> shouldContinue)
    {
        var recycled = 0;
        foreach (var file in files)
        {
            if (!shouldContinue())
            {
                break;
            }

            try
            {
                if (!this.Recycle(file, recycleFile))
                {
                    break;
                }

                recycled++;
            }
            catch (Exception ex) when (IsFileOperationError(ex))
            {
                // Continue past files that changed or could not be recycled.
            }
        }

        return recycled;
    }

    internal bool Recycle(DownloadEntry source, Func<string, bool> recycleFile)
    {
        lock (this._gate)
        {
            using var handle = this.OpenUnchangedFile(source);
            return recycleFile(source.FullPath);
        }
    }

    internal bool Move(DownloadEntry source, string folder)
    {
        return this.MoveFile(
            source, this._library.ResolveDestination(folder, allowRoot: true, location: this._library.GetRootFor(source.FullPath)),
            source.Name);
    }

    internal bool Rename(DownloadEntry source, string name)
    {
        return this.MoveFile(source, Path.GetDirectoryName(source.FullPath)!, DownloadLibrary.ValidateFileName(name));
    }

    private bool MoveFile(DownloadEntry source, string folder, string name)
    {
        lock (this._gate)
        {
            this._library.EnsureInside(folder, allowMissing: true);
            var destination = Path.Combine(folder, name);
            if (string.Equals(destination, source.FullPath, StringComparison.Ordinal))
            {
                return false;
            }

            using var handle = this.OpenUnchangedFile(source);

            var caseOnly = string.Equals(source.FullPath, destination, StringComparison.OrdinalIgnoreCase);
            if (!caseOnly && Path.Exists(destination))
            {
                throw new IOException("An item with that name already exists in the destination.");
            }

            Directory.CreateDirectory(folder);
            this._library.EnsureInside(folder);
            File.Move(source.FullPath, destination, overwrite: false);
            return true;
        }
    }

    private SafeFileHandle OpenUnchangedFile(DownloadEntry source)
    {
        this._library.EnsureInside(source.FullPath);
        var handle = File.OpenHandle(source.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        try
        {
            if (DownloadEntry.From(new FileInfo(source.FullPath)) != source)
            {
                throw new IOException("The file has changed. Refresh Downloads and try again.");
            }

            return handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    internal static bool IsFileOperationError(Exception ex)
    {
        return ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException;
    }
}
