using System;
using System.Linq;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

internal class MacrosSettingsWidget : Widget {
    private string _globalDelayExclusionInput = string.Empty;
    private readonly ImUi.Dialog _dialog = new("##MacrosSettingsDialog");

    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly WindowManager _windows;

    public MacrosSettingsWidget(Configuration config, ConfigSync configSync, WindowManager windows) {
        _config = config;
        _configSync = configSync;
        _windows = windows;
    }

    public override void Draw() {
        using (ImUi.Card("General Macro Settings", FontAwesomeIcon.Scroll)) {
            var autoSaveMacro = _config.AutoSaveMacro;
            if (ImGui.Checkbox(Language.SettingsWindowAutoSaveMacro, ref autoSaveMacro)) {
                _config.AutoSaveMacro = autoSaveMacro;
                _configSync.Save();
            }
            ImUi.HelpMarker("Auto save macro on close editor");

            ImGui.Spacing();

            ImGui.Text("Global delay between actions");
            ImGui.SetNextItemWidth(150);
            var delayBetweenActions = _config.DelayBetweenActions;
            if (ImGui.InputDouble("##DelayBetrweenActions", ref delayBetweenActions, 0.1, 1, "%.2f", ImGuiInputTextFlags.AutoSelectAll)) {
                delayBetweenActions = Math.Clamp(Math.Round(delayBetweenActions, 2, MidpointRounding.AwayFromZero), 0, 60);
                _config.DelayBetweenActions = delayBetweenActions;
                _configSync.Save();
            }
            ImUi.HelpMarker("""
            Set 0 to disable
            Be careful when disabling global delay along with loops to avoid spamming server actions
            """);

            if (ImUi.Section("Global delay exclusions", defaultOpen: false)) {
                DrawGlobalDelayExclusions();
            }
        }

        ImGui.Spacing();
        ImGui.Spacing();

        DrawLoginMacroGroup();
    }

    private void DrawLoginMacroGroup() {
        using (ImUi.Card("Login Macro", FontAwesomeIcon.SignInAlt)) {
            var run = _config.RunLoginMacro;
            if (ImGui.Checkbox("Run macro on login", ref run)) {
                _config.RunLoginMacro = run;
                _configSync.Save();
            }
            ImUi.HelpMarker("""
            Runs on every client when its character logs in. Use it to set each client up: game settings profile, sound,
            window layout, render / vfx hacks, getting the leader...

            Use the template button for a starting point: command 1 is for the main client (the character you are
            logged in with now) and command 2 for the other clients (the "Alts" group).
            Lines starting with # are comments: some template lines are commented out until you create what they
            need (Game Settings Profiles, window layout).
            """);

            using var indent = ImRaii.PushIndent();
            var macro = _config.OnLoginMacro;

            if (ImUi.IconButton(FontAwesomeIcon.Edit, "##EditLoginMacro", "Edit login macro"))
                EditLoginMacro();

            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Magic, "##TemplateLoginMacro", "Create from template (main client + other clients)")) {
                if (macro.Commands.Count == 0)
                    ApplyLoginTemplate();
                else
                    _dialog.Confirm("Replace login macro?",
                        "The login macro already has commands. Replace them with the template?",
                        "Replace", ApplyLoginTemplate);
            }

            ImGui.SameLine();
            using (ImRaii.Disabled(macro.Commands.Count == 0)) {
                if (ImUi.IconButton(FontAwesomeIcon.Trash, "##ClearLoginMacro", $"Clear login macro. {Language.CtrlGuardProceedInstructionTooltip}") && ImGui.GetIO().KeyCtrl) {
                    _config.OnLoginMacro = new Macro { Name = Configuration.OnLoginMacroName };
                    _configSync.Save();
                }
            }
        }

        _dialog.Draw();
    }

    private void EditLoginMacro() {
        _windows.Get<MacroEditorWindow>().EditStandaloneMacro(_config.OnLoginMacro, saved => {
            _config.OnLoginMacro = saved;
            _configSync.Save();
        });
    }

    private void ApplyLoginTemplate() {
        var mainCid = DalamudApi.PlayerState.ContentId;
        if (mainCid == 0) {
            DalamudApi.ShowNotification("Log in with your main character to create the template", NotificationType.Warning, 5000);
            return;
        }

        _config.OnLoginMacro = LoginMacroTemplate.Create(_config, mainCid);
        _config.RunLoginMacro = true;
        _configSync.Save();

        // review it right away: some lines are commented out until the profiles / layout exist
        EditLoginMacro();
    }

    private void DrawGlobalDelayExclusions() {
        ImGui.SetNextItemWidth(180 * ImGuiHelpers.GlobalScale);
        ImGui.InputTextWithHint("##GlobalDelayExclusionInput", "Command name", ref _globalDelayExclusionInput, 64);
        ImUi.HelpMarker("Commands in this list skip the global delay");

        ImGui.SameLine();
        if (ImGui.Button("Add##GlobalDelayExclusion")) {
            var command = MacroHandler.NormalizeGlobalDelayCommand(_globalDelayExclusionInput);
            if (command.Length > 0 && !_config.GlobalDelayExcludedCommands.Contains(command, StringComparer.OrdinalIgnoreCase)) {
                _config.GlobalDelayExcludedCommands.Add(command.ToLowerInvariant());
                _globalDelayExclusionInput = string.Empty;
                _configSync.Save();
            }
        }

        var excludedCommands = _config.GlobalDelayExcludedCommands.ToList();
        if (excludedCommands.Count > 0) {
            ImGui.Spacing();

            float actionsColWidth = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.X;
            if (ImGui.BeginTable("##GlobalDelayExclusionsTable", 3,
                ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX |
                ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.BordersInnerV)) {

                ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed, 28 * ImGuiHelpers.GlobalScale);
                ImGui.TableSetupColumn("Command name", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn("", ImGuiTableColumnFlags.WidthFixed, actionsColWidth);
                ImGui.TableHeadersRow();

                for (int i = 0; i < excludedCommands.Count; i++) {
                    var command = excludedCommands[i];
                    ImGui.PushID(i);
                    ImGui.TableNextRow();

                    ImGui.TableNextColumn();
                    ImGui.Text($"{i + 1:00}");

                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(command);

                    ImGui.TableNextColumn();
                    if (ImUi.IconButton(FontAwesomeIcon.Trash, $"##RemoveExclusion_{i}", Language.CtrlGuardProceedInstructionTooltip)) {
                        if (ImGui.GetIO().KeyCtrl) {
                            _config.GlobalDelayExcludedCommands.Remove(command);
                            _configSync.Save();
                        }
                    }

                    ImGui.PopID();
                }
                ImGui.EndTable();
            }
        }
    }
}
