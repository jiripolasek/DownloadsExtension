<div align="center">

<p>
  <img src="art/logo.svg" alt="Downloads logo" width="160" height="160">
</p>

<h1>Downloads<br>for Command Palette</h1>

</div>

Find the file you just downloaded, copy it to the clipboard, or browse your download folders from [PowerToys Command Palette](https://learn.microsoft.com/en-us/windows/powertoys/command-palette/overview).

<div align="center">
<img src="./art/downloads-home-commands.png" alt="All six Downloads commands on Command Palette Home" />
</div>

## Features

- **Recent downloads** shows up to 100 files from your configured folders, most recently modified first by default. New files appear in their own group, and partial downloads are skipped.
- **Dock integration** keeps recent downloads one click away. The Downloads command and the Dock band share a badge for new files.
- **Folder browsing** lets you search by name or extension across subfolders and sort by date modified, name, or size.
- **File actions** let you open, copy, rename, move, or recycle a file from its context menu.
- **Flexible views** offer List, Grid, and Gallery layouts with file details and image previews.

## Installation

Downloads requires [Microsoft PowerToys](https://learn.microsoft.com/en-us/windows/powertoys/install) with Command Palette enabled. Use a Command Palette build with support for extension SDK 0.12 and Dock bands.

To install from source, enable Windows Developer Mode, install the [build prerequisites](docs/dev/readme.md), and run this command from the repository root. It builds and registers the unpacked package and reloads Command Palette.

```powershell
.\eng\Test-Package.ps1 -Configuration Release -Platform x64 -Aot -AfterDeploy Reload
```

## Usage

| To | In Command Palette |
|---|---|
| See your recent files | Open **Downloads**. It lists files directly in your configured folders. |
| Search subfolders | Open **Browse download folders**, or press `Alt+B` from **Recent downloads**. |
| Paste the latest file into another folder | Run **Copy latest download**. Use **Copy path to latest download** to copy its path. |
| Open or locate the latest file | Run **Open latest download** or **Show latest download**. The latter selects the file in File Explorer. |
| Keep downloads on the Dock | Pin **Downloads** from Home or add the **Recent downloads** band from Dock settings. |
| Clear the new status | Use **Mark as seen** (`Alt+S`) on a file or **Mark all as seen** (`Alt+Shift+S`). Opening, revealing, or copying a file also marks it as seen. |
| Change the layout | Use the sort menu, or press `Alt+V` on a result. |

Files already present when Downloads first scans a folder start as seen.

### Dock layouts

<div align="center">
<img src="./art/downloads-dock.png" alt="Recent downloads in List view below the centered Downloads Dock item, with an unread badge of 3" />
</div>

<div align="center">
<img src="./art/downloads-dock-grid.png" alt="Recent downloads in Grid view below the centered Downloads Dock item" />
</div>

<div align="center">
<img src="./art/downloads-dock-gallery.png" alt="Recent downloads in Gallery view below the centered Downloads Dock item" />
</div>

## Settings

Open **Settings > Extensions > Downloads** in Command Palette, or select **Settings** from the Downloads command menu.

- **Download folders** defaults to your Windows Downloads folder. Use **Add folder** on Command Palette 0.13 or later. If you see a text field, enter one full path per line.
- **View options** controls the **New** group, the new, file type, and size tags, and whether Details opens automatically in List view.

## Development

[Development guide](docs/dev/readme.md)

## License

[Apache License 2.0](LICENSE.txt).

## Author

[Jiří Polášek](https://jiripolasek.com)
