using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility;

using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

internal class MacroBatchEditorWindow : ThemedWindow {
    private readonly ConfigSync _configSync;
    private readonly MacroManager _macroManager;
    private string _findActionInput = string.Empty;
    private string _replaceActionInput = string.Empty;
    private bool _ignoreCaseAction = false;
    private int _affectedMacrosActions = 0;

    private string _findTagInput = string.Empty;
    private string _replaceTagInput = string.Empty;
    private bool _ignoreCaseTag = false;
    private int _affectedMacrosTags = 0;

    private string _removeTagInput = string.Empty;
    private bool _ignoreCaseTagRemove = false;
    private int _affectedMacrosTagRemove = 0;

    public MacroBatchEditorWindow(ConfigSync configSync, MacroManager macroManager) : base($"{Language.MacroBatchEditorTitle}###MacroBatchEditorWindow") {
        _configSync = configSync;
        _macroManager = macroManager;

        Size = ImGuiHelpers.ScaledVector2(350, 320);
        SizeCondition = ImGuiCond.FirstUseEver;
        // SizeCondition = ImGuiCond.Always;
        // Flags = ImGuiWindowFlags.NoResize;
    }

    public override void Draw() {
        DrawMacroActionBatchEditor();

        ImGui.Spacing();
        ImGui.Spacing();

        DrawMacroTagBatchEditor();
    }

    private void DrawMacroActionBatchEditor() {
        using (ImUi.GroupPanel("Macro Batch Action Editor")) {
            ImGui.Text("Replace in the selected macros actions");
            ImGui.SameLine();
            ImUi.HelpMarker("""
        Pay attention when replacing commands to avoid false positives.
        For example, replacing /target with /moptarget: it's better to include the slash in both the find and replace.
        Using just the word target caused it to be replaced in places where it shouldn't have been.
        """);

            ImGui.InputTextWithHint("##FindActionInput", "Find", ref _findActionInput, 255, ImGuiInputTextFlags.AutoSelectAll);
            ImGui.SameLine();
            ImGui.Checkbox($"Ignore Case##IgnoreCaseActionCheckbox", ref _ignoreCaseAction);

            ImGui.Spacing();
            ImGui.InputTextWithHint("##ReplaceActionInput", "Replace", ref _replaceActionInput, 255, ImGuiInputTextFlags.AutoSelectAll);

            ImGui.Spacing();
            ImGui.Spacing();

            if (ImGui.Button($"Replace Actions In All Selected Macros ({_macroManager.SelectedMacrosIndexes.Count})")) {
                if (_macroManager.SelectedMacrosIndexes.Count == 0) {
                    DalamudApi.ShowNotification($"Select at least one macro to replace", NotificationType.Warning, 5000);
                    return;
                }

                _affectedMacrosActions = _macroManager.ReplaceInSelectedMacrosActions(_findActionInput, _replaceActionInput, _ignoreCaseAction);
                _configSync.Save();
            }

            ImGui.Spacing();
            if (_affectedMacrosActions > 0) {
                ImGui.Text($"Affected Macros: {_affectedMacrosActions}");
            }

            ImGui.Spacing();
            ImGui.Spacing();
        }
    }

    private void DrawMacroTagBatchEditor() {
        using (ImUi.GroupPanel("Macro Batch Tag Editor")) {
            ImGui.Text("Replace in the selected macros tags");

            ImGui.InputTextWithHint("##FindTagInput", "Find", ref _findTagInput, 255, ImGuiInputTextFlags.AutoSelectAll);
            ImGui.SameLine();
            ImGui.Checkbox($"Ignore Case##IgnoreCaseTagCheckbox", ref _ignoreCaseTag);

            ImGui.Spacing();
            ImGui.InputTextWithHint("##ReplaceTagInput", "Replace", ref _replaceTagInput, 255, ImGuiInputTextFlags.AutoSelectAll);

            ImGui.Spacing();
            ImGui.Spacing();
            if (ImGui.Button($"Replace Tags In All Selected Macros ({_macroManager.SelectedMacrosIndexes.Count})")) {
                if (_macroManager.SelectedMacrosIndexes.Count == 0) {
                    DalamudApi.ShowNotification($"Select at least one macro to replace", NotificationType.Warning, 5000);
                    return;
                }

                _affectedMacrosTags = _macroManager.ReplaceInSelectedMacrosTags(_findTagInput, _replaceTagInput, _ignoreCaseTag);
                _configSync.Save();
            }

            ImGui.Spacing();
            if (_affectedMacrosTags > 0) {
                ImGui.Text($"Affected Macros: {_affectedMacrosTags}");
            }
            ImGui.Spacing();
            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();
            ImGui.Spacing();

            ImGui.InputTextWithHint("##RemoveTagInput", "Replace", ref _removeTagInput, 255, ImGuiInputTextFlags.AutoSelectAll);
            ImGui.SameLine();
            ImGui.Checkbox($"Ignore Case##IgnoreCaseTagRemoveCheckbox", ref _ignoreCaseTagRemove);

            ImGui.Spacing();
            ImGui.Spacing();
            if (ImGui.Button($"Delete Tag In All Selected Macros ({_macroManager.SelectedMacrosIndexes.Count})")) {
                if (_macroManager.SelectedMacrosIndexes.Count == 0) {
                    DalamudApi.ShowNotification($"Select at least one macro to remove tag", NotificationType.Warning, 5000);
                    return;
                }

                _affectedMacrosTagRemove = _macroManager.RemoveTagFromSelectedMacros(_removeTagInput, _ignoreCaseTagRemove);
                _configSync.Save();
            }

            ImGui.Spacing();
            if (_affectedMacrosTagRemove > 0) {
                ImGui.Text($"Affected Macros: {_affectedMacrosTagRemove}");
            }
        }
    }
}


