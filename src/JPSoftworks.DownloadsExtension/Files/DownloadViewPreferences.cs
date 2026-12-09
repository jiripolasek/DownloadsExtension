// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace JPSoftworks.DownloadsExtension.Files;

internal readonly record struct DownloadViewPreferences(DownloadViewMode Mode, bool ShowDetails, bool UseSystemIcons = false)
{
    internal static readonly DownloadViewPreferences Default = new(DownloadViewMode.List, true);

    public DownloadTagVisibility Tags { get; init; } = new(HideNew: false, HideFileType: true, HideFileSize: true);

    public DownloadViewPreferences()
        : this(DownloadViewMode.List, false)
    {
    }
}
