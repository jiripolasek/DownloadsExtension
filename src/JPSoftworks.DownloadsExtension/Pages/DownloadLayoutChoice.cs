// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using JPSoftworks.DownloadsExtension.Files;
using JPSoftworks.DownloadsExtension.Helpers;
using Windows.System;

namespace JPSoftworks.DownloadsExtension.Pages;

internal sealed record DownloadLayoutChoice(DownloadViewMode Mode, string Id, IconInfo Icon);
