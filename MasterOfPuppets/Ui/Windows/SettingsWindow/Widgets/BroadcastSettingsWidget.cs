using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

internal class BroadcastSettingsWidget : Widget {
    private string _characterName = string.Empty;

    // keyboard filter popup
    private const string KbFilterPopupId = "Key Filter##KbFilter";

    private readonly ChatWatcher _chatWatcher;
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly KeyboardBroadcastManager _keyboardBroadcastManager;
    private readonly WindowManager _windows;

    public BroadcastSettingsWidget(ChatWatcher chatWatcher, Configuration config, ConfigSync configSync, KeyboardBroadcastManager keyboardBroadcastManager, WindowManager windows) {
        _chatWatcher = chatWatcher;
        _config = config;
        _configSync = configSync;
        _keyboardBroadcastManager = keyboardBroadcastManager;
        _windows = windows;
    }

    public override void Draw() {
        using (ImUi.Card("Keyboard Broadcast", FontAwesomeIcon.Keyboard)) {
            var kbEnabled = _config.KeyboardBroadcastEnabled;
            if (ImGui.Checkbox("Enabled for all clients", ref kbEnabled)) {
                _config.KeyboardBroadcastEnabled = kbEnabled;
                _configSync.Save();
                if (!kbEnabled) _keyboardBroadcastManager.IsReceiving = false;
            }
            ImUi.HelpMarker("Global feature toggle synced to all clients. When disabled, no client receives key broadcasts.");

            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Users, $"##ShowCharactersBtn", Language.ShowCharactersBtn)) {
                _windows.OpenPage(Pages.Characters);
            }

            bool isCapturing = _keyboardBroadcastManager.IsCapturing;
            if (ImGui.Checkbox("Broadcast my keyboard input", ref isCapturing))
                _keyboardBroadcastManager.ToggleBroadcast();
            ImUi.HelpMarker("When enabled, key presses on this client are broadcast to all other clients (master mode).");

            ImGui.SameLine();
            var filteredCount = _config.KeyboardBroadcastIgnoredKeys.Count;
            if (ImGui.Button(filteredCount > 0 ? $"Key Filter ({filteredCount})##KbFilterBtn" : "Key Filter##KbFilterBtn"))
                ImGui.OpenPopup(KbFilterPopupId);
            ImUi.ToolTip("Keys that are not broadcast to the other clients");

