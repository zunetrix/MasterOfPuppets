using System;
using System.Collections.Generic;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Camera;
using MasterOfPuppets.Ipc;
using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

internal class MultiboxSettingsWidget : Widget {
    private float _cameraYOffset = GameCameraManager.MaxYOffset;
    private string _vfxPathInput = string.Empty;

    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly DisconnectRecoveryManager _disconnectRecoveryManager;
    private readonly GameCameraManager _gameCameraManager;
    private readonly GameRenderManager _gameRenderManager;
    private readonly GameVfxManager _gameVfxManager;
    private readonly IpcProvider _ipcProvider;
    private readonly WindowManager _windows;

    public MultiboxSettingsWidget(Configuration config, ConfigSync configSync, DisconnectRecoveryManager disconnectRecoveryManager, GameCameraManager gameCameraManager, GameRenderManager gameRenderManager, GameVfxManager gameVfxManager, IpcProvider ipcProvider, WindowManager windows) {
        _config = config;
        _configSync = configSync;
        _disconnectRecoveryManager = disconnectRecoveryManager;
        _gameCameraManager = gameCameraManager;
        _gameRenderManager = gameRenderManager;
        _gameVfxManager = gameVfxManager;
        _ipcProvider = ipcProvider;
        _windows = windows;
    }

