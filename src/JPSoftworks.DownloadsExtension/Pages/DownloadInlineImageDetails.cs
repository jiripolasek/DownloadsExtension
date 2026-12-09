// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using WinRT;

namespace JPSoftworks.DownloadsExtension.Pages;

[WinRTRuntimeClassName("Microsoft.CommandPalette.Extensions.IDetails2")]
internal sealed partial class DownloadInlineImageDetails : Details, IDetails2
{
    private readonly IContent[] _content;
    internal ImageContent Preview { get; }

    public DownloadInlineImageDetails(IconInfo image)
    {
        this.Preview = new ImageContent(image) { MaxHeight = 250 };
        this._content = [this.Preview];
    }

    public IContent[] GetContent()
    {
        return this._content;
    }
}
