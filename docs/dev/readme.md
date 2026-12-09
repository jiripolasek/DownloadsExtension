# Development

Builds require the .NET 11 SDK, PowerShell 7, and Visual Studio with Desktop Bridge packaging support.

Run these commands from the repository root.

```powershell
.\Build.ps1 -Configuration Release -Platform x64 -Aot
.\Test.ps1 -Configuration Release -Platform x64
```

Inline image previews use the shared viewer on Command Palette 0.14 or later. For development builds reporting 0.0.1.0, Downloads checks the host package for the `IDetails2` interface. Older hosts use a hero image and a **Preview image** action. The build includes generated WinRT metadata for `IDetails2` until the published SDK includes it. [PowerToys v0.102.3290 IDL](https://github.com/microsoft/PowerToys/blob/v0.102.3290/src/modules/cmdpal/extensionsdk/Microsoft.CommandPalette.Extensions/Microsoft.CommandPalette.Extensions.idl)

Automatic organization, cleanup rules, and **Review downloads** are disabled by default in [FeatureFlags.cs](../../src/JPSoftworks.DownloadsExtension/Helpers/FeatureFlags.cs).

Use the extension's separate package identity for local development. Set the manifest identity and publisher to the assigned values before signing or publishing a distribution package.
