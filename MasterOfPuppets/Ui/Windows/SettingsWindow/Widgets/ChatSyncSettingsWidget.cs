using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;

using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

internal class ChatSyncSettingsWidget : Widget {
    private string _characterName = string.Empty;

    private readonly ChatWatcher _chatWatcher;
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;

    public ChatSyncSettingsWidget(ChatWatcher chatWatcher, Configuration config, ConfigSync configSync) {
        _chatWatcher = chatWatcher;
        _config = config;
        _configSync = configSync;
    }

    public override void Draw() {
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
        if (ImGui.BeginCombo("##DefaultChatPrefix", selectedPrefix)) {
            foreach (var chatType in _chatWatcher.AllowedChatTypes) {
                string prefix = chatType.ToChatPrefix();

                bool isSelected = selectedPrefix == prefix;
                if (ImGui.Selectable(prefix, isSelected)) {
                    _config.DefaultChatSyncPrefix = prefix;
                    _configSync.Save();
                }
            }

            ImGui.EndCombo();
        }
        ImUi.HelpMarker("Default chat prefix used when running macros from the list");

        ImGui.Spacing();
        ImGui.Spacing();

        ImGui.Separator();

        ImGui.Spacing();
        ImGui.Spacing();

        if (ImGui.CollapsingHeader("Allowed Chats")) {
            ImGui.Indent();
            if (ImGui.BeginCombo("##ListenedChatTypesSelectList", "Select Chat to Listen")) {
                foreach (var chatType in _chatWatcher.AllowedChatTypes.Except(_config.ListenedChatTypes)) {
                    if (ImGui.Selectable($"{chatType}", false)) {
                        _config.ListenedChatTypes.Add(chatType);
                        _configSync.Save();
                    }
                }
                ImGui.EndCombo();
            }

            ImGui.Spacing();
            ImGui.Spacing();

            ImGui.Text("Listened Chats");
            if (ImGui.BeginListBox("##ListenedChatTypes", new Vector2(-1, 100))) {
                foreach (var chatType in _config.ListenedChatTypes.ToList()) {
                    var displayName = $"{chatType}";
                    if (ImGui.Selectable(displayName, false)) {
                        if (ImGui.GetIO().KeyCtrl) {
                            _config.ListenedChatTypes.Remove(chatType);
                            _configSync.Save();
                        }
                    }
                    ImUi.ToolTip(Language.CtrlGuardProceedInstructionTooltip);
                }
                ImGui.EndListBox();
            }

            ImGui.Unindent();
        }

        ImGui.Spacing();
        ImGui.Spacing();

        if (ImGui.CollapsingHeader($"Allowed Chat Command Senders")) {
            ImGui.Indent();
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
            if (ImGui.BeginListBox("##ChatCommandSenderWhitelist", new Vector2(-1, 100))) {
                foreach (var senderName in _config.ChatCommandSenderWhitelist.ToList()) {
                    if (ImGui.Selectable(senderName, false)) {
                        if (ImGui.GetIO().KeyCtrl) {
                            _config.ChatCommandSenderWhitelist.Remove(senderName);
                            _configSync.Save();
                        }
                    }
                    ImUi.ToolTip(Language.CtrlGuardProceedInstructionTooltip);
                }
                ImGui.EndListBox();
            }
            ImGui.Unindent();
        }
    }
}
