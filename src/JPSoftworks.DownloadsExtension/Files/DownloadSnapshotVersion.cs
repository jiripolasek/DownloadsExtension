// ------------------------------------------------------------
//
// Copyright (c) Jiri Polasek. All rights reserved.
//
// ------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Windows.Win32;
using Windows.Win32.Storage.FileSystem;

namespace JPSoftworks.DownloadsExtension.Files;

internal readonly record struct DownloadSnapshotVersion(ulong Volume, Guid FileId, long LastWrite, long Length)
{
    internal static DownloadSnapshotVersion Read(string path)
    {
        using var stream = Open(path);
        return Read(stream);
    }

    internal static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);

    internal static DownloadSnapshotVersion Read(FileStream stream)
    {
        var handle = stream.SafeFileHandle;
        FILE_ID_INFO information = default;
        var buffer = MemoryMarshal.AsBytes(new Span<FILE_ID_INFO>(ref information));
        if (PInvoke.GetFileInformationByHandleEx(handle, FILE_INFO_BY_HANDLE_CLASS.FileIdInfo, buffer))
        {
            var id = Unsafe.BitCast<FILE_ID_128, Guid>(information.FileId);
            if (id != Guid.Empty)
            {
                return new(information.VolumeSerialNumber, id, File.GetLastWriteTimeUtc(handle).Ticks, stream.Length);
            }
        }

        // Some file systems do not supply a stable file ID.
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(stream, hash);
        stream.Position = 0;
        return new(0, new Guid(hash[..16]), 0, stream.Length);
    }
}
