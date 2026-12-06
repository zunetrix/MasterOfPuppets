using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

internal partial class GameSettingsWidget {

    private void DrawProfileConfigKeysTab() {
        ImGui.TextWrapped(
            "Select which game settings should be stored in profiles. Unchecked keys will be ignored.");
        ImGui.Spacing();

        // Search + filter controls
        ImGui.SetNextItemWidth(240 * ImGuiHelpers.GlobalScale);
        ImGui.InputTextWithHint("##GscPKSearch", Language.SearchInputLabel,
            ref _profileKeySearchFilter, 64);

        ImGui.SameLine();
        ImGui.Checkbox("Show Selected Only##GscPKShowSelected",
            ref _showOnlyEnabledProfileKeys);

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.List, "##GscPKDefault", "Select Default")) {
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
        if (ImUi.IconButton(FontAwesomeIcon.Times, "##GscPKNone", "Select None")) {
            _config.GameSettingsProfileKeys.Clear();
            _configSync.Save();
        }

        ImGui.Spacing();

        float listH = ImGui.GetContentRegionAvail().Y;
        using (ImRaii.Child("##GscPKList", new System.Numerics.Vector2(-1, listH), true)) {
            var keys = GameSettingsManager.GetAllGameSettingsKeys();
            foreach (var key in keys) {
                if (!string.IsNullOrEmpty(_profileKeySearchFilter) &&
                    !key.Contains(_profileKeySearchFilter,
                        System.StringComparison.OrdinalIgnoreCase))
                    continue;

                bool enabled = _config.GameSettingsProfileKeys.Contains(key);
                if (_showOnlyEnabledProfileKeys && !enabled) continue;

                if (ImGui.Checkbox(key, ref enabled)) {
                    if (enabled) _config.GameSettingsProfileKeys.Add(key);
                    else _config.GameSettingsProfileKeys.Remove(key);
                    _configSync.Save();
                }
            }
        }
    }
}
