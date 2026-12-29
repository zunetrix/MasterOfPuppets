using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using Dalamud.Interface.ImGuiNotification;

namespace MasterOfPuppets;

/// <summary>What an import would do, computed before anything changes (shown for confirmation).</summary>
internal sealed class MacroImportPreview {
    public required string FilePath { get; init; }
    public required MacroImportMode Mode { get; init; }
    public required bool IncludeCids { get; init; }
    public required int IncomingCount { get; init; }
    public List<string> Added { get; } = new();
    public List<string> Replaced { get; } = new();
    public List<string> Skipped { get; } = new();
    public List<string> Removed { get; } = new();

    public bool ChangesAnything => Added.Count > 0 || Replaced.Count > 0 || Removed.Count > 0;
}

/// <summary>A macro backup file in the config folder.</summary>
internal sealed record MacroBackupInfo(string FilePath, string FileName, DateTime CreatedLocal, long SizeBytes, int? MacroCount);

internal partial class MacroManager {
    public const string BackupFilePrefix = "mop-macro-backup-";

    public static string BackupDirectory => DalamudApi.PluginInterface.ConfigDirectory.FullName;

    #region Clipboard

    public string ExportMacroToString(int itemIndex, bool includeCids = false) {
        if (!_config.Macros.IndexExists(itemIndex)) {
            DalamudApi.PluginLog.Error("Invalid macro index");
            throw new ArgumentException("Invalid macro index");
        }

        var clonedMacro = _config.Macros[itemIndex].Clone(includeCids);
        string macroJson = clonedMacro.JsonSerialize();
        return macroJson.Compress();
    }

    /// <summary>
    /// Imports one macro (compressed blob or JSON object) or a JSON list. Names already in the list get
    /// " (copy)". Returns how many macros were added.
    /// </summary>
    public int ImportMacroFromString(string macroInput) {
        if (string.IsNullOrWhiteSpace(macroInput)) {
            throw new ArgumentException("Macro import string is empty");
        }

        macroInput = macroInput.Trim();
        // Strip markdown code fences if copied directly from chat/docs
        macroInput = System.Text.RegularExpressions.Regex.Replace(
            macroInput,
            @"^```[a-zA-Z]*\r?\n?|```$",
            string.Empty,
            System.Text.RegularExpressions.RegexOptions.Multiline).Trim();

        List<Macro> macros;
        if (macroInput.StartsWith('[') && macroInput.EndsWith(']')) {
            macros = macroInput.JsonDeserialize<List<Macro>>() ?? new();
            if (macros.Count == 0)
                throw new ArgumentException("Invalid macro list");
        } else {
            var macroString = macroInput.StartsWith('{') && macroInput.EndsWith('}') ? macroInput : macroInput.Decompress();
            var macro = macroString.JsonDeserialize<Macro>() ?? throw new ArgumentException("Invalid macro data");
            macros = [macro];
        }

        foreach (var macro in macros) {
            macro.Name = UniqueName(string.IsNullOrWhiteSpace(macro.Name) ? "Imported macro" : macro.Name);
            macro.SanitizeActions();
            macro.SanitizeMacroVariablesText();
            _config.Macros.Add(macro);
        }
        RequestReveal(macros[^1]);
        _config.Save();
        WarnAboutErrors(macros);
        return macros.Count;
    }

    /// <summary>An import keeps the macros as they came, so it tells which ones need a fix.</summary>
    private static void WarnAboutErrors(IEnumerable<Macro> imported) {
        var names = imported
            .Where(macro => MacroValidator.Validate(macro).Any(problem => problem.IsError))
            .Select(macro => $"\"{macro.Name}\"")
            .ToList();
        if (names.Count == 0)
            return;
        var shown = string.Join(", ", names.Take(5)) + (names.Count > 5 ? $" and {names.Count - 5} more" : string.Empty);
        DalamudApi.ShowNotification($"Fix before using: {shown}. Open the macro and save it to see what is wrong", NotificationType.Warning, 10000);
    }

    #endregion

    #region Export

    public void ExportSelectedMacrosToFile(string filePath, bool includeCids = false) =>
        ExportToFile(filePath, GetSelectedMacros(), includeCids);

    public void ExportMacrosToFile(string filePath, bool includeCids = false) =>
        ExportToFile(filePath, _config.Macros, includeCids);

    private static void ExportToFile(string filePath, IEnumerable<Macro> macros, bool includeCids) {
        try {
            var export = macros.Select(m => m.Clone(includeCids)).ToList();
            if (export.Count == 0) {
                DalamudApi.ShowNotification("No macros to export", NotificationType.Warning, 5000);
                return;
            }

            JsonFile.Save(filePath, export);
            DalamudApi.ShowNotification($"{export.Count} macro(s) exported to {Path.GetFileName(filePath)}", NotificationType.Success, 5000);
        } catch (Exception e) {
            DalamudApi.PluginLog.Warning(e, "Error while exporting macros");
            DalamudApi.ShowNotification("Error while exporting macros", NotificationType.Error, 5000);
        }
    }

    #endregion

    #region Import

