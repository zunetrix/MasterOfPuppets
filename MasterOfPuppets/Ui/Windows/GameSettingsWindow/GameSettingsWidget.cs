using System;

using Dalamud.Bindings.ImGui;

using MasterOfPuppets.Ipc;

namespace MasterOfPuppets;

internal partial class GameSettingsWidget : Widget {
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly GameSettingsDebugLog _gameSettingsDebugLog;
    private readonly IpcProvider _ipcProvider;

    // Split panel state
    private float _leftPanelWidth;
    private float _rightPanelWidth;

    // Profile list state
    private int _selectedProfileIdx = -1;
    private string _newProfileName = string.Empty;
    private string _profileSearchFilter = string.Empty;
    private int _renamingProfileIdx = -1;
    private string _renameProfileBuffer = string.Empty;
    private bool _renamingProfileFocusPending;

    // Right panel (keys view) state
    private string _keysViewSearchFilter = string.Empty;

    // Profile Config Keys tab state
    private string _profileKeySearchFilter = string.Empty;
    private bool _showOnlyEnabledProfileKeys;

    // Broadcast tab state
    private SettingsDisplayObjectLimitType _objectQuantityType;

    public GameSettingsWidget(Configuration config, ConfigSync configSync, GameSettingsDebugLog gameSettingsDebugLog, IpcProvider ipcProvider) {
        _config = config;
        _configSync = configSync;
        _gameSettingsDebugLog = gameSettingsDebugLog;
        _ipcProvider = ipcProvider;
    }

    public override void OnShow() {
        _objectQuantityType = GameSettingsManager.GetDisplayObjectLimit();
        base.OnShow();
    }

    public override void Draw() {
        if (ImGui.BeginTabBar("##GscTabs")) {
            if (ImGui.BeginTabItem("Game Settings Profiles##GscProfiles")) {
                DrawProfilesTab();
                ImGui.EndTabItem();
            }
            if (ImGui.BeginTabItem("Profile Settings Keys##GscProfileKeys")) {
                DrawProfileConfigKeysTab();
                ImGui.EndTabItem();
            }
            if (ImGui.BeginTabItem("Settings Broadcast##GscBroadcast")) {
                DrawBroadcastTab();
                ImGui.EndTabItem();
            }
            if (ImGui.BeginTabItem("Settings Debug##GscDebug")) {
                DrawDebugTab();
                ImGui.EndTabItem();
            }
            ImGui.EndTabBar();
        }
    }

    private void CommitProfileRename(int i) {
        if (_renamingProfileIdx != i) return;
        var trimmed = _renameProfileBuffer.Trim();
        if (!string.IsNullOrEmpty(trimmed) &&
            !_config.GameSettingsProfiles.Exists(p =>
                p.Name.Equals(trimmed, StringComparison.OrdinalIgnoreCase))) {
            _config.GameSettingsProfiles[i].Name = trimmed;
        }
        _renamingProfileIdx = -1;
        _configSync.Save();
    }
}
