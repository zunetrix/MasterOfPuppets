using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Extensions;

namespace MasterOfPuppets.Util.ImGuiExt;

public static class ImGuiUtil {

    // ------------------------
    // COMPONENTS
    // ------------------------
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

    public static void TextIcon(FontAwesomeIcon icon, Vector4? color = null) {
        using (ImRaii.PushFont(UiBuilder.IconFont)) {
            if (color.HasValue)
                ImGui.TextColored(color.Value, icon.ToIconString());
            else
                ImGui.Text(icon.ToIconString());
        }
    }

    // --- Colored button components -------------------------------------------------
    public enum IconButtonStyle {
        Default,
        Success,
        Danger,
        Warning,
        Info,
        Primary
    }

    public static bool IconButtonStyled(
        FontAwesomeIcon icon,
        IconButtonStyle style = IconButtonStyle.Default,
        string? id = null,
        string? tooltip = null) {
        if (style == IconButtonStyle.Default)
            return IconButton(icon, id, tooltip);

        var (normal, hovered, active) = style switch {
            IconButtonStyle.Success => (
                Style.Components.ButtonSuccessNormal,
                Style.Components.ButtonSuccessHovered,
                Style.Components.ButtonSuccessActive
            ),
            IconButtonStyle.Danger => (
                Style.Components.ButtonDangerNormal,
                Style.Components.ButtonDangerHovered,
                Style.Components.ButtonDangerActive
            ),
            IconButtonStyle.Warning => (
                Style.Components.ButtonWarningNormal,
                Style.Components.ButtonWarningHovered,
                Style.Components.ButtonWarningActive
            ),
            IconButtonStyle.Info => (
                Style.Components.ButtonInfoNormal,
                Style.Components.ButtonInfoHovered,
                Style.Components.ButtonInfoActive
            ),
            IconButtonStyle.Primary => (
                Style.Components.ButtonBlueNormal,
                Style.Components.ButtonBlueHovered,
                Style.Components.ButtonBlueActive
            ),

            _ => throw new ArgumentOutOfRangeException(nameof(style))
        };

        using (ImRaii.PushColor(ImGuiCol.Button, normal)
            .Push(ImGuiCol.ButtonHovered, hovered)
            .Push(ImGuiCol.ButtonActive, active)) {
            return IconButton(icon, id, tooltip);
        }
    }

    public enum ButtonStyle {
        Default,
        Success,
        Danger,
        Warning,
        Info,
        Primary
    }

