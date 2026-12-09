// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;
using JPSoftworks.DownloadsExtension.Files;
using JPSoftworks.DownloadsExtension.Helpers;

namespace JPSoftworks.DownloadsExtension.Pages;

internal sealed partial class MoveFilePage : ContentPage
{
    private readonly DownloadEntry _file;
    private readonly DownloadLibrary _library;
    private readonly Func<string, CommandResult> _move;

    public override string Name => "Move to folder";

    public override string Title => this.Name;

    public override IconInfo Icon => Icons.Move;

    public MoveFilePage(DownloadEntry file, DownloadLibrary library, Func<string, CommandResult> move)
    {
        this._file = file;
        this._library = library;
        this._move = move;
    }

    public override IContent[] GetContent()
    {
        try
        {
            var root = this._library.GetRootFor(this._file.FullPath);
            var allowRoot = !string.Equals(Path.GetDirectoryName(this._file.FullPath), root, StringComparison.OrdinalIgnoreCase);
            return
            [
                new MoveFileForm(
                    this._file, this._library.ReadSubfolderNames(root), null, this._move, CommandResult.GoBack, allowRoot,
                    DownloadPresentation.RootName(root, this._library))
            ];
        }
        catch (Exception ex) when (DownloadOrganizer.IsFileOperationError(ex))
        {
            return [new MarkdownContent("Downloads is unavailable. Go back and try again.")];
        }
    }
}
