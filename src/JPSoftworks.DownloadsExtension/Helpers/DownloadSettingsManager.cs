// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;
using JPSoftworks.DownloadsExtension.Files;

namespace JPSoftworks.DownloadsExtension.Helpers;

internal sealed partial class DownloadSettingsManager : JsonSettingsManager
{
    private readonly DownloadsService _service;
    private readonly FolderPathsSetting _folders;
    private readonly Lock _gate = new();

    internal DownloadSettingsManager(DownloadsService service, bool supportsFolderList)
    {
        this._service = service;
        this._folders = new FolderPathsSetting(supportsFolderList) { Multiline = true, Placeholder = service.Library.DefaultRoot ?? "", };
        this.Settings.Add(this._folders);
    }

    public override void LoadSettings()
    {
        this._folders.SetPaths(this._service.Rules.Read().DownloadFolders);
    }

    public override void SaveSettings()
    {
        this._service.ChangeLocations(this._folders.GetPaths());
    }

    internal string GetFolderTemplate()
    {
        lock (this._gate)
        {
            this.LoadSettings();
            return ((IFormContent)this.Settings.ToContent().Single()).TemplateJson;
        }
    }

    internal CommandResult SubmitFolders(string inputs, out bool saved)
    {
        var applied = false;
        var result = DownloadAction.Run(() =>
        {
            lock (this._gate)
            {
                this.LoadSettings();
                try
                {
                    this.Settings.Update(inputs);
                    this.SaveSettings();
                }
                catch (JsonException)
                {
                    return DownloadAction.Toast("The folder paths could not be read. Check the selection and try again.");
                }

                applied = true;
                return DownloadAction.Toast("Download folders saved.");
            }
        });
        saved = applied;
        return result;
    }
}
