// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;
using JPSoftworks.DownloadsExtension.Helpers;

namespace JPSoftworks.DownloadsExtension.Pages;

internal sealed partial class DownloadFormPage : ContentPage
{
    private readonly string _title;
    private readonly IconInfo _icon;
    private readonly string _submit;
    private readonly FormField[] _fields;
    private readonly Func<JsonObject, CommandResult> _onSubmit;

    public override string Name => this._title;

    public override string Title => this._title;

    public override IconInfo Icon => this._icon;

    public DownloadFormPage(string title, IconInfo icon, string submit, FormField[] fields, Func<JsonObject, CommandResult> onSubmit)
    {
        this._title = title;
        this._icon = icon;
        this._submit = submit;
        this._fields = fields;
        this._onSubmit = onSubmit;
    }

    public override IContent[] GetContent()
    {
        return [new DownloadForm(this._submit, this._fields, this._onSubmit)];
    }
}
