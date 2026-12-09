// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Globalization;
using JPSoftworks.DownloadsExtension.Files;

namespace JPSoftworks.DownloadsExtension.Helpers;

internal static class DownloadPresentation
{
    private static readonly string[] SizeUnits = ["B", "KB", "MB", "GB", "TB"];

    internal static string FolderTitle(string path, string root, string rootName = "Downloads")
    {
        var folder = FolderSubtitle(path, root);
        return folder.Length == 0 ? rootName : rootName + " / " + folder;
    }

    internal static string FolderSubtitle(string path, string root)
    {
        var relative = Path.GetRelativePath(root, path);
        return relative == "." ? string.Empty : relative.Replace("\\", " / ", StringComparison.Ordinal);
    }

    internal static string RootName(string root, DownloadLibrary library)
    {
        if (string.Equals(root, library.DefaultRoot, StringComparison.OrdinalIgnoreCase))
        {
            return "Downloads";
        }

        var name = Path.GetFileName(root);
        return name.Length == 0 ? root : name;
    }

    internal static string FileType(DownloadEntry file)
    {
        var extension = Path.GetExtension(file.Name);
        return extension.Length is >= 2 and <= 12 && extension[1..].All(char.IsAsciiLetterOrDigit)
            ? extension[1..].ToUpperInvariant()
            : "File";
    }

    internal static string ModifiedDateSection(DateTime modifiedUtc, DateOnly today)
    {
        var localDate = DateOnly.FromDateTime(modifiedUtc.ToLocalTime());
        return (today.DayNumber - localDate.DayNumber) switch
        {
            < 0 => "Future dates",
            0 => "Today",
            1 => "Yesterday",
            <= 7 => "Previous 7 days",
            <= 30 => "Previous 30 days",
            _ => "Older",
        };
    }

    internal static string FormatSize(long size)
    {
        var value = (double)size;
        var unit = 0;
        while (value >= 1024 && unit < SizeUnits.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return string.Create(CultureInfo.CurrentCulture, $"{value:0.#} {SizeUnits[unit]}");
    }
}
