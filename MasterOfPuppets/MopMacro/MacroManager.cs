using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using Dalamud.Interface.ImGuiNotification;

namespace MasterOfPuppets;

// TODO: move macros from config to individual json file
internal class MacroManager {
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    // public List<Macro> Macros { get; set; } = new();
    public HashSet<int> SelectedMacrosIndexes = new();

    public void SelectAllMacros() {
        SelectedMacrosIndexes.Clear();

        for (int i = 0; i < _config.Macros.Count; i++) {
            SelectedMacrosIndexes.Add(i);
        }
    }

    public void ClearMacroSelection() {
        SelectedMacrosIndexes.Clear();
    }

    public MacroManager(Configuration config, ConfigSync configSync) {
        _config = config;
        _configSync = configSync;
    }

    public int GetMacrosCount() {
        return _config.Macros.Count;
    }

    public List<string> GetAllTags() {
        return _config.Macros
            .Where(m => m.Tags.Count > 0)
            .SelectMany(m => m.Tags)
            .Select(t => (t ?? string.Empty).Trim())
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(t => t)
            .ToList();
    }

    public bool ContainsMacroName(string macroName) {
        int macroIndex = _config.Macros.FindIndex(macro => string.Equals(macro.Name, macroName, StringComparison.OrdinalIgnoreCase));
        return macroIndex != -1;
    }

    public void AddMacro(Macro macro) {
        if (this.ContainsMacroName(macro.Name)) {
            throw new ArgumentException($"A macro named \"{macro.Name}\" already exists");
        }

        macro.SanitizeActions();
        macro.SanitizeMacroVariablesText();
        _config.Macros.Add(macro);

        _configSync.Save();
    }

    public void UpdateMacro(int macroIdx, Macro macro) {
        bool hasMacroName = _config.Macros
        .Where((m, idx) => idx != macroIdx) // ignore current item name
        .Any(m => string.Equals(m.Name, macro.Name, StringComparison.OrdinalIgnoreCase));

        if (hasMacroName) {
            throw new ArgumentException($"A macro named \"{macro.Name}\" already exists");
        }

        macro.SanitizeActions();
        macro.SanitizeMacroVariablesText();
        _config.Macros[macroIdx] = macro;
        _configSync.Save();
    }

    public int ReplaceInSelectedMacrosActions(string find, string replace, bool ignoreCase = false) {
        if (string.IsNullOrWhiteSpace(find))
            return 0;

        var comparison = ignoreCase
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        int affectedMacros = 0;

        foreach (var index in SelectedMacrosIndexes) {
            if (index < 0 || index >= _config.Macros.Count)
                continue;

            var macro = _config.Macros[index];
            bool macroChanged = false;

            foreach (var command in macro.Commands) {
                if (string.IsNullOrEmpty(command.Actions))
                    continue;

                if (command.Actions.IndexOf(find, comparison) >= 0) {
                    command.Actions = command.Actions.Replace(find, replace, comparison);
                    macroChanged = true;
                }
            }

            if (macroChanged) {
                DalamudApi.PluginLog.Debug($"Replace in macro actrions ({macro.Name}): {find} -> {replace}");
                affectedMacros++;
            }
        }

        if (affectedMacros > 0) {
            _config.Save();
            DalamudApi.ShowNotification(
                $"Replaced {find} by {replace} in {affectedMacros} macros actions",
                NotificationType.Info,
                5000);
        }
        return affectedMacros;
    }

    public int ReplaceInSelectedMacrosTags(string find, string replace, bool ignoreCase = false) {
        if (string.IsNullOrWhiteSpace(find))
            return 0;

        var comparison = ignoreCase
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        int affectedMacros = 0;

        foreach (var index in SelectedMacrosIndexes) {
            if (index < 0 || index >= _config.Macros.Count)
                continue;

            var macro = _config.Macros[index];
            bool macroChanged = false;

            for (int i = 0; i < macro.Tags.Count; i++) {
                var tag = macro.Tags[i];
                if (string.IsNullOrEmpty(tag))
                    continue;

                if (tag.IndexOf(find, comparison) >= 0) {
                    macro.Tags[i] = tag.Replace(find, replace, comparison);
                    macroChanged = true;
                }
            }

            if (macroChanged) {
                DalamudApi.PluginLog.Debug($"Replace in macro tags ({macro.Name}): {find} -> {replace}");
                affectedMacros++;
            }
        }

        if (affectedMacros > 0) {
            _config.Save();
            DalamudApi.ShowNotification(
                $"Replaced \"{find}\" by \"{replace}\" in {affectedMacros} macros tags",
                NotificationType.Info,
                5000);
        }

        return affectedMacros;
    }

