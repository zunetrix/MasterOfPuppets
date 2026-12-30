using System;
using System.Collections.Generic;
using System.Linq;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Ipc;

namespace MasterOfPuppets;

internal class CommandsSettingsWidget : Widget {
    // commandKey → { defaultAlias → current input text }
    private readonly Dictionary<string, Dictionary<string, string>> _aliasInputs = new();

    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly IpcProvider _ipcProvider;

    public CommandsSettingsWidget(Configuration config, ConfigSync configSync, IpcProvider ipcProvider) {
        _config = config;
        _configSync = configSync;
        _ipcProvider = ipcProvider;
    }

    public override void OnShow() {
        foreach (var def in PluginCommandManager.Definitions) {
            _aliasInputs[def.Key] = new();
            foreach (var alias in def.DefaultAliases) {
                if (alias.Equals(def.DefaultCommand, StringComparison.OrdinalIgnoreCase)) continue;
                _aliasInputs[def.Key][alias] = GetEffectiveAliasName(def.Key, alias);
            }
        }
        base.OnShow();
    }

    public override void Draw() {
        using var card = ImUi.Card("Command Aliases", FontAwesomeIcon.Terminal);
        ImUi.TextMuted("A second name for each command: turn it on, or type another one.");

        foreach (var def in PluginCommandManager.Definitions) {
            _config.EnabledCommandAliases.TryGetValue(def.Key, out var enabledAliases);
            if (!_aliasInputs.ContainsKey(def.Key)) _aliasInputs[def.Key] = new();

            foreach (var alias in def.DefaultAliases) {
                if (alias.Equals(def.DefaultCommand, StringComparison.OrdinalIgnoreCase)) continue;
                DrawAliasRow(def, alias, enabledAliases != null && enabledAliases.Contains(alias, StringComparer.OrdinalIgnoreCase));
            }
        }
    }

    // the command on the left; its alias, apply / reset and the switch on the right
    private void DrawAliasRow(PluginCommandManager.MopCommandDef def, string alias, bool enabled) {
        var key = def.Key;
        if (!_aliasInputs[key].TryGetValue(alias, out var aliasInput))
            aliasInput = _aliasInputs[key][alias] = GetEffectiveAliasName(key, alias);

        var stored = GetEffectiveAliasName(key, alias);
        var inputDiffers = !aliasInput.Equals(stored, StringComparison.OrdinalIgnoreCase);
        var isValid = aliasInput.StartsWith('/') && aliasInput.Length >= 2 && !aliasInput.Contains(' ');
        var hasCustom = _config.CustomAliasNames.TryGetValue(key, out var customNames) && customNames.ContainsKey(alias);

        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var inputWidth = 120 * ImGuiHelpers.GlobalScale;
        var width = inputWidth + ImUi.GetIconButtonsWidth(FontAwesomeIcon.Check, FontAwesomeIcon.Undo) + ImUi.ToggleTrackSize.X + spacing * 2;
        using var row = ImUi.SettingRow($"{def.DefaultCommand}##{alias}", def.HelpMessage, width);

        ImGui.SetNextItemWidth(inputWidth);
        if (ImGui.InputText("##name", ref aliasInput, 64))
            _aliasInputs[key][alias] = aliasInput;

        ImGui.SameLine();
        using (ImRaii.Disabled(!inputDiffers || !isValid)) {
            if (ImUi.IconButton(FontAwesomeIcon.Check, "##apply", "Apply the new name")) {
                if (!_config.CustomAliasNames.ContainsKey(key))
                    _config.CustomAliasNames[key] = new();
                _config.CustomAliasNames[key][alias] = aliasInput.Trim().ToLowerInvariant();
                SaveAndRefreshCommands();
            }
        }

        ImGui.SameLine();
        using (ImRaii.Disabled(!hasCustom)) {
            if (ImUi.IconButton(FontAwesomeIcon.Undo, "##reset", $"Reset to {alias}")) {
                customNames?.Remove(alias);
                _aliasInputs[key][alias] = alias;
                SaveAndRefreshCommands();
            }
        }

        ImGui.SameLine();
        if (ImUi.Toggle("##enabled", ref enabled)) {
            if (!_config.EnabledCommandAliases.ContainsKey(key))
                _config.EnabledCommandAliases[key] = new();
            if (enabled)
                _config.EnabledCommandAliases[key].Add(alias);
            else
                _config.EnabledCommandAliases[key].Remove(alias);
            SaveAndRefreshCommands();
        }
    }

    private string GetEffectiveAliasName(string key, string defaultAlias) {
        if (_config.CustomAliasNames.TryGetValue(key, out var names) &&
            names.TryGetValue(defaultAlias, out var custom) &&
            !string.IsNullOrWhiteSpace(custom))
            return custom;
        return defaultAlias;
    }

    private void SaveAndRefreshCommands() {
        _configSync.Save();
        _ipcProvider.RefreshCommands();
    }
}
