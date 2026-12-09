// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace JPSoftworks.DownloadsExtension.Files;

internal sealed record DownloadRule(Guid Id, string[] Extensions, string Folder)
{
    internal static DownloadRule Create(Guid id, string extensions, string folder)
    {
        return new DownloadRule(id, NormalizeExtensions(extensions), DownloadLibrary.NormalizeFolder(folder));
    }

    internal static string[] NormalizeExtensions(string extensions)
    {
        var normalized = extensions.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(extension => extension.StartsWith('.') ? extension.ToLowerInvariant() : "." + extension.ToLowerInvariant())
            .Distinct(StringComparer.Ordinal).ToArray();
        if (normalized.Length == 0
            || normalized.Any(static extension =>
                extension.Length == 1
                || extension.Skip(1).Any(static character => !char.IsAsciiLetterOrDigit(character) && character != '-')))
        {
            throw new ArgumentException("Enter comma-separated file extensions, such as pdf, docx.");
        }

        return normalized;
    }
}
