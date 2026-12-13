using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

internal partial class GameSettingsWidget {

    private void DrawProfileConfigKeysTab() {
        var selectedCount = _config.GameSettingsProfileKeys.Count;
        ImGui.TextUnformatted("Settings saved and applied by the profiles");
        ImGui.SameLine();
        ImUi.TextMuted($"· {selectedCount} selected");
        ImUi.HelpMarker("""
        Only the checked keys are stored when a profile is created or updated, and only they are applied.
        The others are left as each client has them.

        The selection is the same for every profile. After checking a new key, update the snapshot of each profile
        (or Edit in game and Save): until then the profile does not have a value for it, and the profile list
        shows a warning.

        Select Default checks the usual graphics, display, performance and sound keys, which is what most
        multiboxing setups need. Keys about the interface (hotbars, chat log, nameplates...) are better left out
        unless you want every client to look the same.

        The names are the game's own config keys. Hover a key to see where it usually is in the game,
        and use the open button of each group to open that game window.
        """);
        ImGui.Spacing();

        // Search + filter controls
        ImGui.SetNextItemWidth(240 * ImGuiHelpers.GlobalScale);
        ImGui.InputTextWithHint("##GscPKSearch", Language.SearchInputLabel,
            ref _profileKeySearchFilter, 64);

        ImGui.SameLine();
        ImGui.Checkbox("Show Selected Only##GscPKShowSelected",
            ref _showOnlyEnabledProfileKeys);

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.List, "##GscPKDefault",
                "Select Default: graphics, display, performance and sound keys (replaces the selection)")) {
            _config.GameSettingsProfileKeys.Clear();
            foreach (var key in GameSettingsManager.DefaultGameSettingsProfileKeys)
                _config.GameSettingsProfileKeys.Add(key);
            _configSync.Save();
        }

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Check, "##GscPKAll", "Select All")) {
            foreach (var k in GameSettingsManager.GetAllGameSettingsKeys())
                _config.GameSettingsProfileKeys.Add(k);
            _configSync.Save();
        }

        ImGui.SameLine();
        if (ImUi.GuardIconButton(FontAwesomeIcon.Times, "##GscPKNone", "Select None")) {
            _config.GameSettingsProfileKeys.Clear();
            _configSync.Save();
        }

        ImGui.SameLine();
        DrawOpenGameWindowButtons("##GscPKOpen");

        ImGui.Spacing();

        using var list = ImRaii.Child("##GscPKList", new Vector2(-1, -1), true);

        var keys = GameSettingsManager.GetAllGameSettingsKeys()
            .Where(k => string.IsNullOrEmpty(_profileKeySearchFilter) ||
                        k.Contains(_profileKeySearchFilter, StringComparison.OrdinalIgnoreCase))
            .Where(k => !_showOnlyEnabledProfileKeys || _config.GameSettingsProfileKeys.Contains(k))
            .Select(k => (Key: k, Source: GameSettingsManager.GetKeySource(k)))
            .GroupBy(k => GameSettingsCategories.Classify(k.Key, k.Source))
            .OrderBy(g => g.Key);

        var any = false;
        foreach (var group in keys) {
            any = true;
            DrawKeyCategory(group.Key, group.ToList());
        }
        if (!any) ImUi.TextMuted("Nothing matches the search.");
    }

    private void DrawKeyCategory(GameSettingsCategory category, List<(string Key, GameSettingsSource? Source)> keys) {
        var selected = keys.Count(k => _config.GameSettingsProfileKeys.Contains(k.Key));
        // "###" keeps the open state when the count in the label changes
        var label = $"{GameSettingsCategories.Label(category)} ({selected}/{keys.Count})###GscPKCat{category}";
        if (!string.IsNullOrEmpty(_profileKeySearchFilter)) {
            // searching shows every group open, so the matches are visible
            var open = true;
            ImUi.Section(label, ref open);
        } else if (!ImUi.Section(label, defaultOpen: false)) {
            return;
        }

        using var id = ImRaii.PushId($"GscPKCat{category}");
        using var indent = ImRaii.PushIndent();

        DrawCategoryLocation(category, keys[0].Source, 0);
        ImGui.SameLine();
        if (ImGui.SmallButton("All")) {
            foreach (var (key, _) in keys) _config.GameSettingsProfileKeys.Add(key);
            _configSync.Save();
        }
        ImUi.ToolTip("Check every key of this group (the visible ones, when searching)");
        ImGui.SameLine();
        if (ImGui.SmallButton("None")) {
            foreach (var (key, _) in keys) _config.GameSettingsProfileKeys.Remove(key);
            _configSync.Save();
        }
        ImUi.ToolTip("Uncheck every key of this group (the visible ones, when searching)");

        // two columns of checkboxes: the keys are short and the groups long
        var columns = Math.Max(1, (int)(ImGui.GetContentRegionAvail().X / (260f * ImGuiHelpers.GlobalScale)));
        if (!ImGui.BeginTable("##GscPKKeys", columns, ImGuiTableFlags.NoSavedSettings)) return;
        foreach (var (key, source) in keys) {
            ImGui.TableNextColumn();
            bool enabled = _config.GameSettingsProfileKeys.Contains(key);
            if (ImGui.Checkbox(key, ref enabled)) {
                if (enabled) _config.GameSettingsProfileKeys.Add(key);
                else _config.GameSettingsProfileKeys.Remove(key);
                _configSync.Save();
            }
            ImUi.ToolTip($"{key}\nUsually in {GameSettingsCategories.Location(category, source)}" +
                         (GameSettingsManager.DefaultGameSettingsProfileKeys.Contains(key) ? "\nPart of the default selection" : string.Empty));
        }
        ImGui.EndTable();
        ImGui.Spacing();
    }
}