    /// <summary>
    /// Reads <paramref name="filePath"/> and works out what importing it in <paramref name="mode"/> would do,
    /// without changing anything. Null (with a notification) when the file cannot be read.
    /// </summary>
    public MacroImportPreview? PreviewImport(string filePath, MacroImportMode mode, bool includeCids) {
        var incoming = LoadImportFile(filePath, includeCids);
        if (incoming == null) return null;

        var preview = new MacroImportPreview {
            FilePath = filePath, Mode = mode, IncludeCids = includeCids, IncomingCount = incoming.Count,
        };
        BuildImportResult(incoming, mode, preview);
        return preview;
    }

    /// <summary>
    /// Imports the preview's file again (the list may have changed since the preview). With
    /// <paramref name="backupFirst"/>, stops when the backup fails, so nothing is lost without a backup.
    /// </summary>
    public bool ApplyImport(MacroImportPreview preview, bool backupFirst) {
        var incoming = LoadImportFile(preview.FilePath, preview.IncludeCids);
        if (incoming == null) return false;

        if (backupFirst && !BackupMacros(notify: false)) {
            DalamudApi.ShowNotification("Import cancelled: the backup of your macros failed", NotificationType.Error, 8000);
            return false;
        }

        try {
            var report = new MacroImportPreview {
                FilePath = preview.FilePath, Mode = preview.Mode, IncludeCids = preview.IncludeCids, IncomingCount = incoming.Count,
            };
            var result = BuildImportResult(incoming, preview.Mode, report);
            _config.Macros.Clear();
            _config.Macros.AddRange(result);
            _configSync.Save();

            var parts = new List<string>();
            if (report.Added.Count > 0) parts.Add($"{report.Added.Count} added");
            if (report.Replaced.Count > 0) parts.Add($"{report.Replaced.Count} replaced");
            if (report.Removed.Count > 0) parts.Add($"{report.Removed.Count} removed");
            if (report.Skipped.Count > 0) parts.Add($"{report.Skipped.Count} skipped");
            DalamudApi.ShowNotification($"Macros imported: {(parts.Count > 0 ? string.Join(", ", parts) : "nothing changed")}",
                NotificationType.Success, 6000);
            var imported = report.Added.Concat(report.Replaced).ToHashSet(StringComparer.OrdinalIgnoreCase);
            WarnAboutErrors(result.Where(macro => imported.Contains(macro.Name)));
            return true;
        } catch (Exception e) {
            DalamudApi.PluginLog.Error(e, "Error while importing macros");
            DalamudApi.ShowNotification("Error while importing macros", NotificationType.Error, 5000);
            return false;
        }
    }

    private static List<Macro>? LoadImportFile(string filePath, bool includeCids) {
        try {
            var macros = JsonFile.Load<List<Macro>>(filePath) ?? new List<Macro>();
            return macros
                .Where(m => m != null)
                .Select(m => m.Clone(includeCids))
                .ToList();
        } catch (Exception e) {
            DalamudApi.PluginLog.Error(e, $"Error while reading macro file {filePath}");
            DalamudApi.ShowNotification($"Unable to read {Path.GetFileName(filePath)}", NotificationType.Error, 5000);
            return null;
        }
    }

    /// <summary>
    /// The list after importing <paramref name="incoming"/>; fills <paramref name="report"/> with the names
    /// added, replaced, skipped and removed. Does not touch the current list or the incoming macros.
    /// </summary>
    private List<Macro> BuildImportResult(List<Macro> incoming, MacroImportMode mode, MacroImportPreview report) {
        if (mode == MacroImportMode.OverwriteAll) {
            report.Removed.AddRange(_config.Macros.Select(m => m.Name));
            var fresh = new List<Macro>();
            var freshNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var macro in incoming) {
                var copy = Sanitized(macro, UniqueName(macro.Name, freshNames.Contains));
                freshNames.Add(copy.Name);
                fresh.Add(copy);
                report.Added.Add(copy.Name);
            }
            return fresh;
        }

