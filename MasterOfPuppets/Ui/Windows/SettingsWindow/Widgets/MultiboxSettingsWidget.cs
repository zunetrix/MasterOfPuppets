using System;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Ipc;
using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

internal class MultiboxSettingsWidget : Widget {
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly DisconnectRecoveryManager _disconnectRecoveryManager;
    private readonly IpcProvider _ipcProvider;
    private readonly WindowManager _windows;
    private readonly PerformanceUiManager _performanceUi;

    public MultiboxSettingsWidget(Configuration config, ConfigSync configSync, DisconnectRecoveryManager disconnectRecoveryManager, IpcProvider ipcProvider, WindowManager windows, PerformanceUiManager performanceUi) {
        _config = config;
        _configSync = configSync;
        _disconnectRecoveryManager = disconnectRecoveryManager;
        _ipcProvider = ipcProvider;
        _windows = windows;
        _performanceUi = performanceUi;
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

        ImGui.Spacing();
        ImGui.Spacing();

        DrawInstrumentPerformance();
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

    private void DrawPreferredMountGroup() {
        using (ImUi.Card("Preferred Multi Rider Mount", FontAwesomeIcon.Horse)) {
            var preferredMultiRiderMountId = _config.PreferredMultiRiderMountId;

            using (ImRaii.PushIndent()) {
                ImGui.Text("Mount:");
                ImGui.SameLine();
                ImGui.SetNextItemWidth(150 * ImGuiHelpers.GlobalScale);
                string currentMount = _config.PreferredMultiRiderMountId == 0 ? "Select..." : MountHelper.GetExecutableAction(_config.PreferredMultiRiderMountId).ActionName;

                using (ImUi.PushPopupBorder())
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

    private void DrawInstrumentPerformance() {
        using var card = ImUi.Card("Performance", FontAwesomeIcon.Music);

        // not saved: the config file is shared by every client
        ImUi.TextMuted("This client only, not saved");

        using (ImRaii.Disabled(!_performanceUi.ChatMenuAvailable)) {
            var chatMenu = _config.PerformanceChatMenu;
            if (ImGui.Checkbox("Allow chat context menus", ref chatMenu))
                _config.PerformanceChatMenu = chatMenu;
        }
        ImUi.HelpMarker("Right-click a name in the chat while performing, for example to send a tell.");

        using (ImRaii.Disabled(!_performanceUi.TargetAvailable)) {
            var target = _config.PerformanceTarget;
            if (ImGui.Checkbox("Allow changing target", ref target))
                _config.PerformanceTarget = target;
        }
        ImUi.HelpMarker("Select characters while performing.");

        var nameplates = _config.PerformanceNameplates;
        if (ImGui.Checkbox("Show nameplates", ref nameplates))
            _config.PerformanceNameplates = nameplates;
        ImUi.HelpMarker("Keeps the nameplates visible while performing.");
    }
}
