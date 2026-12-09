// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Text.Json.Nodes;
using JPSoftworks.DownloadsExtension.Helpers;

namespace JPSoftworks.DownloadsExtension.Pages;

internal sealed partial class DownloadReviewCard : FormContent
{
    private const string FileTemplate = """
                                        {
                                          "type": "AdaptiveCard",
                                          "version": "1.5",
                                          "body": [
                                            {
                                              "type": "RichTextBlock",
                                              "inlines": [{ "type": "TextRun", "text": "${title}", "size": "ExtraLarge", "weight": "Bolder" }]
                                            },
                                            { "type": "TextBlock", "text": "${progress}", "spacing": "Small", "isSubtle": true, "wrap": true },
                                            {
                                              "type": "ColumnSet", "separator": true, "spacing": "Medium",
                                              "columns": [
                                                {
                                                  "type": "Column", "width": 1,
                                                  "items": [
                                                    { "type": "TextBlock", "text": "Type", "size": "Small", "isSubtle": true },
                                                    { "type": "TextBlock", "text": "${fileType}", "spacing": "Small", "weight": "Bolder", "wrap": true }
                                                  ]
                                                },
                                                {
                                                  "type": "Column", "width": 1, "spacing": "Medium",
                                                  "items": [
                                                    { "type": "TextBlock", "text": "Size", "size": "Small", "isSubtle": true },
                                                    { "type": "TextBlock", "text": "${fileSize}", "spacing": "Small", "weight": "Bolder", "wrap": true }
                                                  ]
                                                },
                                                {
                                                  "type": "Column", "width": 2, "spacing": "Medium",
                                                  "items": [
                                                    { "type": "TextBlock", "text": "Modified", "size": "Small", "isSubtle": true },
                                                    { "type": "TextBlock", "text": "${fileDate}", "spacing": "Small", "weight": "Bolder", "wrap": true }
                                                  ]
                                                }
                                              ]
                                            }
                                          ]
                                        }
                                        """;

    private const string SummaryTemplate = """
                                           {
                                             "type": "AdaptiveCard",
                                             "version": "1.5",
                                             "body": [
                                               { "type": "TextBlock", "text": "${title}", "size": "ExtraLarge", "weight": "Bolder", "style": "heading", "wrap": true },
                                               { "type": "TextBlock", "text": "${description}", "spacing": "Small", "wrap": true }
                                             ]
                                           }
                                           """;

    internal DownloadReviewCard(ReviewView view)
    {
        if (view.File is { } file)
        {
            var skipped = view.Skipped > 0 ? $"  |  {view.Skipped} set aside" : "";
            this.TemplateJson = FileTemplate;
            this.DataJson = new JsonObject
            {
                ["title"] = file.Name,
                ["progress"] = $"{view.Remaining} {(view.Remaining == 1 ? "file" : "files")} left{skipped}",
                ["fileType"] = DownloadPresentation.FileType(file),
                ["fileSize"] = DownloadPresentation.FormatSize(file.Size),
                ["fileDate"] = $"{file.ModifiedUtc.ToLocalTime():d}",
            }.ToJsonString();
            return;
        }

        var title = view.Error;
        string description;
        if (title is not null)
        {
            description = "Check that your Downloads folder is accessible, then try again.";
        }
        else if (view.Reviewed + view.Skipped == 0)
        {
            title = "No files to review";
            description = "New files in Downloads will appear when you refresh.";
        }
        else
        {
            title = view.Skipped > 0 ? "First pass complete" : "Review complete";
            var outcomes = new List<string>(4);
            if (view.Kept > 0)
            {
                outcomes.Add($"{view.Kept} kept");
            }

            if (view.Moved > 0)
            {
                outcomes.Add($"{view.Moved} moved");
            }

            if (view.Recycled > 0)
            {
                outcomes.Add($"{view.Recycled} recycled");
            }

            if (view.Skipped > 0)
            {
                outcomes.Add($"{view.Skipped} set aside");
            }

            description = string.Join("  |  ", outcomes);
        }

        this.TemplateJson = SummaryTemplate;
        this.DataJson = new JsonObject { ["title"] = title, ["description"] = description }.ToJsonString();
    }
}
