using System;
using System.Collections.Generic;
using System.Linq;

using Dalamud.Bindings.ImGui;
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
        ImGui.TextWrapped("Enable and rename aliases for built-in commands");
        ImUi.HelpMarker("Example: enable '/br' as alias for '/mopbr', or rename it to '/broadcast'");

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        foreach (var def in PluginCommandManager.Definitions) {
            var visibleAliases = def.DefaultAliases
                .Where(a => !a.Equals(def.DefaultCommand, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (visibleAliases.Length == 0) continue;

            ImGui.TextDisabled(def.DefaultCommand);

            _config.EnabledCommandAliases.TryGetValue(def.Key, out var enabledAliases);
            if (!_aliasInputs.ContainsKey(def.Key)) _aliasInputs[def.Key] = new();

            foreach (var alias in visibleAliases) {
                ImGui.Indent(16);

                bool enabled = enabledAliases != null && enabledAliases.Contains(alias, StringComparer.OrdinalIgnoreCase);
                if (ImGui.Checkbox($"##chk_{def.Key}_{alias}", ref enabled)) {
                    if (!_config.EnabledCommandAliases.ContainsKey(def.Key))
                        _config.EnabledCommandAliases[def.Key] = new();
                    if (enabled)
                        _config.EnabledCommandAliases[def.Key].Add(alias);
                    else
                        _config.EnabledCommandAliases[def.Key].Remove(alias);
                    SaveAndRefreshCommands();
                }

                ImGui.SameLine();

                if (!_aliasInputs[def.Key].TryGetValue(alias, out var aliasInput))
                    aliasInput = _aliasInputs[def.Key][alias] = GetEffectiveAliasName(def.Key, alias);

                string stored = GetEffectiveAliasName(def.Key, alias);
                bool inputDiffers = !aliasInput.Equals(stored, StringComparison.OrdinalIgnoreCase);
                bool isValid = aliasInput.StartsWith('/') && aliasInput.Length >= 2 && !aliasInput.Contains(' ');

                ImGui.SetNextItemWidth(120 * ImGuiHelpers.GlobalScale);
                if (ImGui.InputText($"##inp_{def.Key}_{alias}", ref aliasInput, 64))
                    _aliasInputs[def.Key][alias] = aliasInput;

                ImGui.SameLine();
                using (ImRaii.Disabled(!inputDiffers || !isValid)) {
                    if (ImGui.Button($"Apply##aliasApply_{def.Key}_{alias}")) {
                        if (!_config.CustomAliasNames.ContainsKey(def.Key))
                            _config.CustomAliasNames[def.Key] = new();
                        _config.CustomAliasNames[def.Key][alias] = aliasInput.Trim().ToLowerInvariant();
                        SaveAndRefreshCommands();
                    }
                }

                bool hasCustom = _config.CustomAliasNames.TryGetValue(def.Key, out var cn) && cn.ContainsKey(alias);
                ImGui.SameLine();
                using (ImRaii.Disabled(!hasCustom)) {
                    if (ImGui.Button($"Reset##aliasReset_{def.Key}_{alias}")) {
                        _config.CustomAliasNames.TryGetValue(def.Key, out var rn);
                        rn?.Remove(alias);
                        _aliasInputs[def.Key][alias] = alias;
                        SaveAndRefreshCommands();
                    }
                }

                ImGui.Unindent(16);
            }

            ImGui.Spacing();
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
