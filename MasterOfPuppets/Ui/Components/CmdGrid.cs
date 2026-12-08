using System;
using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

/// <summary>Titled grid of command buttons (Commands / Teleport pages).</summary>
public static class CmdGrid {
    /// <param name="CtrlGuard">When true the click only runs while Ctrl is held (destructive commands).</param>
    public record Entry(FontAwesomeIcon Icon, string Label, string Tooltip, Vector4 IconColor, Action OnClick, bool CtrlGuard = false);

    /// <summary>One "label [On] [Off]" row: two independent broadcast commands, never a state toggle.</summary>
    public record ToggleEntry(FontAwesomeIcon Icon, string Label, string OnTooltip, string OffTooltip, Action OnEnable, Action OnDisable);

    /// <summary>
    /// Optional collapse state for <see cref="Section"/>: titles in the set are closed.
    /// The set is fetched on each use since config sync replaces the instance.
    /// </summary>
    public record CollapseState(Func<ISet<string>> GetCollapsed, Action OnChanged);

    private static float BtnMinWidth => 154f * ImGuiHelpers.GlobalScale;

    /// <summary>Column count and button width that fit the current content width.</summary>
    public static (int Cols, float BtnWidth) Layout(int maxCols = int.MaxValue) {
        float availW = ImGui.GetContentRegionAvail().X;
        int cols = Math.Clamp((int)(availW / BtnMinWidth), 1, Math.Max(1, maxCols));
        float btnW = (availW - (cols - 1) * ImGui.GetStyle().ItemSpacing.X) / cols;
        return (cols, btnW);
    }

    public static void Section(string title, int cols, float btnW, Entry[] entries, CollapseState? collapse = null) {
        if (!Header(title, collapse)) return;
        Grid($"##grid_{title}", cols, btnW, entries);
    }

    /// <summary>Untitled grid of command buttons.</summary>
    public static void Grid(string id, int cols, float btnW, Entry[] entries) {
        using var table = ImRaii.Table(id, cols);
        if (!table) return;

        for (int i = 0; i < cols; i++)
            ImGui.TableSetupColumn($"##c{i}{id}", ImGuiTableColumnFlags.WidthFixed, btnW);

        for (int i = 0; i < entries.Length; i++) {
            if (i % cols == 0) ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(i % cols);

            var entry = entries[i];
            // CTRL-guarded entries look disabled until CTRL is held (like ImUi.GuardButton)
            var locked = entry.CtrlGuard && !ImUi.IsGuardHeld();
            var tooltip = locked ? $"{entry.Tooltip}\n{ImUi.GuardHint(ImUiGuardKey.Ctrl)}" : entry.Tooltip;
            bool clicked;
            using (ImRaii.Disabled(locked))
                clicked = ImUi.DrawCmdButton(entry.Icon, entry.Label, tooltip, entry.IconColor, btnW);
            if (clicked && !locked)
                entry.OnClick();
        }
    }

    /// <summary>
    /// Section of "icon label [On] [Off]" rows stacked one below the other, buttons aligned after the longest label.
    /// Both buttons always broadcast their command, whatever the local state.
    /// </summary>
    public static void ToggleSection(string title, ToggleEntry[] entries, CollapseState? collapse = null) {
        if (!Header(title, collapse)) return;

        float smallBtnW = 46f * ImGuiHelpers.GlobalScale;
        float gap = 16f * ImGuiHelpers.GlobalScale;

        float iconColW = 0f;
        using (ImRaii.PushFont(UiBuilder.IconFont)) {
            foreach (var entry in entries)
                iconColW = Math.Max(iconColW, ImGui.CalcTextSize(entry.Icon.ToIconString()).X);
        }
        float labelColW = 0f;
        foreach (var entry in entries)
            labelColW = Math.Max(labelColW, ImGui.CalcTextSize(entry.Label).X);

        float spacing = ImGui.GetStyle().ItemSpacing.X;

        for (int i = 0; i < entries.Length; i++) {
            var entry = entries[i];
            using var id = ImRaii.PushId($"{title}_{i}");
            float rowStartX = ImGui.GetCursorPosX();

            ImGui.AlignTextToFramePadding();
            using (ImRaii.PushFont(UiBuilder.IconFont))
                ImGui.TextDisabled(entry.Icon.ToIconString());
            ImGui.SameLine();
            ImGui.SetCursorPosX(rowStartX + iconColW + spacing);
            ImGui.Text(entry.Label);

            ImGui.SameLine();
            ImGui.SetCursorPosX(rowStartX + iconColW + spacing + labelColW + gap);
            using (ImUi.PushCmdButtonColors()) {
                using (ImRaii.PushColor(ImGuiCol.Text, ThemeManager.ReadableIconColor(Style.Components.ButtonSuccessNormal))) {
                    if (ImGui.Button("On", new Vector2(smallBtnW, 0)))
                        entry.OnEnable();
                }
                ImUi.ToolTip(entry.OnTooltip);

                ImGui.SameLine();
                using (ImRaii.PushColor(ImGuiCol.Text, ThemeManager.ReadableIconColor(Style.Components.ButtonDangerNormal))) {
                    if (ImGui.Button("Off", new Vector2(smallBtnW, 0)))
                        entry.OnDisable();
                }
                ImUi.ToolTip(entry.OffTooltip);
            }
        }
    }

    /// <summary>Draws the section title; with <paramref name="collapse"/> it is clickable. Returns whether the body is shown.</summary>
    private static bool Header(string title, CollapseState? collapse) {
        var collapsed = collapse?.GetCollapsed();
        bool open = collapsed == null || !collapsed.Contains(title);

        using (ImRaii.Group()) {
            ImGui.SetWindowFontScale(0.82f);
            if (collapse != null) {
                using (ImRaii.PushFont(UiBuilder.IconFont))
                    ImGui.TextDisabled((open ? FontAwesomeIcon.ChevronDown : FontAwesomeIcon.ChevronRight).ToIconString());
                ImGui.SameLine();
            }
            ImGui.Text(title);
            ImGui.SetWindowFontScale(1.00f);
        }

        if (collapse != null && collapsed != null) {
            if (ImGui.IsItemHovered())
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (ImGui.IsItemClicked()) {
                if (open) collapsed.Add(title);
                else collapsed.Remove(title);
                collapse.OnChanged();
                open = !open;
            }
        }

        if (open) ImGui.Spacing();
        return open;
    }
}
