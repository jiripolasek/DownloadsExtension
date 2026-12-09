// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using JPSoftworks.DownloadsExtension.Files;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.System;

namespace JPSoftworks.DownloadsExtension.Helpers;

internal sealed partial class DownloadAction : InvokableCommand
{
    private readonly string _name;
    private readonly IconInfo _icon;
    private readonly Func<CommandResult> _invoke;

    public override string Name => this._name;

    public override IconInfo Icon => this._icon;

    public DownloadAction(string name, IconInfo icon, Func<CommandResult> invoke)
    {
        this._name = name;
        this._icon = icon;
        this._invoke = invoke;
    }

    public override CommandResult Invoke()
    {
        return Run(this._invoke);
    }

    internal static CommandResult Run(Func<CommandResult> action)
    {
        try
        {
            return action();
        }
        catch (Exception ex) when (DownloadOrganizer.IsFileOperationError(ex)
                                   || ex is Win32Exception or OperationCanceledException or System.Runtime.InteropServices.COMException)
        {
            return Toast(ex.Message);
        }
    }

    internal static CommandResult Toast(string message, CommandResult? result = null)
    {
        return CommandResult.ShowToast(new ToastArgs { Message = message, Result = result ?? CommandResult.KeepOpen() });
    }

    internal static CommandContextItem CreateMarkAllSeenShortcut(DownloadsService service)
    {
        return new CommandContextItem(
            new DownloadAction(
                "Mark all as seen", Icons.MarkAllAsSeen, () =>
                {
                    service.MarkAllSeen();
                    return Toast("All downloads marked as seen.");
                })) { RequestedShortcut = KeyChords.MarkAllSeen, };
    }

    internal static CommandResult ConfirmRecycle(string fileName, Func<CommandResult> recycle)
    {
        return CommandResult.Confirm(
            new ConfirmationArgs
            {
                Title = "Move this file to the Recycle Bin?",
                Description = fileName,
                IsPrimaryCommandCritical = true,
                PrimaryCommand = new DownloadAction("Move to Recycle Bin", Icons.Recycle, recycle),
            });
    }

    internal static DownloadAction Open(string name, IconInfo icon, Func<string> getPath)
    {
        return new DownloadAction(name, icon, () => OpenPath(getPath()));
    }

    internal static CommandResult OpenPath(string path)
    {
        using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        return CommandResult.Dismiss();
    }

    internal static CommandResult CopyPath(string path)
    {
        ClipboardHelper.SetText(path);
        if (ClipboardHelper.GetText() != path)
        {
            throw new IOException("The path could not be copied.");
        }

        return Toast("Path copied.");
    }

    internal static CommandResult ShowPath(string path)
    {
        using var process = Process.Start("explorer.exe", $"/select,\"{path}\"");
        return CommandResult.Dismiss();
    }

    internal static CommandResult RunForFile(DownloadsService service, string path, Func<string, CommandResult> action)
    {
        if (service.Library.ReadFile(path) is not { } file)
        {
            return Toast("This download is no longer available.");
        }

        var result = action(file.FullPath);
        service.MarkSeen(file);
        return result;
    }

    internal static CommandResult CopyFile(string path)
    {
        var file = StorageFile.GetFileFromPathAsync(path).AsTask().GetAwaiter().GetResult();
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var data = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
                IStorageItem[] files = [file];
                data.SetStorageItems(files, readOnly: true);
                Clipboard.SetContent(data);
                Clipboard.Flush();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
        return Toast($"Copied {file.Name}. Paste it into a folder.");
    }
}
