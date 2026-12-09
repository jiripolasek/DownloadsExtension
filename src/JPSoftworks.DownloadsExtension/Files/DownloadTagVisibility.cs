// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace JPSoftworks.DownloadsExtension.Files;

internal readonly record struct DownloadTagVisibility(bool HideNew, bool HideFileType, bool HideFileSize);
