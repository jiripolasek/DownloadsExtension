// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace JPSoftworks.DownloadsExtension.Files;

[JsonSerializable(typeof(DownloadRules))]
[JsonSourceGenerationOptions(WriteIndented = true)]
internal sealed partial class RuleJsonContext : JsonSerializerContext;
