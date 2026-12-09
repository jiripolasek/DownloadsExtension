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

internal sealed partial class MoveFileForm : FormContent
{
    private readonly Func<string, CommandResult> _move;
    private readonly Func<CommandResult> _cancel;
    private readonly bool _allowDownloadsRoot;

    internal MoveFileForm(
        DownloadEntry file,
        string[] folders,
        string? lastDestination,
        Func<string, CommandResult> move,
        Func<CommandResult> cancel,
        bool allowDownloadsRoot = false,
        string rootName = "Downloads")
    {
        this._move = move;
        this._cancel = cancel;
        this._allowDownloadsRoot = allowDownloadsRoot;
        var body = new JsonArray(
            new JsonObject
            {
                ["type"] = "TextBlock",
                ["text"] = "Move to folder",
                ["style"] = "heading",
                ["weight"] = "Bolder",
                ["size"] = "Large"
            },
            new JsonObject
            {
                ["type"] = "RichTextBlock",
                ["spacing"] = "Small",
                ["inlines"] = new JsonArray(new JsonObject { ["type"] = "TextRun", ["text"] = "${fileName}" }),
            });
        var choices = new JsonArray();
        var selected = folders.FirstOrDefault(folder => string.Equals(folder, lastDestination, StringComparison.OrdinalIgnoreCase));
        if (allowDownloadsRoot)
        {
            JsonNode rootChoice = new JsonObject { ["folderName"] = rootName + " (top level)", ["folderValue"] = "." };
            choices.Add(rootChoice);
        }

        foreach (var folder in folders)
        {
            JsonNode choice = new JsonObject { ["folderName"] = folder, ["folderValue"] = folder };
            choices.Add(choice);
        }

        if (choices.Count > 0)
        {
            JsonNode picker = new JsonObject
            {
                ["type"] = "Input.ChoiceSet",
                ["id"] = "destination",
                ["label"] = "Existing folder",
                ["placeholder"] = "Choose a folder",
                ["value"] = "${selectedFolder}",
                ["choices"] = new JsonArray(
                    new JsonObject { ["$data"] = "${folders}", ["title"] = "${folderName}", ["value"] = "${folderValue}", }),
            };
            body.Add(picker);
        }

        JsonNode newFolder = new JsonObject
        {
            ["type"] = "Input.Text",
            ["id"] = "newFolder",
            ["label"] = choices.Count > 0 ? "Or enter a new subfolder" : "New subfolder",
            ["placeholder"] = "Documents/Receipts",
        };
        body.Add(newFolder);
        this.TemplateJson = new JsonObject
        {
            ["type"] = "AdaptiveCard",
            ["version"] = "1.5",
            ["body"] = body,
            ["actions"] = new JsonArray(
                new JsonObject { ["type"] = "Action.Submit", ["title"] = "Move file", ["style"] = "positive" },
                new JsonObject
                {
                    ["type"] = "Action.Submit",
                    ["title"] = "Cancel",
                    ["associatedInputs"] = "none",
                    ["data"] = new JsonObject { ["action"] = "cancel" },
                }),
        }.ToJsonString();
        this.DataJson = new JsonObject { ["fileName"] = file.Name, ["folders"] = choices, ["selectedFolder"] = selected ?? "", }
            .ToJsonString();
    }

    public override ICommandResult SubmitForm(string inputs, string data)
    {
        return DownloadAction.Run(() =>
        {
            try
            {
                if (!string.IsNullOrEmpty(data) && (JsonNode.Parse(data) as JsonObject)?["action"]?.ToString() == "cancel")
                {
                    return this._cancel();
                }

                var form = JsonNode.Parse(inputs) as JsonObject;
                var folder = form?["newFolder"]?.ToString();
                if (string.IsNullOrWhiteSpace(folder))
                {
                    folder = form?["destination"]?.ToString();
                    if (folder == "." && this._allowDownloadsRoot)
                    {
                        return this._move("");
                    }
                }

                return string.IsNullOrWhiteSpace(folder)
                    ? DownloadAction.Toast("Choose a folder or enter a new subfolder.")
                    : this._move(folder);
            }
            catch (JsonException)
            {
                return DownloadAction.Toast("Choose a folder or enter a new subfolder.");
            }
        });
    }
}
