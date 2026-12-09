// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Diagnostics;
using JPSoftworks.DownloadsExtension.Files;
using JPSoftworks.DownloadsExtension.Helpers;
using Windows.System;

namespace JPSoftworks.DownloadsExtension.Pages;

internal sealed record ReviewView(
    DownloadEntry? File,
    int Remaining,
    int Skipped,
    int Kept,
    int Moved,
    int Recycled,
    string? Error,
    string[]? Folders)
{
    internal int Reviewed => this.Kept + this.Moved + this.Recycled;
}
