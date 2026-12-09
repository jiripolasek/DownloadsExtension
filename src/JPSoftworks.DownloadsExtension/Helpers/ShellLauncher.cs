// ------------------------------------------------------------
// 
// Copyright (c) Jiří Polášek. All rights reserved.
// 
// ------------------------------------------------------------

using System.ComponentModel;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace JPSoftworks.DownloadsExtension.Helpers;

internal static class ShellLauncher
{
    internal static unsafe bool Recycle(string filename)
    {
        const uint delete = 3;
        const ushort allowUndo = 0x0040;
        const ushort noConnectedElements = 0x2000;
        const ushort warnBeforePermanentDelete = 0x4000;
        var source = filename + '\0';
        fixed (char* sourcePtr = source)
        {
            var operation = new SHFILEOPSTRUCTW
            {
                wFunc = delete, pFrom = new PCZZWSTR(sourcePtr), fFlags = allowUndo | noConnectedElements | warnBeforePermanentDelete,
            };
            var result = PInvoke.SHFileOperation(ref operation);
            if (operation.fAnyOperationsAborted)
            {
                return false;
            }

            if (result != 0)
            {
                throw new IOException("Windows could not move this file to the Recycle Bin.");
            }

            return true;
        }
    }

    internal static unsafe void OpenWith(string filename)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filename);

        fixed (char* filenamePtr = filename)
        fixed (char* verbPtr = "openas")
        {
            var filenamePCWSTR = new PCWSTR((char*)filenamePtr);
            var verbPCWSTR = new PCWSTR((char*)verbPtr);

            var info = new SHELLEXECUTEINFOW
            {
                cbSize = (uint)Marshal.SizeOf<SHELLEXECUTEINFOW>(),
                lpVerb = verbPCWSTR,
                lpFile = filenamePCWSTR,
                nShow = (int)SHOW_WINDOW_CMD.SW_SHOWNORMAL,
                fMask = 12 //SEEMASKINVOKEIDLIST,
            };

            if (!PInvoke.ShellExecuteEx(ref info))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }
        }
    }
}