    public int RemoveTagFromSelectedMacros(string tagToRemove, bool ignoreCase = false) {
        if (string.IsNullOrWhiteSpace(tagToRemove))
            return 0;

        var comparison = ignoreCase
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        int affectedMacros = 0;

        foreach (var index in SelectedMacrosIndexes) {
            if (index < 0 || index >= _config.Macros.Count)
                continue;

            var macro = _config.Macros[index];
            bool macroChanged = false;

            for (int i = macro.Tags.Count - 1; i >= 0; i--) {
                var tag = macro.Tags[i];
                if (string.IsNullOrEmpty(tag))
                    continue;

                if (string.Equals(tag, tagToRemove, comparison)) {
                    macro.Tags.RemoveAt(i);
                    macroChanged = true;
                }
            }

            if (macroChanged) {
                DalamudApi.PluginLog.Debug(
                    $"Removed tag \"{tagToRemove}\" from macro ({macro.Name})");
                affectedMacros++;
            }
        }

        if (affectedMacros > 0) {
            _config.Save();
            DalamudApi.ShowNotification(
                $"Removed tag \"{tagToRemove}\" from {affectedMacros} macros",
                NotificationType.Info,
                5000);
        }

        return affectedMacros;
    }

    public void DeleteMacro(int itemIndex) {
        var isEmptyList = _config.Macros == null || _config.Macros.Count == 0;
        var isValidIndex = _config.Macros.IndexExists(itemIndex);

        if (isEmptyList || !isValidIndex)
            return;

        _config.Macros.RemoveAt(itemIndex);
        _config.Save();
    }

    public void DeleteSelectedMacros() {
        if (SelectedMacrosIndexes == null || SelectedMacrosIndexes.Count == 0)
            return;

        // remove in reverse order
        var indexesToRemove = SelectedMacrosIndexes.OrderByDescending(i => i).ToList();

        foreach (var index in indexesToRemove) {
            if (_config.Macros.IndexExists(index)) {
                _config.Macros.RemoveAt(index);
            }
        }

        SelectedMacrosIndexes.Clear();
        _config.Save();
    }

    public void CloneMacro(int itemIndex) {
        var isEmptyList = _config.Macros == null || _config.Macros.Count == 0;
        var isValidIndex = _config.Macros.IndexExists(itemIndex);

        if (isEmptyList || !isValidIndex)
            return;

        var clonedMacro = _config.Macros[itemIndex].Clone();
        clonedMacro.Name += " (copy)";
        _config.Macros.Add(clonedMacro);

        _config.Save();
    }

    public void MoveMacroToIndex(int itemIndex, int targetIndex) {
        _config.Macros.MoveItemToIndex(itemIndex, targetIndex);
        _config.Save();
    }

    public Macro GetMacroByIndex(int macroIndex) {
        if (!_config.Macros.IndexExists(macroIndex)) {
            throw new ArgumentException("Invalid macro index");
        }

        return _config.Macros[macroIndex];
    }

    public void RenameMacrosGroupIds(string oldName, string newName) {
        foreach (var macro in _config.Macros) {
            foreach (var command in macro.Commands) {
                for (int i = 0; i < command.GroupIds.Count; i++)
                    if (command.GroupIds[i].Equals(oldName, StringComparison.OrdinalIgnoreCase))
                        command.GroupIds[i] = newName;
            }
        }
    }

    public int FindMacroIndex(string macroNameOrNumber) {
        int macroIndexByName = _config.Macros.FindIndex(macro => string.Equals(macro.Name, macroNameOrNumber, StringComparison.OrdinalIgnoreCase));

        if (!int.TryParse(macroNameOrNumber, out var macroIndexArg) && macroIndexByName == -1) {
            DalamudApi.PluginLog.Error($"Invalid macro name or number {macroNameOrNumber}");
            DalamudApi.ShowNotification($"Invalid macro name or number", NotificationType.Error, 5000);
            throw new ArgumentException($"Invalid macro name or number {macroNameOrNumber}");
        }

        // user input 1 index based
        int macroIndex = macroIndexByName != -1 ? macroIndexByName : macroIndexArg - 1;
        var isValidMacroIndex = _config.Macros.IndexExists(macroIndex);
        if (!isValidMacroIndex) {
            throw new ArgumentException($"Invalid macro index");
        }

        return macroIndex;
    }

    public string ExportMacroToString(int itemIndex, bool includeCids = false) {
        var isEmptyList = _config.Macros == null || _config.Macros.Count == 0;
        var isValidIndex = itemIndex >= 0 && itemIndex < _config.Macros.Count;

        if (isEmptyList || !isValidIndex) {
            DalamudApi.PluginLog.Error("Invalid macro index");
            throw new ArgumentException("Invalid macro index");
        }

        var clonedMacro = _config.Macros[itemIndex].Clone(includeCids);
        string macroJson = clonedMacro.JsonSerialize();
        return macroJson.Compress();
    }

    public void ImportMacroFromString(string macroInput) {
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

        string macroString;
        if (macroInput.StartsWith("{") && macroInput.EndsWith("}")) {
            macroString = macroInput;
        } else if (macroInput.StartsWith("[") && macroInput.EndsWith("]")) {
            var list = macroInput.JsonDeserialize<List<Macro>>();
            if (list != null && list.Count > 0) {
                foreach (var m in list) {
                    _config.Macros.Add(m);
                }
                _config.Save();
                return;
            }
            throw new ArgumentException("Invalid macro list");
        } else {
            macroString = macroInput.Decompress();
        }

        var newMacro = macroString.JsonDeserialize<Macro>();

        if (newMacro == null) {
            throw new ArgumentException("Invalid macro data");
        }

        _config.Macros.Add(newMacro);
        _config.Save();
    }

