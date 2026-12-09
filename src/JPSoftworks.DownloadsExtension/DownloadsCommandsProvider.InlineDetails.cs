// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

namespace JPSoftworks.DownloadsExtension;

public sealed partial class DownloadsCommandsProvider : ICommandProvider2
{
    object[] ICommandProvider2.GetApiExtensionStubs()
    {
        var stubs = base.GetApiExtensionStubs();
        return this._service.SupportsInlineImagePreviews ? [.. stubs, new DetailsContentStub()] : stubs;
    }
}
