// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using JPSoftworks.DownloadsExtension.Files;
using JPSoftworks.DownloadsExtension.Helpers;

namespace JPSoftworks.DownloadsExtension;

internal static class Icons
{
    private static readonly IconInfo[] CountIcons =
    [
        .. Enumerable.Range(1, 10)
            .Select(static count => count == 10 ? "9-plus" : count.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Select(static name => IconHelpers.FromRelativePath($"Assets\\Dock\\{name}.png"))
    ];

    internal static IconInfo Folder { get; } = new(Glyphs.Folder);

    internal static IconInfo File { get; } = new(Glyphs.File);

    internal static IconInfo Image { get; } = new(Glyphs.Image);

    internal static IconInfo Archive { get; } = new(Glyphs.Archive);

    internal static IconInfo Video { get; } = new(Glyphs.Video);

    internal static IconInfo Audio { get; } = new(Glyphs.Audio);

    internal static IconInfo Organize { get; } = new(Glyphs.Organize);

    internal static IconInfo Add { get; } = new(Glyphs.Add);

    internal static IconInfo Rename { get; } = new(Glyphs.Rename);

    internal static IconInfo Move { get; } = new(Glyphs.Move);

    internal static IconInfo Recycle { get; } = new(Glyphs.Recycle);

    internal static IconInfo Copy { get; } = new(Glyphs.Copy);

    internal static IconInfo OpenWith { get; } = new(Glyphs.OpenWith);

    internal static IconInfo Refresh { get; } = new(Glyphs.Refresh);

    internal static IconInfo Preview { get; } = new(Glyphs.Preview);

    internal static IconInfo Walk { get; } = new(Glyphs.Walk);

    internal static IconInfo Automatic { get; } = new(Glyphs.Automatic);

    internal static IconInfo Keep { get; } = new(Glyphs.Keep);

    internal static IconInfo MarkAllAsSeen { get; } = new(Glyphs.CheckList);

    internal static IconInfo Skip { get; } = new(Glyphs.Skip);

    internal static IconInfo Back { get; } = new(Glyphs.Back);

    internal static IconInfo View { get; } = new(Glyphs.View);

    internal static IconInfo Settings { get; } = new(Glyphs.Settings);

    internal static IconInfo Open { get; } = new(Glyphs.Open);

    internal static IconInfo Link { get; } = new(Glyphs.Link);

    internal static IconInfo Explorer { get; } = new(Glyphs.Explorer);

    internal static IconInfo NewestFirst { get; } = IconHelpers.FromRelativePath("Assets\\Sort_Date_Desc.svg");

    internal static IconInfo OldestFirst { get; } = IconHelpers.FromRelativePath("Assets\\Sort_Date_Asc.svg");

    internal static IconInfo SortByName { get; } = IconHelpers.FromRelativePath("Assets\\Sort_Name_Asc.svg");

    internal static IconInfo SortBySize { get; } = IconHelpers.FromRelativePath("Assets\\Sort_Generic_Desc.svg");

    private static IconInfo Pdf { get; } = new(Glyphs.Pdf);

    private static IconInfo Code { get; } = new(Glyphs.Code);

    private static IconInfo Installer { get; } = new(Glyphs.Installer);

    internal static IconInfo LogoArtwork { get; } = IconHelpers.FromRelativePath("Assets\\Extension.png");

    internal static IconInfo DownloadsArtwork { get; } = IconHelpers.FromRelativePath("Assets\\DownloadFolder_Empty.svg");

    internal static IconInfo BrowseArtwork { get; } = IconHelpers.FromRelativePath("Assets\\Browse.svg");

    internal static IconInfo OrganizeArtwork { get; } = IconHelpers.FromRelativePath("Assets\\Organize.svg");

    internal static IconInfo ReviewArtwork { get; } = IconHelpers.FromRelativePath("Assets\\Walk.svg");

    internal static IconInfo CopyArtwork { get; } = IconHelpers.FromRelativePath("Assets\\Copy.svg");

    internal static IconInfo CopyPathArtwork { get; } = IconHelpers.FromRelativePath("Assets\\CopyPath.svg");

    internal static IconInfo OpenFileArtwork { get; } = IconHelpers.FromRelativePath("Assets\\OpenFile.svg");

    internal static IconInfo OpenFolderArtwork { get; } = IconHelpers.FromRelativePath("Assets\\OpenFolder.svg");

    internal static IconInfo List { get; } = new(Glyphs.List);

    internal static IconInfo Grid { get; } = new(Glyphs.Grid);

    internal static IconInfo Gallery { get; } = new(Glyphs.Gallery);

    internal static IconInfo Empty { get; } = new(string.Empty);

    internal static IconInfo UnseenCount(int count)
    {
        return CountIcons[Math.Min(count, CountIcons.Length) - 1];
    }

    internal static IconInfo? PreviewIcon(DownloadEntry file)
    {
        return !file.IsDirectory
               && Path.GetExtension(file.Name).ToLowerInvariant() is ".avif" or ".bmp" or ".gif" or ".heic" or ".jpeg" or ".jpg" or ".png"
                   or ".tif" or ".tiff" or ".webp"
            ? new IconInfo(file.FullPath)
            : null;
    }

    internal static IconInfo? Thumbnail(DownloadEntry entry, uint size)
    {
        var path = entry.FullPath;
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            path = path[4..];
        }

        return Path.IsPathFullyQualified(path) && !path.StartsWith(@"\\", StringComparison.Ordinal)
            ? new IconInfo(new IconData(new DownloadThumbnail(path, entry.IsDirectory, size)))
            : null;
    }

    internal static IconInfo WindowsFileIcon(string path, bool jumbo)
    {
        // The published SDK predates CmdPal's Shell icon protocol helper.
        var prefix = jumbo ? "|JumboShellItemIcon|" : "|ShellItemIcon|";
        return new IconInfo(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{prefix}v1;{path.Length}:{path}"));
    }

    internal static IconInfo FromPath(string path)
    {
        return new IconInfo(path);
    }

    internal static IconInfo ForFile(string name)
    {
        return Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".avif" or ".bmp" or ".gif" or ".heic" or ".jpeg" or ".jpg" or ".png" or ".svg" or ".tif" or ".tiff" or ".webp" => Image,
            ".7z" or ".gz" or ".rar" or ".tar" or ".tgz" or ".xz" or ".zip" => Archive,
            ".avi" or ".mkv" or ".mov" or ".mp4" or ".webm" => Video,
            ".aac" or ".flac" or ".m4a" or ".mp3" or ".ogg" or ".wav" => Audio,
            ".pdf" => Pdf,
            ".bat" or ".cmd" or ".cs" or ".css" or ".html" or ".js" or ".json" or ".ps1" or ".py" or ".xml" => Code,
            ".appx" or ".appxbundle" or ".exe" or ".msi" or ".msix" or ".msixbundle" => Installer,
            _ => File,
        };
    }
}
