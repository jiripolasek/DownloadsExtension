// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using Microsoft.Win32.SafeHandles;

namespace JPSoftworks.DownloadsExtension.Files;

internal sealed record PlannedMove(DownloadEntry Source, string Folder);