    public static bool ButtonStyled(string label, ButtonStyle style = ButtonStyle.Default, Vector2? size = null) {
        if (style == ButtonStyle.Default)
            return ImGui.Button(label, size ?? Vector2.Zero);

        var (normal, hovered, active) = style switch {
            ButtonStyle.Success => (
                Style.Components.ButtonSuccessNormal,
                Style.Components.ButtonSuccessHovered,
                Style.Components.ButtonSuccessActive
            ),
            ButtonStyle.Danger => (
                Style.Components.ButtonDangerNormal,
                Style.Components.ButtonDangerHovered,
                Style.Components.ButtonDangerActive
            ),
            ButtonStyle.Warning => (
                Style.Components.ButtonWarningNormal,
                Style.Components.ButtonWarningHovered,
                Style.Components.ButtonWarningActive
            ),
            ButtonStyle.Info => (
                Style.Components.ButtonInfoNormal,
                Style.Components.ButtonInfoHovered,
                Style.Components.ButtonInfoActive
            ),
            ButtonStyle.Primary => (
                Style.Components.ButtonBlueNormal,
                Style.Components.ButtonBlueHovered,
                Style.Components.ButtonBlueActive
            ),

            _ => throw new ArgumentOutOfRangeException(nameof(style))
        };

        using (ImRaii.PushColor(ImGuiCol.Button, normal)
            .Push(ImGuiCol.ButtonHovered, hovered)
            .Push(ImGuiCol.ButtonActive, active)) {
            return ImGui.Button(label, size ?? Vector2.Zero);
        }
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

    public static bool EnumCombo<TEnum>(
        string label,
        ref TEnum @enum,
        ImGuiComboFlags flags = ImGuiComboFlags.None,
        bool showValue = false,
        string[]? toolTips = null,
        string[]? labelsOverride = null
    // Func<TEnum, object>? orderBy = null,
    ) where TEnum : struct, Enum {
        var ret = false;
        var enumValues = Enum.GetValues<TEnum>();
        var enumIndex = Array.IndexOf(enumValues, @enum);

        // preview text
        string selectedValue = labelsOverride != null && enumIndex >= 0 && enumIndex < labelsOverride.Length
            ? labelsOverride[enumIndex]
            : (showValue
                ? $"{@enum} ({Convert.ChangeType(@enum, @enum.GetTypeCode())})"
                : @enum.ToString());

        if (ImGui.BeginCombo(label, selectedValue, flags)) {
            var values = enumValues;

            // if (orderBy != null)
            //     values = values.OrderBy(orderBy).ToArray();

            for (var i = 0; i < values.Length; i++) {
                try {
                    ImGui.PushID(i);

                    // Label
                    string itemLabel = labelsOverride != null && i < labelsOverride.Length
                        ? labelsOverride[i]
                        : (showValue
                            ? $"{values[i]} ({Convert.ChangeType(values[i], values[i].GetTypeCode())})"
                            : values[i].ToString());

                    if (ImGui.Selectable(itemLabel, values[i].Equals(@enum))) {
                        ret = true;
                        @enum = values[i];
                    }

                    // Tooltip
                    if (toolTips != null && i < toolTips.Length && toolTips[i] != null && ImGui.IsItemHovered()) {
                        ToolTip(toolTips[i]);
                    }

                    ImGui.PopID();
                } catch (Exception e) {
                    DalamudApi.PluginLog.Error(e.ToString());
                }
            }

            ImGui.EndCombo();
        }

        return ret;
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
        ImGuiUtil.DrawFontawesomeIconOutlined(FontAwesomeIcon.InfoCircle, Style.Colors.Black, Style.Components.TooltipBorderColor);
        ImGuiUtil.ToolTip(description);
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

    public static T EnumRadioButtons<T>(T currentValue, string label = "", float itemWidth = 0) where T : Enum {
        var values = Enum.GetValues(typeof(T)).Cast<T>();
        var names = Enum.GetNames(typeof(T));
        var result = currentValue;

        if (!string.IsNullOrEmpty(label)) {
            ImGui.Text(label);
            ImGui.SameLine();
        }

        for (var i = 0; i < values.Count(); i++) {
            if (i > 0)
                ImGui.SameLine();

            if (itemWidth > 0)
                ImGui.SetNextItemWidth(itemWidth);

            if (ImGui.RadioButton(names[i], EqualityComparer<T>.Default.Equals(currentValue, values.ElementAt(i))))
                result = values.ElementAt(i);
        }
        return result;
    }

    public static bool EnumCheckboxes<T>(ref List<T> selectedValues, IEnumerable<T>? excludeValues = null) where T : Enum {
        var values = Enum.GetValues(typeof(T)).Cast<T>();
        var names = Enum.GetNames(typeof(T));
        var changed = false;

        for (var i = 0; i < values.Count(); i++) {
            var currentValue = values.ElementAt(i);
            if (excludeValues?.Contains(currentValue) == true)
                continue;

            var isSelected = selectedValues.Contains(currentValue);
            if (ImGui.Checkbox(names[i], ref isSelected)) {
                changed = true;
                if (isSelected)
                    selectedValues.Add(currentValue);
                else
                    selectedValues.Remove(currentValue);
            }
        }
        return changed;
    }

    // ------------------------
    // HELPERS
    // ------------------------

    public static float GetWindowContentRegionWidth() => ImGui.GetWindowContentRegionMax().X - ImGui.GetWindowContentRegionMin().X;

    public static float GetWindowContentRegionHeight() => ImGui.GetWindowContentRegionMax().Y - ImGui.GetWindowContentRegionMin().Y;

    public static Vector2 GetWindowContentRegion() => ImGui.GetWindowContentRegionMax() - ImGui.GetWindowContentRegionMin();

    /// <summary>
    /// Returns the screen position of the text at `textPos` in `text` assuming it was drawn in
    /// an InputTextMultiline
    /// </summary>
    public static Vector2 InputTextCalcText2dPos(string text, int textPos) {
        var font = ImGui.GetFont();
        var fontScale = ImGui.GetIO().FontGlobalScale;
        float lineHeight = ImGui.GetFontSize();

        Vector2 textSize = new Vector2(0, 0);
        float lineWidth = 0.0f;

        int sIndex = 0;
        while (sIndex < textPos && sIndex < text.Length) {
            char c = text[sIndex];
            sIndex += 1;
            if (c == '\n') {
                textSize.X = 0;
                textSize.Y += lineHeight;
                lineWidth = 0.0f;
                continue;
            }
            if (c == '\r')
                continue;

            // ImGui.NET doesn't allow us to pass 32-bit wchar like the native implementation does, so instead
            // we need to account for surrogate pairs ourselves or the width gets misaligned
            // 0xE0F0 0x00BB   0xE0F00BB
            float charWidth = font.GetCharAdvance((ushort)c) * fontScale;
            lineWidth += charWidth;
        }


        if (textSize.X < lineWidth)
            textSize.X = lineWidth;

        return textSize;
    }
}
