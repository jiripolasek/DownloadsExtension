// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace JPSoftworks.DownloadsExtension.Files;

[JsonSerializable(typeof(DownloadSnapshot))]
internal sealed partial class DownloadSnapshotJsonContext : JsonSerializerContext;
