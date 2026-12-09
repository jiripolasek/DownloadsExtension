// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace JPSoftworks.DownloadsExtension.Files;

internal readonly record struct ObservedDownload(DateTime CreatedUtc, bool Unseen)
{
    public void Deconstruct(out DateTime CreatedUtc, out bool Unseen)
    {
        CreatedUtc = this.CreatedUtc;
        Unseen = this.Unseen;
    }
}
