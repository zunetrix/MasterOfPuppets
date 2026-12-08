using System;
using System.Linq;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

internal partial class MacrosWidget : Widget {
    /// <summary>One row: list actions on the left, execution controls (queue, stops) on the right.</summary>
    private void DrawMacroToolbar() {
        using var color = ImRaii.PushColor(ImGuiCol.Border, Style.Components.TooltipBorderColor);
        using var style = ImRaii.PushStyle(ImGuiStyleVar.PopupBorderSize, 1);

        if (ImUi.IconButtonStyled(FontAwesomeIcon.Plus, ImUiTone.Success, "##MacroToolbarAdd", Language.AddMacroBtn))
            Windows.Get<MacroEditorWindow>().AddNewMacro();

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.FileImport, "##MacroToolbarImportClipboard", Language.ImportMacroBtn))
            ImportMacroFromClipboard();

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.ExchangeAlt, "##MacroToolbarImportExport", "Import / Export / Backups"))
            Windows.Toggle<MacroImportExportWindow>();

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.FilePen, "##MacroToolbarBatchEditor", $"{Language.MacroBatchEditorTitle} (selected macros)"))
            Windows.Toggle<MacroBatchEditorWindow>();

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.FileArchive, "##MacroToolbarBackup", $"{Language.MacroBackup} now (restore in Import / Export)"))
            _macroManager.BackupMacros();

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.EllipsisH, "##MacroToolbarMore", "More"))
            ImGui.OpenPopup("##MacroListMore");
        DrawMoreMenu();

        // right side: execution. Measured with the real icon button widths (icons are wider than a frame
        // height) and the space left on this line, so the last button is not clipped.
        float spacing = ImGui.GetStyle().ItemSpacing.X;
        float rightWidth = ImUi.GetIconButtonWidth(FontAwesomeIcon.List)
                           + ImUi.GetIconButtonWidth(FontAwesomeIcon.Ban)
                           + ImUi.GetIconButtonWidth(FontAwesomeIcon.Stop)
                           + spacing * 2;
        ImGui.SameLine();
        ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX(), ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - rightWidth));

        if (ImUi.IconButton(FontAwesomeIcon.List, "##ShowMacroQueueBtn", Language.ShowMacroQueueBtn))
            Windows.Toggle<MacroQueueWindow>();

        ImGui.SameLine();
        if (ImUi.IconButtonStyled(FontAwesomeIcon.Ban, ImUiTone.Danger, "##StopMovementBtn", Language.StopMovementBtn)) {
            _movementControl.StopAll();
            DalamudApi.ShowNotification("Movement stopped", NotificationType.Info, 3000);
        }

        ImGui.SameLine();
        if (ImUi.IconButtonStyled(FontAwesomeIcon.Stop, ImUiTone.Danger, "##StopMacroExecutionBtn", $"{Language.StopMacroExecutionBtn} (all clients)")) {
            _ipcProvider.StopMacroExecution();
            DalamudApi.ShowNotification("Macro execution queue stopped", NotificationType.Info, 3000);
        }

        ImGui.Spacing();
    }

    private void DrawMoreMenu() {
        using var popup = ImRaii.Popup("##MacroListMore");
        if (!popup) return;

        var selectedCount = _macroManager.SelectedCount;
        if (ImGui.MenuItem($"Move selected to top ({selectedCount})", false, selectedCount > 0)) {
            _macroManager.MoveSelectedMacrosToTop();
            _configSync.Save();
        }
        ImGui.Separator();
        if (ImGui.MenuItem($"Delete selected ({selectedCount})...", false, selectedCount > 0))
            ConfirmDeleteSelected();
    }

    private void ConfirmDeleteSelected() {
        var selected = _macroManager.GetSelectedMacros();
        if (selected.Count == 0) return;

        var names = string.Join("\n", selected.Take(10).Select(m => $"  {m.Name}")) +
                    (selected.Count > 10 ? $"\n  ... and {selected.Count - 10} more" : string.Empty);
        _dialog.Confirm($"Delete {selected.Count} macro(s)",
            $"{names}\n\nA backup is made first.",
            "Delete", () => {
                if (!_macroManager.BackupMacros(notify: false)) {
                    DalamudApi.ShowNotification("Delete cancelled: the backup failed", NotificationType.Error, 6000);
                    return;
                }
                var deleted = _macroManager.DeleteSelectedMacros();
                _configSync.Save();
                DalamudApi.ShowNotification($"{deleted} macro(s) deleted (backup made)", NotificationType.Info, 5000);
            }, ImUiTone.Danger);
    }
}