            DrawKeyboardFilterPopup();
        }

        ImGui.Spacing();
        ImGui.Spacing();

        using (ImUi.Card("Chat Sync", FontAwesomeIcon.Comments)) {
            var useChatSync = _config.UseChatSync;
            if (ImGui.Checkbox(Language.SettingsWindowUseChatSync, ref useChatSync)) {
                _config.UseChatSync = useChatSync;
                _configSync.Save();
            }
            ImUi.HelpMarker("""
                Enable chat synchronization to run actions across multiple devices.
                This turns on the chat watcher for the moprun and mopstop commands.
                Set the same macro on both devices and trigger it via chat(party / linkshell etc).
                You can define which chats are listened to and limit yourself to responding only to commands from certain senders

                Chat commands
                    moprun number
                    moprun macro_name
                    moprun "macro name with spaces"
                    mopformation "formation name"
                    mopstop

                Formation chat sync uses the chat sender as the default live anchor.
                Use the default anchor argument to use point 1's assigned character instead.
                All clients need the same formation and the anchor character must be visible.
                """);

            ImGui.Spacing();
            ImGui.Spacing();

            var useChatCommandSenderWhitelist = _config.UseChatCommandSenderWhitelist;
            if (ImGui.Checkbox(Language.SettingsWindowUseChatCommandSenderWhitelist, ref useChatCommandSenderWhitelist)) {
                _config.UseChatCommandSenderWhitelist = useChatCommandSenderWhitelist;
                _configSync.Save();
            }

            ImGui.Spacing();
            ImGui.Spacing();

            var selectedPrefix = _config.DefaultChatSyncPrefix;
            ImGui.Text(Language.SettingsWindowDefaultChatSyncPrefix);
            using (var combo = ImRaii.Combo("##DefaultChatPrefix", selectedPrefix)) {
                if (combo) {
                    foreach (var chatType in _chatWatcher.AllowedChatTypes) {
                        string prefix = chatType.ToChatPrefix();

                        bool isSelected = selectedPrefix == prefix;
                        if (ImGui.Selectable(prefix, isSelected)) {
                            _config.DefaultChatSyncPrefix = prefix;
                            _configSync.Save();
                        }
                    }
                }
            }
            ImUi.HelpMarker("Default chat prefix used when running macros from the list");

            ImGui.Spacing();
            ImGui.Spacing();

            ImGui.Separator();

            ImGui.Spacing();
            ImGui.Spacing();

            if (ImUi.Section("Allowed Chats", defaultOpen: false)) {

                var allChatTypes = _chatWatcher.AllowedChatTypes.ToList();
                using (var table = ImRaii.Table("##AllowedChatsGrid", 4, ImGuiTableFlags.None)) {
                    if (table) {
                        for (int i = 0; i < allChatTypes.Count; i++) {
                            var chatType = allChatTypes[i];
                            if (i % 4 == 0) {
                                ImGui.TableNextRow();
                            }
                            ImGui.TableNextColumn();

                            bool isEnabled = _config.ListenedChatTypes.Contains(chatType);
                            if (ImGui.Checkbox($"{chatType}##ChatType_{chatType}", ref isEnabled)) {
                                if (isEnabled) {
                                    _config.ListenedChatTypes.Add(chatType);
                                } else {
                                    _config.ListenedChatTypes.Remove(chatType);
                                }
                                _configSync.Save();
                            }
                        }
                    }
                }
            }

            ImGui.Spacing();
            ImGui.Spacing();

            if (ImUi.Section("Allowed Chat Command Senders", defaultOpen: false)) {
                using var indent = ImRaii.PushIndent();
                ImGui.Text("Sender Name");
                ImGui.InputTextWithHint("##CommandSenderNameInput", "Sender name", ref _characterName, 255, ImGuiInputTextFlags.AutoSelectAll);

                ImGui.SameLine();
                ImGuiHelpers.ScaledDummy(0, 20);
                ImGui.SameLine();

                if (ImUi.IconButton(FontAwesomeIcon.Crosshairs, $"##AddSenderNameFromTarget", "Add From Target")) {
                    _characterName = GameTargetManager.GetTargetName();
                }

                ImGui.SameLine();
                ImGuiHelpers.ScaledDummy(0, 20);
                ImGui.SameLine();

                if (ImGui.Button($"Add##AddCommandSenderBtn")) {
                    if (string.IsNullOrEmpty(_characterName.Trim())) return;

                    _config.ChatCommandSenderWhitelist.AddUnique(_characterName.Trim());
                    _characterName = string.Empty;
                    _configSync.Save();
                }

                ImGui.Spacing();
                ImGui.Spacing();

                ImGui.Text("Chat Command Sender Whitelist");
                using (var table = ImRaii.Table("##ChatCommandSenderWhitelistTable", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX | ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.BordersInnerV)) {
                    if (table) {
                        ImGui.TableSetupColumn("Sender Name", ImGuiTableColumnFlags.WidthStretch);
                        ImGui.TableSetupColumn("", ImGuiTableColumnFlags.WidthFixed, ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.X);
                        ImGui.TableHeadersRow();

                        foreach (var senderName in _config.ChatCommandSenderWhitelist.ToList()) {
                            using var id = ImRaii.PushId($"Sender_{senderName}");
                            ImGui.TableNextRow();
                            ImGui.TableNextColumn();
                            ImGui.AlignTextToFramePadding();
                            ImGui.Text(senderName);

                            ImGui.TableNextColumn();
                            if (ImUi.GuardIconButton(FontAwesomeIcon.Trash, "##RemoveSender")) {
                                _config.ChatCommandSenderWhitelist.Remove(senderName);
                                _configSync.Save();
                            }
                        }
                    }
                }
            }
        }
    }

    private void DrawKeyboardFilterPopup() {
        ImGui.SetNextWindowSize(ImGuiHelpers.ScaledVector2(760, 0), ImGuiCond.Appearing);
        using var popUp = ImUi.Popup(KbFilterPopupId, ImGuiWindowFlags.AlwaysAutoResize);
        if (!popUp) return;

        var ignoredKeys = _config.KeyboardBroadcastIgnoredKeys;

        ImGui.TextDisabled("Click a key to toggle it. Red keys are not broadcast to the other clients.");
        ImGui.Spacing();

        var clicked = ImUi.Keyboard("KbFilter",
            key => ignoredKeys.Contains(key.Vk)
                ? new KeyboardKeyLook(Tone: ImUiTone.Danger, Tooltip: $"{key.Label}: not broadcast (click to broadcast it)")
                : new KeyboardKeyLook(Tooltip: $"{key.Label}: broadcast (click to filter it)"),
            keyUnit: 36f, keyHeight: 26f);
        if (clicked != 0) {
            if (!ignoredKeys.Remove(clicked))
                ignoredKeys.Add(clicked);
            _configSync.Save();
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        if (ignoredKeys.Count == 0) {
            ImGui.TextDisabled("Every key is broadcast.");
        } else {
            var names = string.Join(", ", ignoredKeys.OrderBy(vk => vk).Select(KeyboardLayouts.LabelOf));
            ImGui.TextWrapped($"Not broadcast ({ignoredKeys.Count}): {names}");
        }

        ImGui.Spacing();
        using (ImRaii.Disabled(ignoredKeys.Count == 0)) {
            if (ImGui.Button("Clear All##KbClearAll")) {
                ignoredKeys.Clear();
                _configSync.Save();
            }
        }
        ImGui.SameLine();
        if (ImGui.Button("Close##KbClose")) ImGui.CloseCurrentPopup();
    }
}
