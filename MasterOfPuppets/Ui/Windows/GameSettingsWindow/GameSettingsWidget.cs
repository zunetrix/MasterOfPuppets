using System;
using System.Collections.Generic;
using System.Linq;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ImGuiNotification;

using MasterOfPuppets.Ipc;

namespace MasterOfPuppets;

internal partial class GameSettingsWidget : Widget {
    private const int CurrentRefreshMs = 1000;

    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly GameSettingsDebugLog _gameSettingsDebugLog;
    private readonly IpcProvider _ipcProvider;
    private readonly WindowManager _windows;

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
    private bool _keysViewOnlyDifferences;

    // Profile Config Keys tab state
    private string _profileKeySearchFilter = string.Empty;
    private bool _showOnlyEnabledProfileKeys;

    // Broadcast tab state
    private SettingsDisplayObjectLimitType _objectQuantityType;

    // "Edit in game": the profile being edited and the settings the game had before it was applied
    private GameSettingsProfile? _editing;
    private GameSettingsProfile? _editBackup;

    // the game's current values, read at most once per CurrentRefreshMs
    private Dictionary<string, (GameSettingsSource Source, string Value)> _current = new();
    private long _currentReadAt = long.MinValue;

    public GameSettingsWidget(Configuration config, ConfigSync configSync, GameSettingsDebugLog gameSettingsDebugLog,
        IpcProvider ipcProvider, WindowManager windows) {
        _config = config;
        _configSync = configSync;
        _gameSettingsDebugLog = gameSettingsDebugLog;
        _ipcProvider = ipcProvider;
        _windows = windows;
    }

    public override void OnShow() {
        _objectQuantityType = GameSettingsManager.GetDisplayObjectLimit();
        _currentReadAt = long.MinValue;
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

    private Dictionary<string, (GameSettingsSource Source, string Value)> CurrentValues() {
        var now = Environment.TickCount64;
        if (now - _currentReadAt >= CurrentRefreshMs) {
            _current = GameSettingsManager.ReadCurrentSettings().Values();
            _currentReadAt = now;
        }
        return _current;
    }

    private void RefreshCurrentSoon() => _currentReadAt = long.MinValue;

    /// <summary>Selected keys the game has but the profile does not store: applying it leaves them as they are.</summary>
    private List<string> MissingKeys(GameSettingsProfile profile) {
        var stored = profile.Values();
        return GameSettingsManager.GetAllGameSettingsKeys()
            .Where(k => _config.GameSettingsProfileKeys.Contains(k) && !stored.ContainsKey(k))
            .ToList();
    }

    // Edit in game

    private bool IsEditing => _editing != null;

    private void StartEdit(GameSettingsProfile profile) {
        if (IsEditing) return;
        _editBackup = GameSettingsManager.CreateProfile(string.Empty, _config.GameSettingsProfileKeys);
        _editing = profile;
        GameSettingsManager.ApplyProfile(profile, _config.GameSettingsProfileKeys);
        GameSettingsManager.OpenConfigWindow(GameSettingsSource.System);
        _selectedProfileIdx = _config.GameSettingsProfiles.IndexOf(profile);
        _keysViewOnlyDifferences = false;
        RefreshCurrentSoon();
    }

    /// <param name="restore">Put back the settings the game had before the edit started.</param>
    private void SaveEdit(bool restore) {
        if (_editing == null) return;
        var index = _config.GameSettingsProfiles.IndexOf(_editing);
        if (index >= 0) {
            _config.GameSettingsProfiles[index] = GameSettingsManager.CreateProfile(_editing.Name, _config.GameSettingsProfileKeys);
            _configSync.Save();
            DalamudApi.ShowNotification($"Game settings profile \"{_editing.Name}\" saved", NotificationType.Success, 5000);
        }
        if (restore && _editBackup != null)
            GameSettingsManager.ApplyProfile(_editBackup, _config.GameSettingsProfileKeys);
        EndEdit();
    }

    private void CancelEdit() {
        if (_editBackup != null)
            GameSettingsManager.ApplyProfile(_editBackup, _config.GameSettingsProfileKeys);
        EndEdit();
    }

    private void EndEdit() {
        _editing = null;
        _editBackup = null;
        RefreshCurrentSoon();
    }

    // Login macro

    private void EditLoginMacro() {
        _windows.Get<MacroEditorWindow>().EditStandaloneMacro(_config.OnLoginMacro, saved => {
            _config.OnLoginMacro = saved;
            _configSync.Save();
        });
    }

    private void UseOnLogin(GameSettingsProfile profile, int commandIndex) {
        var macro = _config.OnLoginMacro;
        if (commandIndex < 0 || commandIndex >= macro.Commands.Count) return;
        if (LoginMacroProfiles.Use(macro.Commands[commandIndex], profile.Name)) {
            _configSync.Save();
            DalamudApi.ShowNotification(
                $"Login macro command {commandIndex + 1} now applies \"{profile.Name}\"" +
                (_config.RunLoginMacro ? string.Empty : ". The login macro is off: turn on \"Run on login\" to use it"),
                _config.RunLoginMacro ? NotificationType.Success : NotificationType.Warning, 6000);
        }
    }

    private void CreateLoginMacroFromTemplate() {
        var mainCid = DalamudApi.PlayerState.ContentId;
        if (mainCid == 0) {
            DalamudApi.ShowNotification("Log in with your main character to create the template", NotificationType.Warning, 5000);
            return;
        }
        _config.OnLoginMacro = LoginMacroTemplate.Create(_config, mainCid);
        _config.RunLoginMacro = true;
        _configSync.Save();
    }

    private string LoginCommandLabel(int index) {
        var command = _config.OnLoginMacro.Commands[index];
        var who = AssignmentEditor.Short(command.Cids, command.GroupIds, _config.Characters, "nobody");
        var profile = LoginMacroProfiles.ActiveProfile(command);
        return profile == null
            ? $"Command {index + 1} ({who})"
            : $"Command {index + 1} ({who}), now \"{profile}\"";
    }

    private void CommitProfileRename(int i) {
        if (_renamingProfileIdx != i) return;
        var trimmed = _renameProfileBuffer.Trim();
        if (!string.IsNullOrEmpty(trimmed) &&
            !_config.GameSettingsProfiles.Exists(p =>
                p.Name.Equals(trimmed, StringComparison.OrdinalIgnoreCase))) {
            var profile = _config.GameSettingsProfiles[i];
            // keep the login macro pointing at the profile
            foreach (var index in LoginMacroProfiles.CommandsUsing(_config.OnLoginMacro, profile.Name))
                LoginMacroProfiles.Use(_config.OnLoginMacro.Commands[index], trimmed);
            profile.Name = trimmed;
        }
        _renamingProfileIdx = -1;
        _configSync.Save();
    }
}
