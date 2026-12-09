// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.IO.Enumeration;

namespace JPSoftworks.DownloadsExtension.Files;

internal sealed class DownloadLibrary
{
    private const FileAttributes SkippedAttributes = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint;

    private static readonly EnumerationOptions FolderOptions = new() { AttributesToSkip = SkippedAttributes, };

    private static readonly EnumerationOptions RecursiveOptions = new()
    {
        AttributesToSkip = SkippedAttributes, RecurseSubdirectories = true, IgnoreInaccessible = true,
    };

    private static readonly HashSet<string> IgnoredExtensions =
    [
        with(StringComparer.OrdinalIgnoreCase),
        ".aria2",
        ".bc!",
        ".crdownload",
        ".dctmp",
        ".download",
        ".fdmdownload",
        ".filepart",
        ".opdownload",
        ".part",
        ".partial",
        ".stdownload",
        ".temp",
        ".tmp",
        ".!ut"
    ];

    private static readonly HashSet<string> IgnoredNames =
    [
        with(StringComparer.OrdinalIgnoreCase),
        ".DS_Store", "desktop.ini", "ehthumbs.db", "Thumbs.db"
    ];

    private string[] _locations;

    internal string? DefaultRoot { get; }

    internal string[] Locations => Volatile.Read(ref this._locations);

    internal string? Root => this.Locations.FirstOrDefault();

    internal DownloadLibrary(string? root)
    {
        this.DefaultRoot = root is null ? null : Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        this._locations = this.DefaultRoot is { } system ? [system] : [];
    }

    internal void SetLocations(string[] locations)
    {
        Volatile.Write(ref this._locations, locations.Length > 0 ? locations : this.DefaultRoot is { } system ? [system] : []);
    }

    internal static string[] NormalizeLocations(IEnumerable<string> paths)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var locations = new List<string>();
        foreach (var path in paths)
        {
            if (path is null || !Path.IsPathFullyQualified(path))
            {
                throw new ArgumentException("Enter a full folder path, such as D:\\Downloads.");
            }

            var location = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            if (seen.Add(location))
            {
                locations.Add(location);
            }
        }

