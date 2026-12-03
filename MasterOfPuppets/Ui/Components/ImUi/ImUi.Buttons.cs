using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Extensions;

namespace MasterOfPuppets;

public static partial class ImUi {
    public static bool IconButton(FontAwesomeIcon icon, string? id = null, string? tooltip = null, Vector4? color = null, Vector2? size = null) {
        using (ImRaii.PushFont(UiBuilder.IconFont))
        using (ImRaii.PushColor(ImGuiCol.Text, color ?? Vector4.One, color != null)) {
            var iconButtonSize = ImGui.CalcTextSize(icon.ToIconString()) + ImGui.GetStyle().FramePadding * 2;
            var buttonSize = size ?? iconButtonSize;
            var result = ImGui.Button($"{icon.ToIconString()}##{id}", buttonSize);
            if (tooltip != null) ToolTip(tooltip);
            return result;
        }
    }

    /// <summary>Width <see cref="IconButton"/> takes for <paramref name="icon"/> (icons are wider than the frame height).</summary>
    public static float GetIconButtonWidth(FontAwesomeIcon icon) {
        using (ImRaii.PushFont(UiBuilder.IconFont))
            return ImGui.CalcTextSize(icon.ToIconString()).X + ImGui.GetStyle().FramePadding.X * 2;
    }

    public static bool IconButtonStyled(
        FontAwesomeIcon icon,
        ImUiTone style = ImUiTone.Default,
        string? id = null,
        string? tooltip = null) {
        using (PushToneButtonColors(style))
            return IconButton(icon, id, tooltip);
    }

    public static bool ButtonStyled(string label, ImUiTone style = ImUiTone.Default, Vector2? size = null) {
        using (PushToneButtonColors(style))
            return ImGui.Button(label, size ?? Vector2.Zero);
    }

    public static void IconButtonWithText(FontAwesomeIcon icon, string text, Vector2 size) {
        ImGuiComponents.IconButtonWithText(icon, text, size);
    }

    /// <summary>Command button background: dark on the Dalamud style, the theme's button colors otherwise (the label uses the theme's text color).</summary>
    public static ImRaii.ColorDisposable PushCmdButtonColors() =>
        ImRaii.PushColor(ImGuiCol.Button, ThemeManager.Resolve(ImGuiCol.Button, Style.Components.ButtonCmdNormal))
            .Push(ImGuiCol.ButtonHovered, ThemeManager.Resolve(ImGuiCol.ButtonHovered, Style.Components.ButtonCmdHovered))
            .Push(ImGuiCol.ButtonActive, ThemeManager.Resolve(ImGuiCol.ButtonActive, Style.Components.ButtonCmdActive));

    public static uint GetCmdButtonBorderColor(bool hovered) {
        var color = ThemeManager.Resolve(ImGuiCol.Text, hovered ? new Vector4(0.45f, 0.60f, 1.00f, 1f) : Vector4.One);
        return ImGui.ColorConvertFloat4ToU32(color with { W = hovered ? 0.55f : 0.08f });
    }

    public static bool DrawCmdButton(FontAwesomeIcon icon, string label, string? tooltip = null, Vector4? iconColor = null, float width = 100) {
        float iconBoxSize = 28f * ImGuiHelpers.GlobalScale;
        float btnPadH = 8f * ImGuiHelpers.GlobalScale;
        float btnPadV = 8f * ImGuiHelpers.GlobalScale;
        float iconTextGap = 8f * ImGuiHelpers.GlobalScale;

        float textMaxW = width - btnPadH - iconBoxSize - iconTextGap - btnPadH;

        var labelSize = ImGui.CalcTextSize(label, false, textMaxW);
        float contentH = Math.Max(iconBoxSize, labelSize.Y);
        float height = contentH + btnPadV * 2f;

        var drawList = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var size = new Vector2(width, height);

        bool clicked;
        using (PushCmdButtonColors())
        using (ImRaii.PushStyle(ImGuiStyleVar.FrameRounding, 6f * ImGuiHelpers.GlobalScale)
                   .Push(ImGuiStyleVar.FramePadding, Vector2.Zero)) {
            clicked = ImGui.Button($"##cmdBtn_{label}", size);
        }

        bool hovered = ImGui.IsItemHovered();
        uint borderCol = GetCmdButtonBorderColor(hovered);

        drawList.AddRect(pos, pos + size, borderCol, 6f * ImGuiHelpers.GlobalScale, ImDrawFlags.None, hovered ? 1.2f : 0.5f);

        var iconBoxMin = new Vector2(
            pos.X + btnPadH,
            pos.Y + (height - iconBoxSize) * 0.5f);
        var iconBoxMax = iconBoxMin + new Vector2(iconBoxSize, iconBoxSize);

        ImFontPtr iconFont;
        Vector2 iconGlyphSize;
        string iconStr = icon.ToIconString();

        using (ImRaii.PushFont(UiBuilder.IconFont)) {
            iconGlyphSize = ImGui.CalcTextSize(iconStr);
            iconFont = ImGui.GetFont();
        }

        var iconPos = new Vector2(
            iconBoxMin.X + (iconBoxSize - iconGlyphSize.X) * 0.5f,
            iconBoxMin.Y + (iconBoxSize - iconGlyphSize.Y) * 0.5f);

        uint effectiveIconColor = iconColor.HasValue ? ThemeManager.ReadableIconColor(iconColor.Value).ToUintColor() : ImGui.GetColorU32(ImGuiCol.Text);
        drawList.AddText(iconFont, ImGui.GetFontSize(), iconPos, effectiveIconColor, iconStr);

        float textX = iconBoxMax.X + iconTextGap;
        var labelPos = new Vector2(textX, pos.Y + (height - labelSize.Y) * 0.5f);

        drawList.AddText(
            ImGui.GetFont(), ImGui.GetFontSize(),
            labelPos, ImGui.GetColorU32(ImGuiCol.Text),
            label, textMaxW);

        if (tooltip != null) {
            ToolTip(tooltip);
        }

        return clicked;
    }
}
