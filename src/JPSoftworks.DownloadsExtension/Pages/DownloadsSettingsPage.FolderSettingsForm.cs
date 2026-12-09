// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using JPSoftworks.DownloadsExtension.Helpers;

namespace JPSoftworks.DownloadsExtension.Pages;

internal sealed partial class DownloadsSettingsPage
{
    private sealed partial class FolderSettingsForm : FormContent
    {
        private readonly DownloadSettingsManager _settings;

        internal FolderSettingsForm(DownloadSettingsManager settings)
        {
            this._settings = settings;
            this.TemplateJson = settings.GetFolderTemplate();
        }

        public override CommandResult SubmitForm(string inputs)
        {
            var result = this._settings.SubmitFolders(inputs, out var saved);
            if (saved)
            {
                this.TemplateJson = this._settings.GetFolderTemplate();
            }

            return result;
        }
    }
}
