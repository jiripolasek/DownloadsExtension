// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;
using JPSoftworks.DownloadsExtension.Files;

namespace JPSoftworks.DownloadsExtension.Helpers;

internal sealed partial class DownloadSettingsManager
{
    private sealed class FolderPathsSetting : TextSetting
    {
        private readonly bool _useFolderList;

        public FolderPathsSetting(bool useFolderList)
            : base("folders", "Folder paths", "One full path per line. Leave empty for Windows Downloads.", "")
        {
            this._useFolderList = useFolderList;
        }

        internal void SetPaths(string[] paths)
        {
            this.Value = this._useFolderList
                ? new JsonArray(paths.Select(path => (JsonNode)new JsonObject { ["value"] = path }).ToArray()).ToJsonString()
                : string.Join(Environment.NewLine, paths);
        }

        internal string[] GetPaths()
        {
            if (!this._useFolderList)
            {
                return (this.Value ?? "").Split(
                    ["\r\n", "\n", "\r"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            }

            if (JsonNode.Parse(this.Value ?? "") is not JsonArray list)
            {
                throw new JsonException();
            }

            var paths = new string[list.Count];
            for (var index = 0; index < list.Count; index++)
            {
                var entry = list[index] is JsonObject item ? item["value"] : list[index];
                if (entry is not JsonValue value || !value.TryGetValue<string>(out var path) || string.IsNullOrWhiteSpace(path))
                {
                    throw new JsonException();
                }

                paths[index] = path;
            }

            return paths;
        }

        public override Dictionary<string, object> ToDictionary()
        {
            return this._useFolderList
                ? new()
                {
                    ["type"] = "Input.CommandPalette.FilePathList",
                    ["id"] = this.Key,
                    ["header"] = this.Label,
                    ["description"] = "An empty list uses Windows Downloads.",
                    ["value"] = this.Value ?? "[]",
                    ["allowFiles"] = false,
                    ["allowFolders"] = true,
                    ["preventDuplicates"] = true,
                }
                : base.ToDictionary();
        }
    }
}
