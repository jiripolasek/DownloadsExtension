// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;

namespace JPSoftworks.DownloadsExtension.Helpers;

internal static class DownloadsKnownFolder
{
    private static readonly Guid DownloadsId = new("374de290-123f-4565-9164-39c4925e467b");

    internal static unsafe string? Resolve()
    {
        PWSTR path = default;
        try
        {
            var result = PInvoke.SHGetKnownFolderPath(DownloadsId, KNOWN_FOLDER_FLAG.KF_FLAG_DONT_VERIFY, null, out path);
            return result.Succeeded && path != null ? path.ToString() : null;
        }
        finally
        {
            if (path != null)
            {
                Marshal.FreeCoTaskMem((IntPtr)path.Value);
            }
        }
    }
}
