// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace JPSoftworks.DownloadsExtension.Files;

internal sealed record DownloadSnapshot(string Root, Dictionary<string, ObservedDownload> Files);
