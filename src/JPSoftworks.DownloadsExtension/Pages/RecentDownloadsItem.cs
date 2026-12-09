// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Globalization;
using JPSoftworks.DownloadsExtension.Files;

namespace JPSoftworks.DownloadsExtension.Pages;

internal sealed partial class RecentDownloadsItem : ListItem
{
    private readonly Lock _gate = new();
    private readonly DownloadsService _service;
    private int _count;

    internal RecentDownloadsItem(DownloadsPage page, DownloadsService service)
        : base(page)
    {
        this._service = service;
        this.Title = "Downloads";
        this.Icon = Icons.DownloadsArtwork;
        this.Subtitle = string.Empty;
    }

    internal void UpdateBadge()
    {
        lock (this._gate)
        {
            var count = this._service.Recent?.UnseenCount ?? 0;
            if (count == this._count)
            {
                return;
            }

            this.Icon = count == 0 ? Icons.DownloadsArtwork : Icons.UnseenCount(count);
            this.Subtitle = count switch
            {
                0 => string.Empty,
                1 => "1 new download",
                _ => $"{count:N0} new downloads",
            };
            this._count = count;
        }
    }
}
