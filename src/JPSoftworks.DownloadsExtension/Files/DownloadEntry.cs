// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

namespace JPSoftworks.DownloadsExtension.Files;

internal sealed record DownloadEntry(string FullPath, string Name, bool IsDirectory, DateTime CreatedUtc, DateTime ModifiedUtc, long Size)
{
    internal static DownloadEntry From(FileSystemInfo info)
    {
        return new DownloadEntry(
            info.FullName, info.Name, info is DirectoryInfo, info.CreationTimeUtc, info.LastWriteTimeUtc,
            info is FileInfo file ? file.Length : 0);
    }

    public void Deconstruct(
        out string FullPath,
        out string Name,
        out bool IsDirectory,
        out DateTime CreatedUtc,
        out DateTime ModifiedUtc,
        out long Size)
    {
        FullPath = this.FullPath;
        Name = this.Name;
        IsDirectory = this.IsDirectory;
        CreatedUtc = this.CreatedUtc;
        ModifiedUtc = this.ModifiedUtc;
        Size = this.Size;
    }
}
