using System;
using System.Collections.Generic;

using Dalamud.Game.Config;

namespace MasterOfPuppets;

/// <summary>Records the game settings that change while debug mode is on (game settings window, debug tab).</summary>
internal sealed class GameSettingsDebugLog : IDisposable {
    private int _debugEntryCounter = 0;
    public bool IsDebugEnabled { get; private set; }
    public readonly List<GameSettingsChangeEntry> DebugLog = new();

    public void ClearDebugLog() {
        DebugLog.Clear();
        _debugEntryCounter = 0;
    }

    public void Dispose() {
        DisableDebug();
    }

    public void EnableDebug() {
        if (IsDebugEnabled) return;
        IsDebugEnabled = true;
        DalamudApi.GameConfig.UiConfigChanged += OnUiConfigChanged;
        DalamudApi.GameConfig.UiControlChanged += OnUiControlChanged;
        DalamudApi.GameConfig.SystemChanged += OnSystemConfigChange;
    }

    public void DisableDebug() {
        if (!IsDebugEnabled) return;
        IsDebugEnabled = false;
        DalamudApi.GameConfig.UiConfigChanged -= OnUiConfigChanged;
        DalamudApi.GameConfig.UiControlChanged -= OnUiControlChanged;
        DalamudApi.GameConfig.SystemChanged -= OnSystemConfigChange;
    }

    private void OnUiConfigChanged(object? sender, ConfigChangeEvent e) {
        var optionName = e.Option.ToString();
        DalamudApi.PluginLog.Warning($"UiConfigChanged: {optionName}");

        string newValue = "?";

        try {
            newValue = DalamudApi.GameConfig.UiConfig.GetUInt(optionName).ToString();
            DalamudApi.PluginLog.Warning($"(UiConfig UInt) {optionName} = {newValue}");
        } catch {
            try {
                newValue = DalamudApi.GameConfig.UiConfig.GetFloat(optionName).ToString("F4");
                DalamudApi.PluginLog.Warning($"(UiConfig Float) {optionName} = {newValue}");
            } catch {
                try {
                    newValue = DalamudApi.GameConfig.UiConfig.GetString(optionName);
                    DalamudApi.PluginLog.Warning($"(UiConfig String) {optionName} = {newValue}");
                } catch { }
            }
        }

        DebugLog.Add(new GameSettingsChangeEntry(++_debugEntryCounter, "UiConfig", optionName, newValue));
    }

    private void OnUiControlChanged(object? sender, ConfigChangeEvent e) {
        var optionName = e.Option.ToString();
        DalamudApi.PluginLog.Warning($"UiControlChanged: {optionName}");

        string newValue = "?";

        try {
            newValue = DalamudApi.GameConfig.UiControl.GetUInt(optionName).ToString();
            DalamudApi.PluginLog.Warning($"(UiControl UInt) {optionName} = {newValue}");
        } catch {
            try {
                newValue = newValue = DalamudApi.GameConfig.UiControl.GetFloat(optionName).ToString("F4");
                DalamudApi.PluginLog.Warning($"(UiControl Float) {optionName} = {newValue}");
            } catch {
                try {
                    newValue = newValue = DalamudApi.GameConfig.UiControl.GetString(optionName);
                    DalamudApi.PluginLog.Warning($"(UiControl String) {optionName} = {newValue}");
                } catch { }
            }
        }

        DebugLog.Add(new GameSettingsChangeEntry(++_debugEntryCounter, "UiControl", optionName, newValue));
    }

    private void OnSystemConfigChange(object? sender, ConfigChangeEvent e) {
        var optionName = e.Option.ToString();
        DalamudApi.PluginLog.Warning($"SystemChanged: {optionName}");

        string newValue = "?";

        try {
            newValue = DalamudApi.GameConfig.System.GetUInt(optionName).ToString();
            DalamudApi.PluginLog.Warning($"(System UInt) {optionName} = {newValue}");
        } catch {
            try {
                newValue = newValue = DalamudApi.GameConfig.System.GetFloat(optionName).ToString("F4");
                DalamudApi.PluginLog.Warning($"(System Float) {optionName} = {newValue}");
            } catch {
                try {
                    newValue = newValue = DalamudApi.GameConfig.System.GetString(optionName);
                    DalamudApi.PluginLog.Warning($"(System String) {optionName} = {newValue}");
                } catch { }
            }
        }

        DebugLog.Add(new GameSettingsChangeEntry(++_debugEntryCounter, "System", optionName, newValue));
    }
}
