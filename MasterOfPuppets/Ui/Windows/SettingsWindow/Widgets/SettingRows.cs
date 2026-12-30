using System;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace MasterOfPuppets;

/// <summary>Setting rows the shared <see cref="ImUi"/> ones do not cover.</summary>
internal static class SettingRows {
    /// <summary>
    /// Row for a combo with its own drawing: the reset button sits left of the field while <paramref name="canReset"/>,
    /// as in the number rows, and the width of the next item is already set.
    /// </summary>
    public static ImUi.SettingRowScope Resettable(string label, bool canReset, Action reset, string? help = null) {
        var fieldWidth = ImUi.SettingControlWidth;
        var resetWidth = ImUi.GetIconButtonWidth(FontAwesomeIcon.Undo) + ImGui.GetStyle().ItemInnerSpacing.X;
        var row = ImUi.SettingRow(label, help, fieldWidth + resetWidth);

        var start = ImGui.GetCursorScreenPos();
        if (canReset && ImUi.IconButton(FontAwesomeIcon.Undo, "##reset", ImUi.SettingResetTooltip()))
            reset();

        start.X += resetWidth;
        ImGui.SetCursorScreenPos(start);
        ImGui.SetNextItemWidth(fieldWidth);
        return row;
    }
}
