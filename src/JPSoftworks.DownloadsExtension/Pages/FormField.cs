// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;
using JPSoftworks.DownloadsExtension.Helpers;

namespace JPSoftworks.DownloadsExtension.Pages;

internal sealed record FormField(
    string Id,
    string Label,
    string Value = "",
    string Placeholder = "",
    bool Required = true,
    bool IsToggle = false,
    string[]? Choices = null);