    public override void Draw() {
        using (ImUi.Card("Multibox", FontAwesomeIcon.Clone)) {
            var multiboxEnabled = _config.MultiboxEnabled;
            if (ImGui.Checkbox("Enable Multibox (Remove client mutex on startup)", ref multiboxEnabled)) {
                _config.MultiboxEnabled = multiboxEnabled;
                _configSync.Save();
                MultiboxManager.RemoveMutexes();
            }
            ImUi.HelpMarker("Removes the FFXIV mutex to allow opening more than 2 game instances");
        }

        ImGui.Spacing();
        ImGui.Spacing();

        DrawDisconnectRecovery();

        ImGui.Spacing();
        ImGui.Spacing();

        using (ImUi.Card("Render Hack", FontAwesomeIcon.EyeSlash)) {
            bool enabled = _gameRenderManager.Enabled;
            if (ImGui.Checkbox("Render Hack", ref enabled)) {
                if (enabled) {
                    _gameRenderManager.SetDisableRendering(true);
                } else
                    _gameRenderManager.SetDisableRendering(false);
            }
            ImUi.HelpMarker("Disables game render, turns windows black to save GPU resources");
        }

        ImGui.Spacing();
        ImGui.Spacing();

        using (ImUi.Card("VFX", FontAwesomeIcon.Magic)) {
            bool vfxBlocked = _gameVfxManager.Enabled;
            using (ImRaii.Disabled(!_gameVfxManager.Available)) {
                if (ImGui.Checkbox("Block All VFX", ref vfxBlocked))
                    _gameVfxManager.SetBlocking(vfxBlocked);
            }
            ImUi.HelpMarker("Blocks every VFX (spells, abilities, environment effects) to save GPU resources (turns Block VFX List off)");

            bool listBlocked = _gameVfxManager.ListEnabled;
            using (ImRaii.Disabled(!_gameVfxManager.Available)) {
                if (ImGui.Checkbox("Block VFX List", ref listBlocked))
                    _gameVfxManager.SetListBlocking(listBlocked);
            }
            ImUi.HelpMarker("Blocks only the VFX paths in the list below (turns Block All VFX off). Entries ending in .avfx must match the full path, anything else blocks every path starting with it (e.g. vfx/common/eff/emt_played).");

            if (ImUi.Section("VFX Block List##VfxBlockList")) {
                DrawVfxBlockList();
            }
        }

        ImGui.Spacing();
        ImGui.Spacing();

        using (ImUi.Card("Cam Hack", FontAwesomeIcon.Video)) {
            bool enabled = _gameCameraManager.Enabled;
            if (ImGui.Checkbox("Cam Hack", ref enabled)) {
                if (enabled) {
                    _cameraYOffset = GameCameraManager.MaxYOffset;
                    _gameCameraManager.EnableCamHighHeight();
                } else
                    _gameCameraManager.Disable();
            }
            ImUi.HelpMarker("Sets game camera to a high altitude in order to save GPU resources");

            ImGui.Text($"Camera Height Offset: {_gameCameraManager.YOffset}");
            ImGui.SetNextItemWidth(150 * ImGuiHelpers.GlobalScale);
            if (ImGui.DragFloat("##CameraYOffset", ref _cameraYOffset, 1f, 0f, GameCameraManager.MaxYOffset, "%.0f")) {
                float YOffset = Math.Clamp(_cameraYOffset, 0f, GameCameraManager.MaxYOffset);
                _gameCameraManager.SetHeight(YOffset, true);
            }
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) {
                _cameraYOffset = 0;
                _gameCameraManager.SetHeight(0, false);
            }
            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Undo, "##ResetCameraOffsetBtn", "Reset")) {
                _cameraYOffset = GameCameraManager.MaxYOffset;
                _gameCameraManager.SetHeight(GameCameraManager.MaxYOffset, true);
            }
        }

        ImGui.Spacing();
        ImGui.Spacing();

        using (ImUi.Card("Game Window", FontAwesomeIcon.Desktop)) {
            var showCharacterNameInTitle = _config.ShowCharacterNameInWindowTitle;
            if (ImGui.Checkbox("Show Character Name In Title Bar", ref showCharacterNameInTitle)) {
                _config.ShowCharacterNameInWindowTitle = showCharacterNameInTitle;
                _configSync.Save();
                _ipcProvider.SetWindowTitle(showCharacterNameInTitle);
            }

            bool enabled = _config.AllowFreeGameWindowResize;
            if (ImGui.Checkbox("Allow Free Window Resize", ref enabled)) {
                _config.AllowFreeGameWindowResize = !_config.AllowFreeGameWindowResize;
                _configSync.Save();
                _ipcProvider.SetWindowResize(enabled);
            }
        }

        ImGui.Spacing();
        ImGui.Spacing();

        using (ImUi.Card("Auto Accept", FontAwesomeIcon.CheckDouble)) {
            var acceptParty = _config.AutoAcceptPartyInvite;
            if (ImGui.Checkbox("Auto-accept party invites", ref acceptParty)) {
                _config.AutoAcceptPartyInvite = acceptParty;
                _configSync.Save();
            }
            ImUi.HelpMarker("When enabled, dialogs for party invites are automatically confirmed. Per-character toggle available in Characters window.");
            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Users, "##ShowCharactersBtnParty", Language.ShowCharactersBtn))
                _windows.OpenPage(Pages.Characters);

            using (ImRaii.PushIndent()) {
                var onlyFromCharacters = _config.AutoAcceptPartyInviteOnlyFromCharacters;
                if (ImGui.Checkbox("Only from characters list##AutoAcceptPartyInviteOnlyFromCharacters", ref onlyFromCharacters)) {
                    _config.AutoAcceptPartyInviteOnlyFromCharacters = onlyFromCharacters;
                    _configSync.Save();
                }
                ImUi.HelpMarker("When enabled, party invites are accepted only if the inviter matches a character in the Characters window.");
            }

            ImGui.Spacing();
            var acceptTeleport = _config.AutoAcceptTeleport;
            if (ImGui.Checkbox("Auto-accept teleport requests", ref acceptTeleport)) {
                _config.AutoAcceptTeleport = acceptTeleport;
                _configSync.Save();
            }
            ImUi.HelpMarker("When enabled, dialogs for teleport requests are automatically confirmed. Per-character toggle available in Characters window.");
            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Users, "##ShowCharactersBtnTP", Language.ShowCharactersBtn))
                _windows.OpenPage(Pages.Characters);
        }

        DrawPreferredMountGroup();
    }

    private void DrawDisconnectRecovery() {
        using (ImUi.Card("Disconnect Recovery", FontAwesomeIcon.Plug)) {
            var hookAvailable = _disconnectRecoveryManager.IsAvailable;
            if (!hookAvailable)
                ImGui.TextColored(ImGuiColors.DalamudRed, "Lobby error hook unavailable: game function not found.");

            using (ImRaii.Disabled(!hookAvailable)) {
                var preventClose = _config.PreventClientCloseOnError;
                if (ImGui.Checkbox("Prevent client close on connection error", ref preventClose)) {
                    _config.PreventClientCloseOnError = preventClose;
                    _configSync.Save();
                }
                ImUi.HelpMarker("On a lobby/connection error the client returns to the title screen instead of closing.");

                using (ImRaii.Disabled(!_config.PreventClientCloseOnError)) {
                    var autoRelogin = _config.AutoReloginOnDisconnect;
                    if (ImGui.Checkbox("Auto-login after lobby connection error", ref autoRelogin)) {
                        _config.AutoReloginOnDisconnect = autoRelogin;
                        _configSync.Save();
                    }
                    ImUi.HelpMarker("After an intercepted lobby/connection error, runs the auto-login (characters with auto-login enabled).");
                }
            }

            var autoReloginGame = _config.AutoReloginOnGameDisconnect;
            if (ImGui.Checkbox("Auto-login after in-game disconnect", ref autoReloginGame)) {
                _config.AutoReloginOnGameDisconnect = autoReloginGame;
                _configSync.Save();
            }
            ImUi.HelpMarker("When the connection drops while in game (e.g. error 90002), runs the auto-login.");

            var anyRelogin = (hookAvailable && _config.PreventClientCloseOnError && _config.AutoReloginOnDisconnect)
                             || _config.AutoReloginOnGameDisconnect;
            using (ImRaii.Disabled(!anyRelogin)) {
                DrawIntSetting("Delay (seconds)", _config.ReloginDelaySeconds, 0, 3600, v => _config.ReloginDelaySeconds = v,
                    "Time to wait on the title screen before logging in.");
                DrawIntSetting("Random extra delay (seconds)", _config.ReloginRandomDelaySeconds, 0, 600, v => _config.ReloginRandomDelaySeconds = v,
                    "Random 0..N seconds added per client, so multiboxed clients do not hit the lobby at the same time.");
                DrawIntSetting("Max attempts", _config.ReloginMaxAttempts, 1, 100, v => _config.ReloginMaxAttempts = v,
                    "Login attempts before giving up.");
            }

            if (_disconnectRecoveryManager.IsActive) {
                if (ImGui.Button("Cancel pending relogin"))
                    _disconnectRecoveryManager.Cancel();
            }
        }
    }

    private void DrawIntSetting(string label, int value, int min, int max, Action<int> setter, string help) {
        ImGui.SetNextItemWidth(120 * ImGuiHelpers.GlobalScale);
        if (ImGui.InputInt(label, ref value))
            setter(Math.Clamp(value, min, max));
        if (ImGui.IsItemDeactivatedAfterEdit())
            _configSync.Save();
        ImUi.HelpMarker(help);
    }

    private void DrawVfxBlockList() {
        var vfx = _gameVfxManager;
        var paths = _config.BlockedVfxPaths;

        ImGui.SetNextItemWidth(300 * ImGuiHelpers.GlobalScale);
        var submit = ImGui.InputTextWithHint("##VfxPathInput", "full path (.avfx) or partial: vfx/common/eff/emt_", ref _vfxPathInput, 256, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.SameLine();
        if ((ImUi.IconButton(FontAwesomeIcon.Plus, "##AddVfxPath", "Add") || submit) && AddVfxPath(_vfxPathInput))
            _vfxPathInput = string.Empty;
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Music, "##AddPerformancePreset", "Add preset: Performance music notes"))
            AddVfxPaths(GameVfxManager.PerformanceNotesPreset);

        string? remove = null;
        using (var child = ImRaii.Child("##VfxBlockList", new(0, 120 * ImGuiHelpers.GlobalScale), true)) {
            if (child) {
                foreach (var path in paths) {
                    if (ImUi.IconButton(FontAwesomeIcon.Trash, $"##RemoveVfx{path}", "Remove"))
                        remove = path;
                    ImGui.SameLine();
                    ImGui.TextUnformatted(path);
                }
            }
        }
        if (remove != null) {
            paths.Remove(remove);
            SaveVfxList();
        }

        // recorder: lists the .avfx paths requested by the game so they can be added
        var recording = vfx.Recording;
        using (ImRaii.Disabled(!vfx.Available)) {
            if (ImGui.Checkbox("Record requested VFX##VfxRecord", ref recording))
                vfx.Recording = recording;
        }
        ImUi.HelpMarker("Logs the VFX paths loaded by the game (most recent first, each path once). Paths already covered by the list are hidden. Use the + button to add one to the list");
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Eraser, "##ClearRecentVfx", "Clear"))
            vfx.ClearRecentPaths();

        using (var child = ImRaii.Child("##VfxRecentList", new(0, 150 * ImGuiHelpers.GlobalScale), true)) {
            if (child) {
                string? add = null;
                foreach (var path in vfx.RecentPaths) {
                    if (ImUi.IconButton(FontAwesomeIcon.Plus, $"##AddRecentVfx{path}", "Add to list"))
                        add = path;
                    ImGui.SameLine();
                    ImGui.TextUnformatted(path);
                }
                if (add != null) AddVfxPath(add);
            }
        }
    }

    private bool AddVfxPath(string path) => AddVfxPaths([path]);

    /// <summary>Adds the paths missing from the list (existing entries are kept), saves and syncs once.</summary>
    private bool AddVfxPaths(IEnumerable<string> paths) {
        var added = false;
        foreach (var path in paths) {
            var normalized = GameVfxManager.NormalizePath(path);
            if (normalized.Length == 0 || _config.BlockedVfxPaths.Contains(normalized)) continue;
            _config.BlockedVfxPaths.Add(normalized);
            added = true;
        }
        if (added) SaveVfxList();
        return added;
    }

    private void SaveVfxList() {
        _gameVfxManager.RefreshBlockList();
        _configSync.Save();
    }

    private void DrawPreferredMountGroup() {
        using (ImUi.Card("Preferred Multi Rider Mount", FontAwesomeIcon.Horse)) {
            var preferredMultiRiderMountId = _config.PreferredMultiRiderMountId;

            using (ImRaii.PushIndent()) {
                ImGui.Text("Mount:");
                ImGui.SameLine();
                ImGui.SetNextItemWidth(150 * ImGuiHelpers.GlobalScale);
                string currentMount = _config.PreferredMultiRiderMountId == 0 ? "Select..." : MountHelper.GetExecutableAction(_config.PreferredMultiRiderMountId).ActionName;

                using (ImRaii.PushColor(ImGuiCol.Border, Style.Components.TooltipBorderColor, true))
                using (ImRaii.PushStyle(ImGuiStyleVar.PopupBorderSize, 1, true))
                using (ImRaii.PushFont(UiBuilder.DefaultFont)) {
                    if (ImGui.BeginCombo("##PreferredMultiRiderMountId", currentMount)) {
                        foreach (var multiRiderMount in MountHelper.GetAllowedMultiRiderMounts()) {
                            bool isSelected = _config.PreferredMultiRiderMountId == multiRiderMount.ActionId;
                            if (ImGui.Selectable(multiRiderMount.ActionName, isSelected)) {
                                _config.PreferredMultiRiderMountId = multiRiderMount.ActionId;
                                _configSync.Save();
                            }
                            if (isSelected) {
                                ImGui.SetItemDefaultFocus();
                            }
                        }
                        ImGui.EndCombo();
                    }
                }
            }

            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Undo, "##ResetMountId", "Reset")) {
                _config.PreferredMultiRiderMountId = 0;
                _configSync.Save();
            }
        }
    }
}
