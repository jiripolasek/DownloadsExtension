// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Rpc;
using Windows.Win32.System.Threading;

namespace JPSoftworks.DownloadsExtension.Helpers;

internal readonly record struct CmdPalHost(Version? Version, bool DevelopmentInlineDetails = false)
{
    private static readonly Version DevVersion = new(0, 0, 1, 0);
    private static readonly Version MinimumShellIconVersion = new(0, 13);
    private static readonly Version MinimumFolderListVersion = new(0, 13);
    private static readonly Version MinimumInlineImagePreviewVersion = new(0, 14);

    internal bool SupportsShellIcons => this.Version >= MinimumShellIconVersion || this.Version == DevVersion;

    internal bool SupportsFolderList => this.Version >= MinimumFolderListVersion || this.Version == DevVersion;

    internal bool SupportsInlineImagePreviews =>
        this.Version >= MinimumInlineImagePreviewVersion || (this.Version == DevVersion && this.DevelopmentInlineDetails);

    // This must run inside the incoming GetProvider call.
    internal static unsafe CmdPalHost Detect()
    {
        var call = new RPC_CALL_ATTRIBUTES_V2_W { Version = 2, Flags = PInvoke.RPC_QUERY_CLIENT_PID };
        if (PInvoke.RpcServerInqCallAttributes(null, &call) != RPC_STATUS.RPC_S_OK || call.ClientPID.IsNull)
        {
            return default;
        }

        using var process = PInvoke.OpenProcess_SafeHandle(
            PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)(nuint)call.ClientPID.Value);
        Span<char> name = stackalloc char[(int)PInvoke.PACKAGE_FULL_NAME_MAX_LENGTH + 1];
        var length = (uint)name.Length;
        if (process.IsInvalid || PInvoke.GetPackageFullName(process, ref length, name) != 0)
        {
            return default;
        }

        var parts = name[..((int)length - 1)].Split('_');
        if (!parts.MoveNext() || !parts.MoveNext() || !Version.TryParse(name[parts.Current], out var version))
        {
            return default;
        }

        return new(version, version == DevVersion && HasDevelopmentInlineDetails(name[..((int)length - 1)].ToString()));
    }

    private static bool HasDevelopmentInlineDetails(string packageName)
    {
        uint length = 0;
        if (PInvoke.GetPackagePathByFullName(packageName, ref length, Span<char>.Empty) != WIN32_ERROR.ERROR_INSUFFICIENT_BUFFER)
        {
            return false;
        }

        var path = new char[length];
        return PInvoke.GetPackagePathByFullName(packageName, ref length, path) == 0
               && HasInlineDetailsContract(Path.Join(path.AsSpan(0, (int)length - 1), "Microsoft.CommandPalette.Extensions.winmd"));
    }

    internal static bool HasInlineDetailsContract(string path)
    {
        try
        {
            using var image = new PEReader(File.OpenRead(path));
            if (image.HasMetadata)
            {
                var reader = image.GetMetadataReader(MetadataReaderOptions.None);
                foreach (var handle in reader.TypeDefinitions)
                {
                    var type = reader.GetTypeDefinition(handle);
                    if (reader.StringComparer.Equals(type.Name, nameof(IDetails2))
                        && reader.StringComparer.Equals(type.Namespace, "Microsoft.CommandPalette.Extensions"))
                    {
                        return true;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            // Use the fallback for unreadable development packages.
        }

        return false;
    }
}
