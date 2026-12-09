// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace JPSoftworks.DownloadsExtension.Files;

internal sealed record CleanupRule(Guid Id, string[] Extensions, int Days, bool IncludeSubfolders)
{
    internal static CleanupRule Create(Guid id, string extensions, int days, bool includeSubfolders)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(days, 1);
        return new CleanupRule(id, DownloadRule.NormalizeExtensions(extensions), days, includeSubfolders);
    }
}
