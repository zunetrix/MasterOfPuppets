using System;
using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Util.ImGuiExt;

namespace MasterOfPuppets;

/// <summary>
/// Resizable side navigation: full-row items with icon and label, optional search and collapse-to-icons.
/// Uses only the default font and the Dalamud FontAwesome icon font.
/// Call <see cref="Draw"/>, then draw the page content: the cursor is left on the same line, right of the splitter.
/// </summary>
public sealed class SidebarNav {
    public readonly record struct Item(string Id, string Label, FontAwesomeIcon Icon, FontAwesomeIcon Trailing = FontAwesomeIcon.None);

    private readonly string _id;
    private string _search = string.Empty;

    /// <summary>Expanded width in unscaled pixels.</summary>
    public float Width { get; set; }
    public float MinWidth { get; init; } = 120f;
    public float MaxWidth { get; init; } = 400f;
    public bool Collapsed { get; set; }
    public bool Collapsible { get; init; } = true;
    public bool Searchable { get; init; } = true;

    public SidebarNav(string id, float width = 200f) {
        _id = id;
        Width = width;
    }

    /// <summary>Draws the sidebar and its splitter. Returns the id of the clicked item, or null.</summary>
    public string? Draw(IReadOnlyList<Item> items, string? selectedId) {
        var style = ImGui.GetStyle();
        var collapsedWidth = ItemHeight + style.WindowPadding.X * 2 + 2f * ImGuiHelpers.GlobalScale;
        var width = Collapsed ? collapsedWidth : Width * ImGuiHelpers.GlobalScale;

        string? clicked = null;
        using (var child = ImRaii.Child($"##{_id}_Nav", new Vector2(width, -1), true, Collapsed ? ImGuiWindowFlags.NoScrollbar : ImGuiWindowFlags.None)) {
            if (child) {
                DrawToolbar();

                var filter = !Collapsed && Searchable ? _search : string.Empty;
                foreach (var item in items) {
                    if (filter.Length > 0 && !item.Label.Contains(filter, StringComparison.OrdinalIgnoreCase))
                        continue;

                    var selected = selectedId != null && item.Id.Equals(selectedId, StringComparison.OrdinalIgnoreCase);
                    if (NavButton(item, selected, Collapsed))
                        clicked = item.Id;
                }
            }
        }

        ImGui.SameLine(0, 0);
        DrawSplitter();
        ImGui.SameLine(0, 0);
        return clicked;
    }

