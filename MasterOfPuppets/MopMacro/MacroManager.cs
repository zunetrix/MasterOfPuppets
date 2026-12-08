using System;
using System.Collections.Generic;
using System.Linq;

using Dalamud.Interface.ImGuiNotification;

namespace MasterOfPuppets;

// TODO: move macros from config to individual json file
/// <summary>
/// The macro list: add, update, delete, clone, reorder, selection. Import/export and backups are in
/// MacroManager.ImportExport.cs, the batch edits of the selected macros in MacroManager.Batch.cs.
/// </summary>
[AutoConstruct]
internal partial class MacroManager {
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;

    // Selected macros, by reference: positions change when a macro is deleted, moved or imported, and
    // a selection by index then pointed at other macros. A macro that leaves the list (deleted, replaced
    // by an import or a config sync) simply stops counting as selected.
    private readonly HashSet<Macro> _selected = new(ReferenceEqualityComparer.Instance);

    #region Selection

    public bool IsSelected(Macro macro) => _selected.Contains(macro);

    public void SetSelected(Macro macro, bool selected) {
        if (selected) _selected.Add(macro);
        else _selected.Remove(macro);
    }

    /// <summary>Adds <paramref name="macros"/> to the selection (e.g. the macros the filter shows).</summary>
    public void SelectMacros(IEnumerable<Macro> macros) {
        foreach (var macro in macros) _selected.Add(macro);
    }

    public void UnselectMacros(IEnumerable<Macro> macros) {
        foreach (var macro in macros) _selected.Remove(macro);
    }

    public void ClearMacroSelection() => _selected.Clear();

    /// <summary>The selected macros still in the list, in list order.</summary>
    public List<Macro> GetSelectedMacros() {
        PruneSelection();
        return _config.Macros.Where(_selected.Contains).ToList();
    }

    public int SelectedCount {
        get {
            PruneSelection();
            return _selected.Count;
        }
    }

    private void PruneSelection() {
        if (_selected.Count == 0) return;
        var inList = new HashSet<Macro>(_config.Macros, ReferenceEqualityComparer.Instance);
        _selected.RemoveWhere(m => !inList.Contains(m));
    }

    #endregion

    #region Reveal

    private Macro? _revealRequest;

    /// <summary>Asks the Macros page to scroll to <paramref name="macro"/> and highlight it (added, cloned, renamed...).</summary>
    public void RequestReveal(Macro macro) => _revealRequest = macro;

    /// <summary>The macro to scroll to, once: the request is cleared.</summary>
    public Macro? TakeRevealRequest() {
        var macro = _revealRequest;
        _revealRequest = null;
        return macro;
    }

    #endregion

    public int GetMacrosCount() {
        return _config.Macros.Count;
    }

    /// <summary>Position of this exact macro object in the list, or -1.</summary>
    public int IndexOf(Macro macro) => _config.Macros.FindIndex(m => ReferenceEquals(m, macro));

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

    /// <summary><paramref name="name"/>, or "name (copy)", "name (copy 2)"... when the list already has it.</summary>
    public string UniqueName(string name) => UniqueName(name, ContainsMacroName);

    private static string UniqueName(string name, Func<string, bool> exists) {
        if (!exists(name)) return name;
        var candidate = $"{name} (copy)";
        for (var n = 2; exists(candidate); n++)
            candidate = $"{name} (copy {n})";
        return candidate;
    }

    public void AddMacro(Macro macro) {
        if (this.ContainsMacroName(macro.Name)) {
            throw new ArgumentException($"A macro named \"{macro.Name}\" already exists");
        }

        macro.SanitizeActions();
        macro.SanitizeMacroVariablesText();
        _config.Macros.Add(macro);
        RequestReveal(macro);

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
        var wasSelected = _selected.Remove(_config.Macros[macroIdx]);
        _config.Macros[macroIdx] = macro;
        if (wasSelected) _selected.Add(macro);
        RequestReveal(macro);
        _configSync.Save();
    }

    public void DeleteMacro(int itemIndex) {
        if (!_config.Macros.IndexExists(itemIndex))
            return;

        _selected.Remove(_config.Macros[itemIndex]);
        _config.Macros.RemoveAt(itemIndex);
        _config.Save();
    }

    /// <summary>Deletes the selected macros. Returns how many were deleted.</summary>
    public int DeleteSelectedMacros() {
        var removed = _config.Macros.RemoveAll(_selected.Contains);
        _selected.Clear();
        if (removed > 0) _config.Save();
        return removed;
    }

    public void CloneMacro(int itemIndex) {
        if (!_config.Macros.IndexExists(itemIndex))
            return;

        var clonedMacro = _config.Macros[itemIndex].Clone();
        clonedMacro.Name = UniqueName(clonedMacro.Name);
        _config.Macros.Add(clonedMacro); // at the end: inserting would renumber the macros after it (/mop run N)
        RequestReveal(clonedMacro);

        _config.Save();
    }

    public void MoveMacroToIndex(int itemIndex, int targetIndex) {
        _config.Macros.MoveItemToIndex(itemIndex, targetIndex);
        _config.Save();
    }

    /// <summary>Moves the selected macros to the top, keeping their order.</summary>
    public void MoveSelectedMacrosToTop() {
        var selected = GetSelectedMacros();
        if (selected.Count == 0) return;
        var rest = _config.Macros.Where(m => !_selected.Contains(m)).ToList();
        _config.Macros.Clear();
        _config.Macros.AddRange(selected);
        _config.Macros.AddRange(rest);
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
}

public enum MacroImportMode {
    AppendAll,
    AppendNew,
    Merge,
    ReplaceExisting,
    OverwriteAll
}
