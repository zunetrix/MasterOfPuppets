using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

internal partial class MacrosWidget : Widget {
    private void DrawMacroToolbar() {
        using var color = ImRaii.PushColor(ImGuiCol.Border, Style.Components.TooltipBorderColor);
        using var style = ImRaii.PushStyle(ImGuiStyleVar.PopupBorderSize, 1);

        if (ImUi.IconButton(FontAwesomeIcon.Plus, "##MacroToolbarAdd", Language.AddMacroBtn)) {
            Windows.Get<MacroEditorWindow>().AddNewMacro();
        }

        ImGui.SameLine();
        using (ImRaii.PushColor(ImGuiCol.Button, Style.Components.ButtonDangerNormal)
            .Push(ImGuiCol.ButtonHovered, Style.Components.ButtonDangerHovered)
            .Push(ImGuiCol.ButtonActive, Style.Components.ButtonDangerActive)) {
            if (ImUi.IconButton(FontAwesomeIcon.Trash, "##MacroToolbarDeleteSelected", Language.DeleteSelectedMacrosBtn)) {
                if (ImGui.GetIO().KeyCtrl) {
                    _macroManager.DeleteSelectedMacros();
                    _configSync.Save();
                }
            }
        }
        ImUi.ToolTip(Language.CtrlGuardProceedInstructionTooltip);

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.ExchangeAlt, "##MacroToolbarImportExport", "Import / Export Macros")) {
            Windows.Toggle<MacroImportExportWindow>();
        }

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.FileImport, "##MacroToolbarImportClipboard", Language.ImportMacroBtn)) {
            ImportMacroFromClipboard();
        }

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.FilePen, "##MacroToolbarBatchEditor", Language.MacroBatchEditorTitle)) {
            Windows.Toggle<MacroBatchEditorWindow>();
        }

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.FileArchive, "##MacroToolbarBackup", Language.MacroBackup)) {
            _macroManager.BackupMacros();
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
    }
}
