using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Util.ImGuiExt;

namespace MasterOfPuppets;

/// <summary>
/// Page title row: icon tile, title (+ optional subtitle) on the left, a pill of icon actions on the right,
/// and a thin divider below. Default font only.
/// </summary>
public static class PageHeader {
    public readonly record struct Action(FontAwesomeIcon Icon, string Tooltip, bool Highlight = false);

    /// <returns>Index of the clicked action, or -1.</returns>
    public static int Draw(string id, FontAwesomeIcon icon, string title, string? subtitle, ReadOnlySpan<Action> actions) {
        var scale = ImGuiHelpers.GlobalScale;
        var style = ImGui.GetStyle();
        var drawList = ImGui.GetWindowDrawList();

        var origin = ImGui.GetCursorScreenPos();
        var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X);

        var lineHeight = ImGui.GetTextLineHeight();
        var lineGap = 2f * scale;
        var textHeight = subtitle != null ? lineHeight * 2 + lineGap : lineHeight;
        var tileSize = MathF.Max(28f * scale, textHeight);
        var buttonSize = ImGui.GetFrameHeight();
        var pillPadding = 3f * scale;
        var pillHeight = actions.Length > 0 ? buttonSize + pillPadding * 2 : 0f;
        var height = MathF.Max(tileSize, MathF.Max(textHeight, pillHeight));

        // icon tile
        var accent = ThemeManager.Resolve(ImGuiCol.Header, Style.Components.ButtonBlueHovered);
        var tileMin = new Vector2(origin.X, origin.Y + (height - tileSize) * 0.5f);
        var tileMax = tileMin + new Vector2(tileSize);
        drawList.AddRectFilled(tileMin, tileMax, ImGui.ColorConvertFloat4ToU32(accent with { W = accent.W * 0.75f }), 6f * scale);
        using (ImRaii.PushFont(UiBuilder.IconFont)) {
            var glyph = icon.ToIconString();
            var glyphSize = ImGui.CalcTextSize(glyph);
            drawList.AddText(tileMin + (new Vector2(tileSize) - glyphSize) * 0.5f, ImGui.GetColorU32(ImGuiCol.Text), glyph);
        }

        // pill with actions
        var pillWidth = actions.Length > 0 ? actions.Length * buttonSize + (actions.Length - 1) * pillPadding + pillPadding * 2 : 0f;
        var pillMin = new Vector2(origin.X + width - pillWidth, origin.Y + (height - pillHeight) * 0.5f);

        // title / subtitle
        var textMin = new Vector2(tileMax.X + 10f * scale, origin.Y + (height - textHeight) * 0.5f);
        var textMax = new Vector2(MathF.Max(textMin.X, pillMin.X - 8f * scale), textMin.Y + textHeight);
        ImGui.PushClipRect(textMin, textMax, true);
        drawList.AddText(textMin, ImGui.GetColorU32(ImGuiCol.Text), title);
        if (subtitle != null)
            drawList.AddText(textMin + new Vector2(0, lineHeight + lineGap), ImGui.GetColorU32(ImGuiCol.TextDisabled), subtitle);
        ImGui.PopClipRect();

        var clicked = -1;
        if (actions.Length > 0) {
            drawList.AddRectFilled(pillMin, pillMin + new Vector2(pillWidth, pillHeight), ImGui.GetColorU32(ImGuiCol.FrameBg), pillHeight * 0.5f);

            for (var i = 0; i < actions.Length; i++) {
                var action = actions[i];
                var min = pillMin + new Vector2(pillPadding + i * (buttonSize + pillPadding), pillPadding);
                ImGui.SetCursorScreenPos(min);
                if (ImGui.InvisibleButton($"##{id}_HeaderAction{i}", new Vector2(buttonSize)))
                    clicked = i;

                // always looks like a regular button: filled, full-color icon
                var hovered = ImGui.IsItemHovered();
                var held = ImGui.IsItemActive();
                var fill = held ? ImGuiCol.ButtonActive : hovered ? ImGuiCol.ButtonHovered : ImGuiCol.Button;
                var buttonMax = min + new Vector2(buttonSize);
                drawList.AddRectFilled(min, buttonMax, ImGui.GetColorU32(fill), buttonSize * 0.5f);
                if (action.Highlight)
                    drawList.AddRect(min, buttonMax, ImGui.GetColorU32(ImGuiCol.CheckMark), buttonSize * 0.5f, ImDrawFlags.None, 1.5f * scale);

                using (ImRaii.PushFont(UiBuilder.IconFont)) {
                    var glyph = action.Icon.ToIconString();
                    var glyphSize = ImGui.CalcTextSize(glyph);
                    drawList.AddText(min + (new Vector2(buttonSize) - glyphSize) * 0.5f, ImGui.GetColorU32(ImGuiCol.Text), glyph);
                }

                ImGuiUtil.ToolTip(action.Tooltip);
            }
        }

        // claim the space, then a divider
        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(new Vector2(width, height));
        var dividerY = ImGui.GetCursorScreenPos().Y + style.ItemSpacing.Y * 0.25f;
        drawList.AddLine(new Vector2(origin.X, dividerY), new Vector2(origin.X + width, dividerY), ImGui.GetColorU32(ImGuiCol.Separator), 1f * scale);
        ImGui.Dummy(new Vector2(0, style.ItemSpacing.Y * 0.5f));

        return clicked;
    }

    public enum NoticeAction { None, ShowWindow, Dock }

    /// <summary>Centered notice for a page that lives in its own window.</summary>
    public static NoticeAction DrawDetachedNotice(string id, FontAwesomeIcon icon, string title) {
        var avail = ImGui.GetContentRegionAvail();
        var lineHeight = ImGui.GetTextLineHeightWithSpacing();
        var blockHeight = lineHeight * 3 + ImGui.GetFrameHeight();
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + MathF.Max(0, (avail.Y - blockHeight) * 0.4f));

        using (ImRaii.PushFont(UiBuilder.IconFont))
            CenteredText(icon.ToIconString(), ImGui.GetColorU32(ImGuiCol.TextDisabled));
        CenteredText($"{title} opens in its own window", ImGui.GetColorU32(ImGuiCol.Text));
        ImGui.Spacing();

        const string showLabel = "Show window";
        const string dockLabel = "Dock back here";
        var style = ImGui.GetStyle();
        var width = ImGui.CalcTextSize(showLabel).X + ImGui.CalcTextSize(dockLabel).X + style.FramePadding.X * 4 + style.ItemSpacing.X;
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0, (avail.X - width) * 0.5f));

        var result = NoticeAction.None;
        if (ImGui.Button($"{showLabel}##{id}_Show"))
            result = NoticeAction.ShowWindow;
        ImGui.SameLine();
        if (ImGui.Button($"{dockLabel}##{id}_Dock"))
            result = NoticeAction.Dock;
        return result;
    }

    private static void CenteredText(string text, uint color) {
        var avail = ImGui.GetContentRegionAvail().X;
        var size = ImGui.CalcTextSize(text);
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0, (avail - size.X) * 0.5f));
        using (ImRaii.PushColor(ImGuiCol.Text, color))
            ImGui.TextUnformatted(text);
    }
}