    public void ExportSelectedMacrosToFile(string filePath, bool includeCids = false) {
        try {
            if (SelectedMacrosIndexes == null || SelectedMacrosIndexes.Count == 0) return;

            var selectedMacros = _config.Macros
            .Select((macro, index) => new { macro, index })
            .Where(x => SelectedMacrosIndexes.Contains(x.index))
            .Select(x => x.macro.Clone(includeCids))
            .ToList();

            JsonFile.Save(filePath, selectedMacros);

            DalamudApi.ShowNotification("Macros Exported!", NotificationType.Success, 5000);
        } catch (Exception e) {
            DalamudApi.PluginLog.Warning(e, "Error while exporting macros");
            DalamudApi.ShowNotification("Error while exporting macros", NotificationType.Error, 5000);
        }
    }

    public void ExportMacrosToFile(string filePath, bool includeCids = false) {
        try {
            var selectedMacros = _config.Macros
            .Select((macro, index) => new { macro, index })
            .Select(x => x.macro.Clone(includeCids))
            .ToList();

            JsonFile.Save(filePath, selectedMacros);

            DalamudApi.ShowNotification("Macros Exported!", NotificationType.Success, 5000);
        } catch (Exception e) {
            DalamudApi.PluginLog.Warning(e, "Error while exporting macros");
            DalamudApi.ShowNotification("Error while exporting macros", NotificationType.Error, 5000);
        }
    }

    public void BackupMacros() {
        try {
            var dateNow = DateTime.Now.ToString("yyyy-MM-dd_HHmmss");
            var exportFileName = $"mop-macro-backup-{dateNow}.json";
            string filePath = Path.Combine(DalamudApi.PluginInterface.ConfigDirectory.FullName, exportFileName);

            JsonFile.Save(filePath, _config.Macros);
            DalamudApi.ShowNotification($"Macro backup success: {exportFileName}", NotificationType.Success, 5000);
        } catch (Exception e) {
            DalamudApi.PluginLog.Warning(e, "Error while backuping macros");
            DalamudApi.ShowNotification("Error while backuping macros", NotificationType.Error, 5000);
        }
    }

    public void ImportMacrosFromFile(string filePath, MacroImportMode importMode, bool includeCids, bool backupBeforeImport) {
        try {
            if (backupBeforeImport) {
                this.BackupMacros();
            }

            var macrosImport = JsonFile.Load<List<Macro>>(filePath) ?? new List<Macro>();

            if (!includeCids) {
                macrosImport = macrosImport
                .Select(macro => macro.Clone(includeCids: false))
                .ToList();
            }

            var macroIndexMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _config.Macros.Count; i++) {
                if (!string.IsNullOrEmpty(_config.Macros[i].Name)) {
                    macroIndexMap[_config.Macros[i].Name] = i;
                }
            }

            void AddImportedMacro(Macro macro) {
                int newIndex = _config.Macros.Count;
                _config.Macros.Add(macro);
                macroIndexMap[macro.Name] = newIndex;
            }

            switch (importMode) {
                case MacroImportMode.AppendAll:
                    foreach (var macroImport in macrosImport) {
                        if (macroIndexMap.ContainsKey(macroImport.Name)) {
                            macroImport.Name = $"{macroImport.Name} (copy)";
                        }

                        AddImportedMacro(macroImport);
                    }
                    break;

                case MacroImportMode.AppendNew:
                    foreach (var macroImport in macrosImport) {
                        if (!macroIndexMap.ContainsKey(macroImport.Name)) {
                            AddImportedMacro(macroImport);
                        }
                    }
                    break;

                case MacroImportMode.Merge: {
                        foreach (var macroImport in macrosImport) {
                            if (macroIndexMap.TryGetValue(macroImport.Name, out var idx)) {
                                _config.Macros[idx] = macroImport;
                            } else {
                                AddMacro(macroImport);
                            }
                        }
                    }
                    break;

                case MacroImportMode.ReplaceExisting: {
                        foreach (var macroImport in macrosImport) {
                            if (macroIndexMap.TryGetValue(macroImport.Name, out var idx)) {
                                _config.Macros[idx] = macroImport;
                            }
                        }
                    }
                    break;

                case MacroImportMode.OverwriteAll:
                    _config.Macros = macrosImport;
                    break;
            }

            _configSync.Save();
            DalamudApi.ShowNotification("Macros imported!", NotificationType.Success, 5000);
        } catch (Exception e) {
            DalamudApi.PluginLog.Error(e, "Error while importing macros");
            DalamudApi.ShowNotification("Error while importing macros", NotificationType.Error, 5000);
        }
    }
}

public enum MacroImportMode {
    AppendAll,
    AppendNew,
    Merge,
    ReplaceExisting,
    OverwriteAll
}
