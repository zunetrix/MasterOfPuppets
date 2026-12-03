using System;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Extensions;

namespace MasterOfPuppets;

public static partial class ImUi {
    public static void TextIcon(FontAwesomeIcon icon, Vector4? color = null) {
        using (ImRaii.PushFont(UiBuilder.IconFont)) {
            if (color.HasValue)
                ImGui.TextColored(color.Value, icon.ToIconString());
            else
                ImGui.Text(icon.ToIconString());
        }
    }

    /// <summary>Muted text (secondary information).</summary>
    public static void TextMuted(string text) {
        using (ImRaii.PushColor(ImGuiCol.Text, MutedTextColor))
            ImGui.TextUnformatted(text);
    }

    public static void DrawFontawesomeIconOutlined(FontAwesomeIcon icon, Vector4 outline, Vector4 iconColor) {
        using (ImRaii.PushFont(UiBuilder.IconFont)) {
            var iconText = icon.ToIconString();
            var iconSize = ImGui.CalcTextSize(iconText);
            var cursorScreenStart = ImGui.GetCursorScreenPos();
            var drawList = ImGui.GetWindowDrawList();

            var outlineColorU32 = ImGui.ColorConvertFloat4ToU32(outline);
            var iconColorU32 = ImGui.ColorConvertFloat4ToU32(iconColor);

            foreach (var x in Enumerable.Range(-1, 3)) {
                foreach (var y in Enumerable.Range(-1, 3)) {
                    if (x is 0 && y is 0) continue;
                    drawList.AddText(cursorScreenStart + new Vector2(x, y), outlineColorU32, iconText);
                }
            }

            drawList.AddText(cursorScreenStart, iconColorU32, iconText);
            ImGui.Dummy(iconSize);
        }
    }

    public static void ToolTip(string text, int wrap = 400, bool showBorder = true, bool allowWhenDisabled = true) {
        if (ImGui.IsItemHovered(allowWhenDisabled ? ImGuiHoveredFlags.AllowWhenDisabled : ImGuiHoveredFlags.None)) {
            using (ImRaii.PushColor(ImGuiCol.Border, Style.Components.TooltipBorderColor, showBorder))
            using (ImRaii.PushStyle(ImGuiStyleVar.PopupBorderSize, 1, showBorder))
            using (ImRaii.PushFont(UiBuilder.DefaultFont))
            using (ImRaii.TextWrapPos(ImGuiHelpers.GlobalScale * wrap))
            using (ImRaii.Tooltip()) {
                ImGui.Text(text);
            }
        }
    }

    public static void HelpMarker(string description, bool sameline = true) {
        if (sameline) ImGui.SameLine();
        DrawFontawesomeIconOutlined(FontAwesomeIcon.InfoCircle, Style.Colors.Black, Style.Components.TooltipBorderColor);
        ToolTip(description);
    }

    public static void DrawColoredBanner(string content, Vector4 color) {
        using (ImRaii.PushColor(ImGuiCol.Button, color)
        .Push(ImGuiCol.ButtonHovered, color)
        .Push(ImGuiCol.ButtonActive, color)) {
            ImGui.Button(content, new Vector2(-1, ImGui.GetFrameHeight()));
        }
    }

    // Applies a border over the previous item
    public static void ItemBorder(
        uint col,
        float rounding = 1.0f,
        float thickness = 1.0f
    ) {
        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRect(
            ImGui.GetItemRectMin(),
            ImGui.GetItemRectMax(),
            col,
            rounding,
            ImDrawFlags.None,
            thickness
        );
    }

    public static void Spinner(string label, float radius, float thickness, Vector4 color) {
        var style = ImGui.GetStyle();
        ImGui.PushID(label);

        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + style.FramePadding.Y);
        var size = new Vector2(radius * 2, radius * 2);

        ImGuiHelpers.ScaledDummy(size);

        var dummyPos = ImGui.GetItemRectMin();
        var dummySize = ImGui.GetItemRectSize();
        var center = new Vector2(
            dummyPos.X + (dummySize.X / 2),
            dummyPos.Y + (dummySize.Y / 2)
        );

        // Render
        ImGui.GetWindowDrawList().PathClear();

        var numSegments = 30;
        var start = Math.Abs(Math.Sin(ImGui.GetTime() * 1.8f) * (numSegments - 5));

        var aMin = Math.PI * 2.0f * ((float)start / numSegments);
        var aMax = Math.PI * 2.0f * (((float)numSegments - 3) / numSegments);

        for (var i = 0; i < numSegments; ++i) {
            var a = aMin + i / (float)numSegments * (aMax - aMin);
            ImGui.GetWindowDrawList().PathLineTo(
                new Vector2(
                    center.X + (float)Math.Cos(a + (float)ImGui.GetTime() * 8) * (radius - thickness / 2),
                    center.Y + (float)Math.Sin(a + (float)ImGui.GetTime() * 8) * (radius - thickness / 2)
                )
            );
        }

        ImGui.GetWindowDrawList().PathStroke(color.ToUintColor(), ImDrawFlags.None, thickness);

        ImGui.PopID();
    }

    /// <summary>Thin rounded progress bar spanning the available width.</summary>
    public static void ProgressBarThin(float fraction, ImUiTone tone = ImUiTone.Primary, float height = 4f) {
        var barHeight = height * Scale;
        var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        var color = ToneColor(tone);
        var pos = ImGui.GetCursorScreenPos();
        var drawList = ImGui.GetWindowDrawList();

        drawList.AddRectFilled(pos, pos + new Vector2(width, barHeight), U32(color, 0.2f), barHeight / 2f);
        var clamped = Math.Clamp(fraction, 0f, 1f);
        if (clamped > 0f)
            drawList.AddRectFilled(pos, pos + new Vector2(width * clamped, barHeight), U32(color), barHeight / 2f);

        ImGui.Dummy(new Vector2(width, barHeight));
    }
}
