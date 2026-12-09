// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

namespace JPSoftworks.DownloadsExtension.Files;

internal sealed record RecentDownloads(DownloadEntry[] Entries, int UnseenCount, string? Error = null);