        var result = new List<Macro>(_config.Macros);
        var indexByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < result.Count; i++)
            if (!string.IsNullOrEmpty(result[i].Name))
                indexByName.TryAdd(result[i].Name, i);

        void Add(Macro macro) {
            indexByName[macro.Name] = result.Count;
            result.Add(macro);
            report.Added.Add(macro.Name);
        }

        foreach (var macro in incoming) {
            var exists = indexByName.TryGetValue(macro.Name, out var idx);
            switch (mode) {
                case MacroImportMode.AppendAll:
                    // a unique name also against macros added earlier from the same file
                    Add(Sanitized(macro, UniqueName(macro.Name, indexByName.ContainsKey)));
                    break;

                case MacroImportMode.AppendNew:
                    if (exists) report.Skipped.Add(macro.Name);
                    else Add(Sanitized(macro, macro.Name));
                    break;

                case MacroImportMode.Merge:
                    if (exists) {
                        result[idx] = Sanitized(macro, result[idx].Name);
                        report.Replaced.Add(macro.Name);
                    } else {
                        Add(Sanitized(macro, macro.Name));
                    }
                    break;

                case MacroImportMode.ReplaceExisting:
                    if (exists) {
                        result[idx] = Sanitized(macro, result[idx].Name);
                        report.Replaced.Add(macro.Name);
                    } else {
                        report.Skipped.Add(macro.Name);
                    }
                    break;
            }
        }
        return result;
    }

    private static Macro Sanitized(Macro macro, string name) {
        var copy = macro.Clone();
        copy.Name = name;
        copy.SanitizeActions();
        copy.SanitizeMacroVariablesText();
        return copy;
    }

    #endregion

    #region Backups

    private List<MacroBackupInfo>? _backupsCache;
    private DateTime _backupsCacheTime;
    // macro count per backup file: files never change once written, so each one is read only once
    private readonly Dictionary<string, int?> _backupCounts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Writes the current macros to a new backup file, then deletes the oldest backups beyond
    /// <see cref="Configuration.MacroBackupKeep"/>. Returns false (and notifies) when the write fails.
    /// </summary>
    public bool BackupMacros(bool notify = true) {
        try {
            var dateNow = DateTime.Now.ToString("yyyy-MM-dd_HHmmss");
            var fileName = $"{BackupFilePrefix}{dateNow}.json";
            var filePath = Path.Combine(BackupDirectory, fileName);
            // two backups in the same second (e.g. backup + import): keep both
            for (var n = 2; File.Exists(filePath); n++)
                filePath = Path.Combine(BackupDirectory, $"{BackupFilePrefix}{dateNow}_{n}.json");

            JsonFile.Save(filePath, _config.Macros);
            _backupCounts[filePath] = _config.Macros.Count;
            PruneBackups();
            InvalidateBackups();

            if (notify)
                DalamudApi.ShowNotification($"Macro backup created: {Path.GetFileName(filePath)} ({_config.Macros.Count} macros)",
                    NotificationType.Success, 5000);
            return true;
        } catch (Exception e) {
            DalamudApi.PluginLog.Warning(e, "Error while backing up macros");
            DalamudApi.ShowNotification("Error while backing up macros", NotificationType.Error, 5000);
            return false;
        }
    }

    /// <summary>The backup files, newest first. Cached for a few seconds: the UI calls it every frame.</summary>
    public IReadOnlyList<MacroBackupInfo> GetBackups() {
        if (_backupsCache != null && DateTime.UtcNow - _backupsCacheTime < TimeSpan.FromSeconds(5))
            return _backupsCache;

        try {
            _backupsCache = new DirectoryInfo(BackupDirectory)
                .EnumerateFiles($"{BackupFilePrefix}*.json")
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Select(f => new MacroBackupInfo(f.FullName, f.Name, f.LastWriteTime, f.Length, BackupMacroCount(f.FullName)))
                .ToList();
        } catch (Exception e) {
            DalamudApi.PluginLog.Warning(e, "Error while listing macro backups");
            _backupsCache = new();
        }
        _backupsCacheTime = DateTime.UtcNow;
        return _backupsCache;
    }

    public void InvalidateBackups() => _backupsCache = null;

    private int? BackupMacroCount(string filePath) {
        if (_backupCounts.TryGetValue(filePath, out var count)) return count;
        try {
            count = JsonFile.Load<List<Macro>>(filePath)?.Count;
        } catch {
            count = null;
        }
        return _backupCounts[filePath] = count;
    }

    private void PruneBackups() {
        var keep = _config.MacroBackupKeep;
        if (keep <= 0) return;

        var old = new DirectoryInfo(BackupDirectory)
            .EnumerateFiles($"{BackupFilePrefix}*.json")
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Skip(keep);
        foreach (var file in old) {
            try {
                file.Delete();
                _backupCounts.Remove(file.FullName);
            } catch (Exception e) {
                DalamudApi.PluginLog.Warning(e, $"Unable to delete old macro backup {file.Name}");
            }
        }
    }

    /// <summary>
    /// Replaces every macro with the backup's. The current macros are backed up first; the restore stops
    /// if that backup fails.
    /// </summary>
    public bool RestoreBackup(string filePath) {
        // read first: the backup below may prune this very file when it is the oldest one kept
        var macros = LoadImportFile(filePath, includeCids: true);
        if (macros == null) return false;

        if (!BackupMacros(notify: false)) {
            DalamudApi.ShowNotification("Restore cancelled: the backup of your current macros failed", NotificationType.Error, 8000);
            return false;
        }

        _config.Macros.Clear();
        _config.Macros.AddRange(macros);
        _configSync.Save();
        DalamudApi.ShowNotification($"Restored {macros.Count} macros from {Path.GetFileName(filePath)}", NotificationType.Success, 6000);
        return true;
    }

    public void DeleteBackup(string filePath) {
        try {
            File.Delete(filePath);
            _backupCounts.Remove(filePath);
        } catch (Exception e) {
            DalamudApi.PluginLog.Warning(e, $"Unable to delete macro backup {filePath}");
            DalamudApi.ShowNotification("Unable to delete the backup", NotificationType.Error, 5000);
        }
        InvalidateBackups();
    }

    #endregion
}
