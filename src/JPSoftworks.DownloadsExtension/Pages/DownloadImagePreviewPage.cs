// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

namespace JPSoftworks.DownloadsExtension.Pages;

internal sealed partial class DownloadImagePreviewPage : ContentPage
{
    private readonly string _fileName;
    private readonly IconInfo _image;

    public override string Name => "Preview image";

    public override string Title => this._fileName;

    public override IconInfo Icon => Icons.Image;

    public DownloadImagePreviewPage(string fileName, IconInfo image)
    {
        this._fileName = fileName;
        this._image = image;
    }

    public override IContent[] GetContent()
    {
        return [new ImageContent(this._image) { MaxHeight = 620 }];
    }
}
