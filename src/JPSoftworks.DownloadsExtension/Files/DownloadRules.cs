// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace JPSoftworks.DownloadsExtension.Files;

internal sealed record DownloadRules(bool Automatic, DownloadRule[] Rules)
{
    internal static readonly DownloadRules Empty = new(false, []);

    public CleanupRule[] CleanupRules { get; init; } = [];

    public DownloadViewPreferences View { get; init; } = DownloadViewPreferences.Default;

    public bool GroupNewDownloads { get; init; } = true;

    public string[] DownloadFolders { get; init; } = [];
}
