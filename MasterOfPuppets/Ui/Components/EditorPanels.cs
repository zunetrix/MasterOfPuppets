using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace MasterOfPuppets;

/// <summary>Widths and collapsed state of an editor's side panels (this client's layout).</summary>
public sealed class EditorPanelLayout {
    public float ListWidth { get; set; } = 220f;
    public bool ListCollapsed { get; set; }
    public float DetailsWidth { get; set; } = 320f;
    public bool DetailsCollapsed { get; set; }
}

/// <summary>
/// Editor layout shared by the formation and window layout editors: [list] | [center] | [details]. Both side panels
/// resize with a splitter and collapse to a narrow strip; the state lives in an <see cref="EditorPanelLayout"/>.
/// </summary>
internal static class EditorPanels {
    private const float MinListWidth = 150f, MinDetailsWidth = 260f, MinCenterWidth = 200f;

    private static float Scale => ImGuiHelpers.GlobalScale;

    /// <summary>Width of a collapsed panel: one icon button plus the window padding.</summary>
    public static float CollapsedStripWidth => ImGui.GetFrameHeight() * 1.4f + ImGui.GetStyle().WindowPadding.X * 2;

    /// <param name="save">Called when a splitter is released (once per drag).</param>
    public static void Draw(string id, EditorPanelLayout layout, Action save,
        Action list, Action listStrip, Action center, Action details, Action detailsStrip) {
        var avail = ImGui.GetContentRegionAvail();
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var splitterWidth = 6f * Scale;

        var leftCollapsed = layout.ListCollapsed;
        var rightCollapsed = layout.DetailsCollapsed;
        var leftWidth = leftCollapsed ? CollapsedStripWidth : layout.ListWidth * Scale;
        var rightWidth = rightCollapsed ? CollapsedStripWidth : layout.DetailsWidth * Scale;

        // keep room for the center on a narrow window: shrink the side panels, not below their minimum
        var fixedParts = (leftCollapsed ? 0 : splitterWidth + spacing) + (rightCollapsed ? 0 : splitterWidth + spacing) + spacing * 2;
        var overflow = leftWidth + rightWidth + MinCenterWidth * Scale + fixedParts - avail.X;
        if (overflow > 0 && !rightCollapsed) {
            var cut = MathF.Max(0, MathF.Min(overflow, rightWidth - MinDetailsWidth * Scale));
            rightWidth -= cut;
            overflow -= cut;
        }
        if (overflow > 0 && !leftCollapsed)
            leftWidth -= MathF.Max(0, MathF.Min(overflow, leftWidth - MinListWidth * Scale));

        using (ImRaii.Child($"##{id}List", new Vector2(leftWidth, 0), true)) {
            if (leftCollapsed) listStrip();
            else list();
        }

        ImGui.SameLine();
        if (!leftCollapsed) {
            if (Splitter($"##{id}ListSplitter", splitterWidth, ImGui.GetIO().MouseDelta.X, save, out var delta))
                layout.ListWidth = MathF.Max(MinListWidth, leftWidth / Scale + delta / Scale);
            ImGui.SameLine();
        }

        var centerWidth = ImGui.GetContentRegionAvail().X - rightWidth - (rightCollapsed ? 0 : splitterWidth + spacing) - spacing;
        using (ImRaii.Child($"##{id}Center", new Vector2(MathF.Max(1, centerWidth), 0), true)) {
            center();
        }

        ImGui.SameLine();
        if (!rightCollapsed) {
            if (Splitter($"##{id}DetailsSplitter", splitterWidth, -ImGui.GetIO().MouseDelta.X, save, out var delta))
                layout.DetailsWidth = MathF.Max(MinDetailsWidth, rightWidth / Scale + delta / Scale);
            ImGui.SameLine();
        }

        using (ImRaii.Child($"##{id}Details", new Vector2(rightWidth, 0), true)) {
            if (rightCollapsed) detailsStrip();
            else details();
        }
    }

    /// <summary>Title of the list panel with its collapse button. True when collapsed this frame.</summary>
    public static bool ListHeader(string title, EditorPanelLayout layout, Action save) {
        if (!Header(title, FontAwesomeIcon.ChevronLeft, $"##Collapse{title}", "Hide this panel")) return false;
        layout.ListCollapsed = true;
        save();
        return true;
    }

    /// <summary>Title of the details panel with its collapse button. True when collapsed this frame.</summary>
    public static bool DetailsHeader(string title, EditorPanelLayout layout, Action save) {
        if (!Header(title, FontAwesomeIcon.ChevronRight, $"##Collapse{title}", "Hide this panel")) return false;
        layout.DetailsCollapsed = true;
        save();
        return true;
    }

    /// <summary>The expand button on top of a collapsed list.</summary>
    public static void ListExpandButton(string id, EditorPanelLayout layout, Action save) {
        if (!ImUi.IconButton(FontAwesomeIcon.ChevronRight, $"##Expand{id}", "Show this panel")) return;
        layout.ListCollapsed = false;
        save();
    }

    /// <summary>The expand button on top of collapsed details.</summary>
    public static void DetailsExpandButton(string id, EditorPanelLayout layout, Action save) {
        if (!ImUi.IconButton(FontAwesomeIcon.ChevronLeft, $"##Expand{id}", "Show this panel")) return;
        layout.DetailsCollapsed = false;
        save();
    }

    /// <summary>Muted upper-case title with a button aligned to the right of the panel.</summary>
    public static bool Header(string title, FontAwesomeIcon icon, string id, string tooltip) {
        ImGui.AlignTextToFramePadding();
        ImUi.TextMuted(title);
        ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX(), ImGui.GetContentRegionMax().X - ImUi.GetIconButtonWidth(icon)));
        return ImUi.IconButton(icon, id, tooltip);
    }

    /// <summary>Vertical drag handle. True while dragged (<paramref name="delta"/> = width change); saves on release.</summary>
    private static bool Splitter(string id, float width, float dragDelta, Action save, out float delta) {
        delta = 0;
        using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, Vector2.Zero))
            ImGui.InvisibleButton(id, new Vector2(width, -1));
        if (ImGui.IsItemHovered() || ImGui.IsItemActive())
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);
        if (ImGui.IsItemDeactivated())
            save();
        if (!ImGui.IsItemActive() || !ImGui.IsMouseDragging(ImGuiMouseButton.Left)) return false;
        delta = dragDelta;
        return delta != 0;
    }
}
