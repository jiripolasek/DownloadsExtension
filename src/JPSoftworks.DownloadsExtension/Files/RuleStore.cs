// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace JPSoftworks.DownloadsExtension.Files;

internal sealed class RuleStore
{
    private readonly string _path;
    private readonly Lock _gate = new();
    private DownloadRules _current;

    internal string? LoadError { get; private set; }

    internal RuleStore(string path)
    {
        this._path = path;
        try
        {
            using var stream = File.OpenRead(path);
            var settings = JsonSerializer.Deserialize(stream, RuleJsonContext.Default.DownloadRules) ?? throw new JsonException();
            if (settings.Rules is null
                || settings.Rules.Any(rule => rule?.Extensions is null || rule.Folder is null)
                || settings.CleanupRules is null
                || settings.CleanupRules.Any(rule => rule?.Extensions is null))
            {
                throw new JsonException();
            }

            this._current
                = new DownloadRules(
                    settings.Automatic,
                    [.. settings.Rules.Select(rule => DownloadRule.Create(rule.Id, string.Join(',', rule.Extensions), rule.Folder))])
                {
                    CleanupRules =
                    [
                        .. settings.CleanupRules.Select(rule => CleanupRule.Create(
                            rule.Id, string.Join(',', rule.Extensions), rule.Days, rule.IncludeSubfolders))
                    ],
                    View = Enum.IsDefined(settings.View.Mode) ? settings.View : DownloadViewPreferences.Default,
                    GroupNewDownloads = settings.GroupNewDownloads,
                    DownloadFolders = DownloadLibrary.NormalizeLocations(settings.DownloadFolders ?? []),
                };
            if (this._current.Rules.Select(rule => rule.Id).Distinct().Count() != this._current.Rules.Length
                || this._current.CleanupRules.Select(rule => rule.Id).Distinct().Count() != this._current.CleanupRules.Length)
            {
                throw new JsonException();
            }
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            this._current = DownloadRules.Empty;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            this._current = DownloadRules.Empty;
            this.LoadError = "The sorting settings could not be read. Saving changes will replace them.";
        }
    }

    internal DownloadRules Read()
    {
        return Volatile.Read(ref this._current);
    }

    internal void Change(Func<DownloadRules, DownloadRules> update)
    {
        lock (this._gate)
        {
            var settings = update(this._current);
            Directory.CreateDirectory(Path.GetDirectoryName(this._path)!);
            var temporary = this._path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(stream, settings, RuleJsonContext.Default.DownloadRules);
                }

                File.Move(temporary, this._path, overwrite: true);
            }
            catch
            {
                try
                {
                    File.Delete(temporary);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Report the original save error.
                }

                throw;
            }

            Volatile.Write(ref this._current, settings);
            this.LoadError = null;
        }
    }
}
