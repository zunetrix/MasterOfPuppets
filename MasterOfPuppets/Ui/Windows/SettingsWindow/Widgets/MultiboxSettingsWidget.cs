using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Colors;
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
            if (ImUi.SettingToggle("Enable Multibox (Remove client mutex on startup)", ref multiboxEnabled,
                    "Removes the FFXIV mutex to allow opening more than 2 game instances")) {
                _config.MultiboxEnabled = multiboxEnabled;
                _configSync.Save();
                MultiboxManager.RemoveMutexes();
            }
        }

        ImGui.Spacing();
        ImGui.Spacing();

        DrawDisconnectRecovery();

        ImGui.Spacing();
        ImGui.Spacing();

        using (ImUi.Card("Game Window", FontAwesomeIcon.Desktop)) {
            var showCharacterName = _config.ShowCharacterNameInWindowTitle;
            if (ImUi.SettingToggle("Show Character Name In Title Bar", ref showCharacterName)) {
                _config.ShowCharacterNameInWindowTitle = showCharacterName;
                _configSync.Save();
                _ipcProvider.SetWindowTitle(showCharacterName);
            }

            var freeResize = _config.AllowFreeGameWindowResize;
            if (ImUi.SettingToggle("Allow Free Window Resize", ref freeResize)) {
                _config.AllowFreeGameWindowResize = freeResize;
                _configSync.Save();
                _ipcProvider.SetWindowResize(freeResize);
            }
        }

        ImGui.Spacing();
        ImGui.Spacing();

        using (ImUi.Card("Auto Accept", FontAwesomeIcon.CheckDouble)) {
            var characters = new ImUiSettingAction(FontAwesomeIcon.Users, Language.ShowCharactersBtn, () => _windows.OpenPage(Pages.Characters));

            var acceptParty = _config.AutoAcceptPartyInvite;
            if (ImUi.SettingToggle("Auto-accept party invites", ref acceptParty,
                    "When enabled, dialogs for party invites are automatically confirmed. Per-character toggle available in Characters window.",
                    action: characters)) {
                _config.AutoAcceptPartyInvite = acceptParty;
                _configSync.Save();
            }

            using (ImUi.SettingDependents(acceptParty)) {
                var onlyFromCharacters = _config.AutoAcceptPartyInviteOnlyFromCharacters;
                if (ImUi.SettingToggle("Only from characters list##AutoAcceptPartyInviteOnlyFromCharacters", ref onlyFromCharacters,
                        "When enabled, party invites are accepted only if the inviter matches a character in the Characters window.")) {
                    _config.AutoAcceptPartyInviteOnlyFromCharacters = onlyFromCharacters;
                    _configSync.Save();
                }
            }

            var acceptTeleport = _config.AutoAcceptTeleport;
            if (ImUi.SettingToggle("Auto-accept teleport requests", ref acceptTeleport,
                    "When enabled, dialogs for teleport requests are automatically confirmed. Per-character toggle available in Characters window.",
                    action: characters)) {
                _config.AutoAcceptTeleport = acceptTeleport;
                _configSync.Save();
            }
        }

        ImGui.Spacing();
        ImGui.Spacing();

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
                if (ImUi.SettingToggle("Prevent client close on connection error", ref preventClose,
                        "On a lobby/connection error the client returns to the title screen instead of closing.")) {
                    _config.PreventClientCloseOnError = preventClose;
                    _configSync.Save();
                }

                using (ImUi.SettingDependents(preventClose)) {
                    var autoRelogin = _config.AutoReloginOnDisconnect;
                    if (ImUi.SettingToggle("Auto-login after lobby connection error", ref autoRelogin,
                            "After an intercepted lobby/connection error, runs the auto-login (characters with auto-login enabled).")) {
                        _config.AutoReloginOnDisconnect = autoRelogin;
                        _configSync.Save();
                    }
                }
            }

            var autoReloginGame = _config.AutoReloginOnGameDisconnect;
            if (ImUi.SettingToggle("Auto-login after in-game disconnect", ref autoReloginGame,
                    "When the connection drops while in game (e.g. error 90002), runs the auto-login.")) {
                _config.AutoReloginOnGameDisconnect = autoReloginGame;
                _configSync.Save();
            }

            var anyRelogin = (hookAvailable && _config.PreventClientCloseOnError && _config.AutoReloginOnDisconnect)
                             || _config.AutoReloginOnGameDisconnect;
            using (ImRaii.Disabled(!anyRelogin)) {
                var reloginDelaySeconds = _config.ReloginDelaySeconds;
                if (ImUi.SettingInt("Delay (seconds)", ref reloginDelaySeconds, 0, 3600, 5, help: "Time to wait on the title screen before logging in.")) {
                    _config.ReloginDelaySeconds = reloginDelaySeconds;
                    _configSync.Save();
                }

                var reloginRandomDelaySeconds = _config.ReloginRandomDelaySeconds;
                if (ImUi.SettingInt("Random extra delay (seconds)", ref reloginRandomDelaySeconds, 0, 600, 10, help: "Random 0..N seconds added per client, so multiboxed clients do not hit the lobby at the same time.")) {
                    _config.ReloginRandomDelaySeconds = reloginRandomDelaySeconds;
                    _configSync.Save();
                }

                var reloginMaxAttempts = _config.ReloginMaxAttempts;
                if (ImUi.SettingInt("Max attempts", ref reloginMaxAttempts, 1, 100, 3, help: "Login attempts before giving up.")) {
                    _config.ReloginMaxAttempts = reloginMaxAttempts;
                    _configSync.Save();
                }
            }

            if (_disconnectRecoveryManager.IsActive) {
                if (ImGui.Button("Cancel pending relogin"))
                    _disconnectRecoveryManager.Cancel();
            }
        }
    }

    private void DrawPreferredMountGroup() {
        using (ImUi.Card("Preferred Multi Rider Mount", FontAwesomeIcon.Horse)) {
            var mountId = _config.PreferredMultiRiderMountId;
            string currentMount = mountId == 0 ? "Select..." : MountHelper.GetExecutableAction(mountId).ActionName;

            using (SettingRows.Resettable("Mount", mountId != 0, () => SetPreferredMount(0)))
            using (ImUi.PushPopupBorder())
            using (ImRaii.PushFont(UiBuilder.DefaultFont)) {
                if (ImGui.BeginCombo("##PreferredMultiRiderMountId", currentMount)) {
                    foreach (var multiRiderMount in MountHelper.GetAllowedMultiRiderMounts()) {
                        bool isSelected = mountId == multiRiderMount.ActionId;
                        if (ImGui.Selectable(multiRiderMount.ActionName, isSelected))
                            SetPreferredMount(multiRiderMount.ActionId);
                        if (isSelected) {
                            ImGui.SetItemDefaultFocus();
                        }
                    }
                    ImGui.EndCombo();
                }
            }
        }
    }

    private void SetPreferredMount(uint mountId) {
        _config.PreferredMultiRiderMountId = mountId;
        _configSync.Save();
    }

    private void DrawInstrumentPerformance() {
        using var card = ImUi.Card("Performance", FontAwesomeIcon.Music);

        // not saved: the config file is shared by every client
        ImUi.TextMuted("This client only, not saved");

        using (ImRaii.Disabled(!_performanceUi.ChatMenuAvailable)) {
            var chatMenu = _config.PerformanceChatMenu;
            if (ImUi.SettingToggle("Allow chat context menus", ref chatMenu, "Right-click a name in the chat while performing, for example to send a tell."))
                _config.PerformanceChatMenu = chatMenu;
        }

        using (ImRaii.Disabled(!_performanceUi.TargetAvailable)) {
            var target = _config.PerformanceTarget;
            if (ImUi.SettingToggle("Allow changing target", ref target, "Select characters while performing."))
                _config.PerformanceTarget = target;
        }

        var nameplates = _config.PerformanceNameplates;
        if (ImUi.SettingToggle("Show nameplates", ref nameplates, "Keeps the nameplates visible while performing."))
            _config.PerformanceNameplates = nameplates;
    }
}
