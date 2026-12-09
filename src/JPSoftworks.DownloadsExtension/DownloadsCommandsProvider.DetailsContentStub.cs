// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

namespace JPSoftworks.DownloadsExtension;

public sealed partial class DownloadsCommandsProvider
{
    private sealed partial class DetailsContentStub : IDetails2
    {
        public IIconInfo HeroImage { get; } = Icons.Empty;

        public string Title => string.Empty;

        public string Body => string.Empty;

        public IDetailsElement[] Metadata => [];

        public IContent[] GetContent() => [];
    }
}
