// ------------------------------------------------------------
//
// Copyright (c) Jiri Polasek. All rights reserved.
//
// ------------------------------------------------------------

using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.FileProperties;
using Windows.Storage.Streams;

namespace JPSoftworks.DownloadsExtension.Helpers;

internal sealed partial class DownloadThumbnail(string path, bool isDirectory, uint size) : IRandomAccessStreamReference
{
    private static readonly SemaphoreSlim LoadSlots = new(4);

    public IAsyncOperation<IRandomAccessStreamWithContentType> OpenReadAsync() =>
        AsyncInfo.Run<IRandomAccessStreamWithContentType>(this.OpenThumbnailAsync);

    private async Task<IRandomAccessStreamWithContentType> OpenThumbnailAsync(CancellationToken cancellationToken)
    {
        await LoadSlots.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            try
            {
                IStorageItemProperties item = isDirectory
                    ? await StorageFolder.GetFolderFromPathAsync(path).AsTask(cancellationToken).ConfigureAwait(false)
                    : await StorageFile.GetFileFromPathAsync(path).AsTask(cancellationToken).ConfigureAwait(false);
                var thumbnail = await item.GetThumbnailAsync(ThumbnailMode.SingleItem, size, ThumbnailOptions.ResizeThumbnail)
                    .AsTask(cancellationToken).ConfigureAwait(false);
                if (thumbnail is not null)
                {
                    return thumbnail.Type == ThumbnailType.Icon
                        ? await PrepareIconAsync(thumbnail, cancellationToken).ConfigureAwait(false)
                        : thumbnail;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException && !cancellationToken.IsCancellationRequested)
            {
                Logger.LogWarning($"Failed to load a download thumbnail {ExceptionDiagnostics.Summarize(ex)}");
            }

            cancellationToken.ThrowIfCancellationRequested();
            using var icon = await ThumbnailHelper.GetThumbnail(path).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (icon is null)
            {
                throw new FileNotFoundException("The download has no thumbnail or icon.");
            }

            return await RandomAccessStreamReference.CreateFromStream(icon).OpenReadAsync()
                .AsTask(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            LoadSlots.Release();
        }
    }

    private static async Task<IRandomAccessStreamWithContentType> PrepareIconAsync(
        StorageItemThumbnail thumbnail, CancellationToken cancellationToken)
    {
        var keepOriginal = false;
        try
        {
            var decoder = await BitmapDecoder.CreateAsync(thumbnail).AsTask(cancellationToken).ConfigureAwait(false);
            var pixelData = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight,
                new BitmapTransform(), ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage)
                .AsTask(cancellationToken).ConfigureAwait(false);
            var pixels = pixelData.DetachPixelData();
            var width = (int)decoder.PixelWidth;
            var height = (int)decoder.PixelHeight;
            var crop = GetArtworkCrop(pixels, width, height);
            if (crop is not { } rectangle)
            {
                thumbnail.Seek(0);
                keepOriginal = true;
                return thumbnail;
            }

            var pixelSize = (uint)rectangle.Size;
            var rowBytes = rectangle.Size * 4;
            var artwork = new byte[rowBytes * rectangle.Size];
            for (var y = 0; y < rectangle.Size; y++)
            {
                var source = (((y + rectangle.Top) * width) + rectangle.Left) * 4;
                pixels.AsSpan(source, rowBytes).CopyTo(artwork.AsSpan(y * rowBytes, rowBytes));
            }

            using var output = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output)
                .AsTask(cancellationToken).ConfigureAwait(false);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight, pixelSize, pixelSize, 96, 96, artwork);
            await encoder.FlushAsync().AsTask(cancellationToken).ConfigureAwait(false);
            output.Seek(0);
            return await RandomAccessStreamReference.CreateFromStream(output).OpenReadAsync()
                .AsTask(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (!keepOriginal)
            {
                thumbnail.Dispose();
            }
        }
    }

    private static (int Left, int Top, int Size)? GetArtworkCrop(byte[] pixels, int width, int height)
    {
        var canvasSize = Math.Min(width, height);
        if (canvasSize < 16)
        {
            return null;
        }

        var bounds = GetVisibleBounds(pixels, width, height, 0);
        if (bounds.Size == 0)
        {
            return null;
        }

        // Shell can surround a small glyph with a detached rim at the edge of the bitmap.
        var inset = Math.Max(2, canvasSize / 32);
        var detachedRim = false;
        if (bounds.Left < inset && bounds.Top < inset && bounds.Right > width - inset && bounds.Bottom > height - inset)
        {
            var inner = GetVisibleBounds(pixels, width, height, inset);
            if (inner.Size > 0 && inner.Size * 4 <= canvasSize * 3 && inner.Left > inset && inner.Top > inset &&
                inner.Right < width - inset && inner.Bottom < height - inset)
            {
                bounds = inner;
                detachedRim = true;
            }
        }

        if (!detachedRim && bounds.Size * 2 >= canvasSize)
        {
            return null;
        }

        var size = Math.Min(canvasSize, (bounds.Size * 8 + 6) / 7);
        var left = Math.Clamp((bounds.Left + bounds.Right - size) / 2, 0, width - size);
        var top = Math.Clamp((bounds.Top + bounds.Bottom - size) / 2, 0, height - size);
        return (left, top, size);
    }

    private static (int Left, int Top, int Right, int Bottom, int Size) GetVisibleBounds(
        byte[] pixels, int width, int height, int inset)
    {
        var left = width;
        var top = height;
        var right = 0;
        var bottom = 0;
        for (var y = inset; y < height - inset; y++)
        {
            for (var x = inset; x < width - inset; x++)
            {
                if (pixels[((y * width) + x) * 4 + 3] < 64)
                {
                    continue;
                }

                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x + 1);
                bottom = Math.Max(bottom, y + 1);
            }
        }

        return (left, top, right, bottom, Math.Max(0, Math.Max(right - left, bottom - top)));
    }
}
