// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Runtime.InteropServices;

namespace JPSoftworks.DownloadsExtension;

[Guid("d62b4bbc-25d0-4ea4-b654-86cb130fb3c6")]
public sealed partial class DownloadsExtension : IExtension, IDisposable
{
    private readonly ManualResetEvent _extensionDisposedEvent;
    private readonly Lock _gate = new();
    private DownloadsCommandsProvider? _provider;
    private bool _disposed;

    public DownloadsExtension(ManualResetEvent extensionDisposedEvent)
    {
        this._extensionDisposedEvent = extensionDisposedEvent;
    }

    public object? GetProvider(ProviderType providerType)
    {
        lock (this._gate)
        {
            return !this._disposed && providerType == ProviderType.Commands ? this._provider ??= new DownloadsCommandsProvider() : null;
        }
    }

    public void Dispose()
    {
        lock (this._gate)
        {
            if (this._disposed)
            {
                return;
            }

            this._disposed = true;
            this._provider?.Dispose();
            this._provider = null;
        }

        this._extensionDisposedEvent.Set();
    }
}
