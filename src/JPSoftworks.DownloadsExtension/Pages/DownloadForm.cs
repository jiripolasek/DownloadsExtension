// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;
using JPSoftworks.DownloadsExtension.Helpers;

namespace JPSoftworks.DownloadsExtension.Pages;

internal sealed partial class DownloadForm : FormContent
{
    private readonly Func<JsonObject, CommandResult> _onSubmit;

    internal DownloadForm(string submit, FormField[] fields, Func<JsonObject, CommandResult> onSubmit)
    {
        this._onSubmit = onSubmit;
        var body = new JsonArray();
        foreach (var field in fields)
        {
            JsonNode input = field.Choices is { } choices
                ?
                new JsonObject
                {
                    ["type"] = "Input.ChoiceSet",
                    ["id"] = field.Id,
                    ["label"] = field.Label,
                    ["value"] = field.Value,
                    ["choices"]
                        = new JsonArray(
                            choices.Select(choice => (JsonNode)new JsonObject { ["title"] = choice, ["value"] = choice }).ToArray()),
                }
                : field.IsToggle
                    ? new JsonObject
                    {
                        ["type"] = "Input.Toggle", ["id"] = field.Id, ["title"] = field.Label, ["value"] = field.Value,
                    }
                    : new JsonObject
                    {
                        ["type"] = "Input.Text",
                        ["id"] = field.Id,
                        ["label"] = field.Label,
                        ["value"] = field.Value,
                        ["placeholder"] = field.Placeholder,
                        ["isRequired"] = field.Required,
                        ["errorMessage"] = "Enter a value.",
                    };
            body.Add(input);
        }

        this.TemplateJson = new JsonObject
        {
            ["type"] = "AdaptiveCard",
            ["version"] = "1.5",
            ["body"] = body,
            ["actions"] = new JsonArray(new JsonObject { ["type"] = "Action.Submit", ["title"] = submit }),
        }.ToJsonString();
    }

    public override CommandResult SubmitForm(string payload)
    {
        return DownloadAction.Run(() =>
        {
            try
            {
                return JsonNode.Parse(payload) is JsonObject form
                    ? this._onSubmit(form)
                    : DownloadAction.Toast("Enter the requested values.");
            }
            catch (JsonException)
            {
                return DownloadAction.Toast("Enter the requested values.");
            }
        });
    }
}
