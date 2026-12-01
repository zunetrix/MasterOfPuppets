using System;
using System.Linq;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Resources;
using MasterOfPuppets.Util.ImGuiExt;

namespace MasterOfPuppets;

public class MacrosSettingsWidget : Widget {
    private string _globalDelayExclusionInput = string.Empty;
    private readonly ImGuiModalDialog _dialog = new("##MacrosSettingsDialog");

    private Plugin Plugin { get; }

    internal MacrosSettingsWidget(Plugin plugin) {
        Plugin = plugin;
    }

    public override void Draw() {
        using (ImGuiGroupPanel.BeginGroupPanel("General Macro Settings")) {
            var autoSaveMacro = Plugin.Config.AutoSaveMacro;
            if (ImGui.Checkbox(Language.SettingsWindowAutoSaveMacro, ref autoSaveMacro)) {
                Plugin.Config.AutoSaveMacro = autoSaveMacro;
                Plugin.IpcProvider.SyncConfiguration();
            }
            ImGuiUtil.HelpMarker("Auto save macro on close editor");

            ImGui.Spacing();

            ImGui.Text("Global delay between actions");
            ImGui.SetNextItemWidth(150);
            var delayBetweenActions = Plugin.Config.DelayBetweenActions;
            if (ImGui.InputDouble("##DelayBetrweenActions", ref delayBetweenActions, 0.1, 1, "%.2f", ImGuiInputTextFlags.AutoSelectAll)) {
                delayBetweenActions = Math.Clamp(Math.Round(delayBetweenActions, 2, MidpointRounding.AwayFromZero), 0, 60);
                Plugin.Config.DelayBetweenActions = delayBetweenActions;
                Plugin.IpcProvider.SyncConfiguration();
            }
            ImGuiUtil.HelpMarker("""
            Set 0 to disable
            Be careful when disabling global delay along with loops to avoid spamming server actions
            """);

            if (ImGui.CollapsingHeader("Global delay exclusions")) {
                DrawGlobalDelayExclusions(Plugin);
            }
        }

        ImGui.Spacing();
        ImGui.Spacing();

        DrawLoginMacroGroup(Plugin);
    }

    private void DrawLoginMacroGroup(Plugin Plugin) {
        using (ImGuiGroupPanel.BeginGroupPanel("Login Macro")) {
            var run = Plugin.Config.RunLoginMacro;
            if (ImGui.Checkbox("Run macro on login", ref run)) {
                Plugin.Config.RunLoginMacro = run;
                Plugin.IpcProvider.SyncConfiguration();
            }
            ImGuiUtil.HelpMarker("""
            Runs on every client when its character logs in. Use it to set each client up: game settings profile, sound,
            window layout, render / vfx hacks, getting the leader...

            Use the template button for a starting point: command 1 is for the main client (the character you are
            logged in with now) and command 2 for the other clients (the "Alts" group).
            Lines starting with # are comments: some template lines are commented out until you create what they
            need (Game Settings Profiles, window layout).
            """);

            using var indent = ImRaii.PushIndent();
            var macro = Plugin.Config.OnLoginMacro;

            if (ImGuiUtil.IconButton(FontAwesomeIcon.Edit, "##EditLoginMacro", "Edit login macro"))
                EditLoginMacro();

            ImGui.SameLine();
            if (ImGuiUtil.IconButton(FontAwesomeIcon.Magic, "##TemplateLoginMacro", "Create from template (main client + other clients)")) {
                if (macro.Commands.Count == 0)
                    ApplyLoginTemplate();
                else
                    _dialog.Show("Replace login macro?",
                        "The login macro already has commands. Replace them with the template?",
                        ("Replace", ApplyLoginTemplate),
                        ("Cancel", () => { }));
            }

            ImGui.SameLine();
            using (ImRaii.Disabled(macro.Commands.Count == 0)) {
                if (ImGuiUtil.IconButton(FontAwesomeIcon.Trash, "##ClearLoginMacro", $"Clear login macro. {Language.CtrlGuardProceedInstructionTooltip}") && ImGui.GetIO().KeyCtrl) {
                    Plugin.Config.OnLoginMacro = new Macro { Name = Configuration.OnLoginMacroName };
                    Plugin.IpcProvider.SyncConfiguration();
                }
            }
        }

        _dialog.Draw();
    }

    private void EditLoginMacro() {
        Plugin.Windows.Get<MacroEditorWindow>().EditStandaloneMacro(Plugin.Config.OnLoginMacro, saved => {
            Plugin.Config.OnLoginMacro = saved;
            Plugin.IpcProvider.SyncConfiguration();
        });
    }

    private void ApplyLoginTemplate() {
        var mainCid = DalamudApi.PlayerState.ContentId;
        if (mainCid == 0) {
            DalamudApi.ShowNotification("Log in with your main character to create the template", NotificationType.Warning, 5000);
            return;
        }

        Plugin.Config.OnLoginMacro = LoginMacroTemplate.Create(Plugin.Config, mainCid);
        Plugin.Config.RunLoginMacro = true;
        Plugin.IpcProvider.SyncConfiguration();

        // review it right away: some lines are commented out until the profiles / layout exist
        EditLoginMacro();
    }

    private void DrawGlobalDelayExclusions(Plugin Plugin) {
        ImGui.SetNextItemWidth(180 * ImGuiHelpers.GlobalScale);
        ImGui.InputTextWithHint("##GlobalDelayExclusionInput", "Command name", ref _globalDelayExclusionInput, 64);
        ImGuiUtil.HelpMarker("Commands in this list skip the global delay");

        ImGui.SameLine();
        if (ImGui.Button("Add##GlobalDelayExclusion")) {
            var command = MacroHandler.NormalizeGlobalDelayCommand(_globalDelayExclusionInput);
            if (command.Length > 0 && !Plugin.Config.GlobalDelayExcludedCommands.Contains(command, StringComparer.OrdinalIgnoreCase)) {
                Plugin.Config.GlobalDelayExcludedCommands.Add(command.ToLowerInvariant());
                _globalDelayExclusionInput = string.Empty;
                Plugin.IpcProvider.SyncConfiguration();
            }
        }

        var excludedCommands = Plugin.Config.GlobalDelayExcludedCommands.ToList();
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
                    if (ImGuiUtil.IconButton(FontAwesomeIcon.Trash, $"##RemoveExclusion_{i}", Language.CtrlGuardProceedInstructionTooltip)) {
                        if (ImGui.GetIO().KeyCtrl) {
                            Plugin.Config.GlobalDelayExcludedCommands.Remove(command);
                            Plugin.IpcProvider.SyncConfiguration();
                        }
                    }

                    ImGui.PopID();
                }
                ImGui.EndTable();
            }
        }
    }
}
