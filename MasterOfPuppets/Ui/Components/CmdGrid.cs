using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Util.ImGuiExt;

namespace MasterOfPuppets;

/// <summary>Titled grid of command buttons (Commands / Teleport pages).</summary>
public static class CmdGrid {
    public record Entry(FontAwesomeIcon Icon, string Label, string Tooltip, Vector4 IconColor, Action OnClick);

    private static float BtnMinWidth => 154f * ImGuiHelpers.GlobalScale;

    /// <summary>Column count and button width that fit the current content width.</summary>
    public static (int Cols, float BtnWidth) Layout() {
        float availW = ImGui.GetContentRegionAvail().X;
        int cols = Math.Max(1, (int)(availW / BtnMinWidth));
        float btnW = (availW - (cols - 1) * ImGui.GetStyle().ItemSpacing.X) / cols;
        return (cols, btnW);
    }

    public static void Section(string title, int cols, float btnW, Entry[] entries) {
        ImGui.SetWindowFontScale(0.82f);
        ImGui.Text(title);
        ImGui.SetWindowFontScale(1.00f);
        ImGui.Spacing();

        using var table = ImRaii.Table($"##grid_{title}", cols);
        if (!table) return;

        for (int i = 0; i < cols; i++)
            ImGui.TableSetupColumn($"##c{i}_{title}", ImGuiTableColumnFlags.WidthFixed, btnW);

        for (int i = 0; i < entries.Length; i++) {
            if (i % cols == 0) ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(i % cols);

            var entry = entries[i];
            if (ImGuiUtil.DrawCmdButton(entry.Icon, entry.Label, entry.Tooltip, entry.IconColor, btnW))
                entry.OnClick();
        }
    }
}