    private void DrawToolbar() {
        if (!Collapsible && !Searchable)
            return;

        if (Collapsible) {
            if (ImGuiUtil.IconButton(Collapsed ? FontAwesomeIcon.AngleDoubleRight : FontAwesomeIcon.AngleDoubleLeft, $"##{_id}_Collapse",
                    Collapsed ? "Expand sidebar" : "Collapse sidebar", size: new Vector2(ItemHeight, ImGui.GetFrameHeight()))) {
                Collapsed = !Collapsed;
            }
        }

        if (Searchable && !Collapsed) {
            if (Collapsible) ImGui.SameLine();
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint($"##{_id}_Search", "Search...", ref _search, 64);
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
    }

    private static float ItemHeight => ImGui.GetFrameHeight() + 4f * ImGuiHelpers.GlobalScale;

    private bool NavButton(Item item, bool selected, bool iconOnly) {
        var scale = ImGuiHelpers.GlobalScale;
        var height = ItemHeight;
        var size = new Vector2(MathF.Max(height, ImGui.GetContentRegionAvail().X), height);
        var min = ImGui.GetCursorScreenPos();
        var max = min + size;

        var clicked = ImGui.InvisibleButton($"##{_id}_Item_{item.Id}", size);
        var hovered = ImGui.IsItemHovered();
        var held = ImGui.IsItemActive();

        var drawList = ImGui.GetWindowDrawList();
        var rounding = 5f * scale;

        if (selected) {
            var accent = ThemeManager.Resolve(ImGuiCol.Header, Style.Components.ButtonBlueHovered);
            drawList.AddRectFilled(min, max, ImGui.ColorConvertFloat4ToU32(accent with { W = accent.W * (hovered ? 0.85f : 0.65f) }), rounding);
            drawList.AddRectFilled(min + new Vector2(0, height * 0.2f), new Vector2(min.X + 3f * scale, max.Y - height * 0.2f), ImGui.GetColorU32(ImGuiCol.CheckMark), 2f * scale);
        } else if (hovered) {
            drawList.AddRectFilled(min, max, ImGui.GetColorU32(held ? ImGuiCol.HeaderActive : ImGuiCol.HeaderHovered), rounding);
        }

        var textColor = ImGui.GetColorU32(ImGuiCol.Text);
        var dimColor = ImGui.GetColorU32(ImGuiCol.TextDisabled);
        var iconSlot = height;

        using (ImRaii.PushFont(UiBuilder.IconFont)) {
            var glyph = item.Icon.ToIconString();
            var glyphSize = ImGui.CalcTextSize(glyph);
            var slotX = iconOnly ? (size.X - glyphSize.X) * 0.5f : (iconSlot - glyphSize.X) * 0.5f + 2f * scale;
            drawList.AddText(new Vector2(min.X + slotX, min.Y + (height - glyphSize.Y) * 0.5f), selected || hovered ? textColor : dimColor, glyph);
        }

        if (!iconOnly) {
            var trailingWidth = 0f;
            if (item.Trailing != FontAwesomeIcon.None) {
                using (ImRaii.PushFont(UiBuilder.IconFont)) {
                    var glyph = item.Trailing.ToIconString();
                    var glyphSize = ImGui.CalcTextSize(glyph);
                    trailingWidth = glyphSize.X + 8f * scale;
                    var pos = new Vector2(max.X - trailingWidth + 2f * scale, min.Y + (height - glyphSize.Y) * 0.5f);
                    drawList.AddText(pos, dimColor, glyph);
                }
            }

            var labelMin = new Vector2(min.X + iconSlot + 4f * scale, min.Y);
            var labelMax = new Vector2(max.X - trailingWidth - 4f * scale, max.Y);
            var labelSize = ImGui.CalcTextSize(item.Label);
            ImGui.PushClipRect(labelMin, labelMax, true);
            drawList.AddText(new Vector2(labelMin.X, min.Y + (height - labelSize.Y) * 0.5f), textColor, item.Label);
            ImGui.PopClipRect();

            if (hovered && labelMin.X + labelSize.X > labelMax.X)
                ImGuiUtil.ToolTip(item.Label);
        } else if (hovered) {
            ImGuiUtil.ToolTip(item.Label);
        }

        return clicked;
    }

    private void DrawSplitter() {
        var scale = ImGuiHelpers.GlobalScale;
        var splitterWidth = 6f * scale;
        var min = ImGui.GetCursorScreenPos();

        ImGui.InvisibleButton($"##{_id}_Splitter", new Vector2(splitterWidth, -1));
        if (Collapsed)
            return;

        var hovered = ImGui.IsItemHovered();
        var active = ImGui.IsItemActive();
        if (hovered || active) {
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);
            var x = min.X + splitterWidth * 0.5f;
            ImGui.GetWindowDrawList().AddLine(new Vector2(x, min.Y), new Vector2(x, ImGui.GetItemRectMax().Y),
                ImGui.GetColorU32(active ? ImGuiCol.SeparatorActive : ImGuiCol.SeparatorHovered), 2f * scale);
        }

        if (hovered && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
            Width = Math.Clamp(200f, MinWidth, MaxWidth);

        if (active && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            Width = Math.Clamp(Width + ImGui.GetIO().MouseDelta.X / scale, MinWidth, MaxWidth);
    }
}
