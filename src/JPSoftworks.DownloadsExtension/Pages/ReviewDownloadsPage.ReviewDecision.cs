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

internal sealed partial class ReviewDownloadsPage
{
    private enum ReviewDecision
    {
        Keep,
        Skip,
        Move,
        Recycle,
    }
}