        return [.. locations];
    }

    internal string? FindRoot(string fullPath)
    {
        string? match = null;
        foreach (var location in this.Locations)
        {
            if (location.Length > (match?.Length ?? 0)
                && fullPath.StartsWith(location, StringComparison.OrdinalIgnoreCase)
                && (fullPath.Length == location.Length
                    || Path.EndsInDirectorySeparator(location)
                    || fullPath[location.Length] is '\\' or '/'))
            {
                match = location;
            }
        }

        return match;
    }

    internal string GetRootFor(string path)
    {
        return this.FindRoot(Path.GetFullPath(path)) ?? throw new ArgumentException("Choose a path inside a configured downloads folder.");
    }

    internal DownloadEntry[] ReadFolder(string folder)
    {
        this.EnsureInside(folder);
        return [.. EnumerateEntries(folder, FolderOptions, filesOnly: false)];
    }

    internal DownloadEntry[] SearchTree(string folder, string[] terms, CancellationToken cancellationToken)
    {
        this.EnsureInside(folder);
        var entries = EnumerateEntries(folder, RecursiveOptions, filesOnly: false);
        entries.ShouldIncludePredicate = (ref FileSystemEntry entry) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return IncludeEntry(ref entry) && MatchesName(entry.FileName, terms);
        };
        return [.. entries];
    }

    internal static bool MatchesName(ReadOnlySpan<char> name, string[] terms)
    {
        foreach (var term in terms)
        {
            if (!name.Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    internal DownloadEntry[] ReadRecent(int limit)
    {
        return Newest(this.ReadRecentFolders(this.Locations).SelectMany(folder => folder.Files), limit);
    }

    internal IEnumerable<(string Root, DownloadEntry[] Files)> ReadRecentFolders(string[] locations)
    {
        foreach (var location in locations)
        {
            DownloadEntry[] files;
            try
            {
                this.EnsureInside(location);
                files = [.. EnumerateEntries(location, FolderOptions, filesOnly: true)];
            }
            catch (Exception ex) when (DownloadOrganizer.IsFileOperationError(ex))
            {
                continue;
            }

            yield return (location, files);
        }
    }

    internal static DownloadEntry[] Newest(IEnumerable<DownloadEntry> files, int limit)
    {
        return [.. OrderByModifiedTime(files).ThenBy(entry => entry.FullPath, StringComparer.OrdinalIgnoreCase).Take(limit)];
    }

    internal static IOrderedEnumerable<DownloadEntry> OrderByModifiedTime(IEnumerable<DownloadEntry> files, bool oldestFirst = false)
    {
        var tomorrowUtc = DateTime.Today.AddDays(1).ToUniversalTime();
        var ordered = files.OrderBy(entry => entry.ModifiedUtc >= tomorrowUtc);
        return oldestFirst ? ordered.ThenBy(entry => entry.ModifiedUtc) : ordered.ThenByDescending(entry => entry.ModifiedUtc);
    }

    internal IEnumerable<DownloadEntry> ReadFiles(bool includeSubfolders)
    {
        return EnumerateEntries(this.GetRoot(), includeSubfolders ? RecursiveOptions : FolderOptions, filesOnly: true);
    }

    internal string[] ReadSubfolderNames(string? location = null)
    {
        return
        [
            .. new DirectoryInfo(location ?? this.GetRoot()).EnumerateDirectories("*", FolderOptions).Select(folder => folder.Name)
                .Order(StringComparer.CurrentCultureIgnoreCase)
        ];
    }

    internal DownloadEntry? ReadFile(string path)
    {
        this.EnsureInside(path);
        var file = new FileInfo(path);
        return file.Exists && IsDownload(file.Name, file.Attributes) ? TryReadEntry(file) : null;
    }

    private static FileSystemEnumerable<DownloadEntry> EnumerateEntries(string folder, EnumerationOptions options, bool filesOnly)
    {
        return new FileSystemEnumerable<DownloadEntry>(
            folder,
            static (ref FileSystemEntry entry) => new DownloadEntry(
                entry.ToFullPath(), entry.FileName.ToString(), entry.IsDirectory, entry.CreationTimeUtc.UtcDateTime,
                entry.LastWriteTimeUtc.UtcDateTime, entry.IsDirectory ? 0 : entry.Length), options)
        {
            ShouldIncludePredicate = filesOnly ? IncludeFile : IncludeEntry,
        };
    }

    private static bool IncludeFile(ref FileSystemEntry entry)
    {
        return !entry.IsDirectory && IsDownload(entry.FileName, entry.Attributes);
    }

    private static bool IncludeEntry(ref FileSystemEntry entry)
    {
        return entry.IsDirectory || IncludeFile(ref entry);
    }

    private static bool IsDownload(ReadOnlySpan<char> name, FileAttributes attributes)
    {
        return (attributes & (SkippedAttributes | FileAttributes.Temporary)) == 0 && !IsIgnoredFileName(name);
    }

    internal static bool IsIgnoredFileName(ReadOnlySpan<char> name)
    {
        return name.StartsWith("~$", StringComparison.Ordinal)
               || name.StartsWith("._", StringComparison.Ordinal)
               || IgnoredExtensions.GetAlternateLookup<ReadOnlySpan<char>>().Contains(Path.GetExtension(name))
               || IgnoredNames.GetAlternateLookup<ReadOnlySpan<char>>().Contains(name);
    }

    private static DownloadEntry? TryReadEntry(FileSystemInfo info)
    {
        try
        {
            return DownloadEntry.From(info);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    internal void EnsureInside(string path, bool allowMissing = false)
    {
        var rootFolder = this.GetRootFor(path);
        if (!string.Equals(rootFolder, this.DefaultRoot, StringComparison.OrdinalIgnoreCase)
            && (File.GetAttributes(rootFolder) & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidOperationException("Linked folders and files are excluded from Downloads.");
        }

        var relative = Path.GetRelativePath(rootFolder, path);
        if (relative == ".")
        {
            return;
        }

        var current = rootFolder;
        foreach (var segment in GetSegments(relative))
        {
            current = Path.Combine(current, segment);
            try
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                {
                    throw new InvalidOperationException("Linked folders and files are excluded from Downloads.");
                }
            }
            catch (Exception ex) when (allowMissing && ex is FileNotFoundException or DirectoryNotFoundException)
            {
            }
        }
    }

    internal string ResolveDestination(string relativeFolder, bool allowRoot = false, string? location = null)
    {
        var destinationRoot = location ?? this.GetRoot();
        if (allowRoot && string.IsNullOrWhiteSpace(relativeFolder))
        {
            return destinationRoot;
        }

        var folder = Path.Combine(destinationRoot, NormalizeFolder(relativeFolder));
        this.EnsureInside(folder, allowMissing: true);
        return folder;
    }

    internal string GetRoot()
    {
        return this.Root ?? throw new InvalidOperationException("Windows could not locate your Downloads folder.");
    }

    internal static string NormalizeFolder(string relativeFolder)
    {
        return Path.Combine(GetSegments(relativeFolder.Trim()));
    }

    internal static string ValidateFileName(string name)
    {
        var deviceName = name.Split('.', 2)[0].TrimEnd().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(name)
            || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || name.EndsWith('.')
            || name.EndsWith(' ')
            || deviceName is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"
            || deviceName.Length == 4
            && (deviceName.StartsWith("COM", StringComparison.Ordinal) || deviceName.StartsWith("LPT", StringComparison.Ordinal))
            && "123456789\u00b9\u00b2\u00b3".Contains(deviceName[3]))
        {
            throw new ArgumentException("Enter a valid Windows file or folder name.");
        }

        return name;
    }

    private static string[] GetSegments(string relative)
    {
        if (Path.IsPathRooted(relative))
        {
            throw new ArgumentException("Choose a folder inside Downloads.");
        }

        var segments = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        foreach (var segment in segments)
        {
            ValidateFileName(segment);
        }

        return segments;
    }
}
