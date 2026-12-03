using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace MasterOfPuppets;

/// <summary>
/// Semantic color of a component. Buttons use the matching <see cref="Style.Components"/> button colors;
/// badges, icons and labels use <see cref="ImUi.ToneColor"/>.
/// </summary>
public enum ImUiTone {
    Default,
    Success,
    Danger,
    Warning,
    Info,
    Primary
}

/// <summary>
/// Plugin UI components on top of ImGui: buttons, badges, cards, sections and helpers.
/// Split by component family in the ImUi.*.cs files. Default font + FontAwesome only.
/// The gallery in the debug window (Ui Element) shows every component.
/// </summary>
public static partial class ImUi {
    // ------------------------
    // TOKENS
    // ------------------------
    public static float Scale => ImGuiHelpers.GlobalScale;

    /// <summary>Corner radius of cards and panels.</summary>
    public static float Rounding => 6f * Scale;

    /// <summary>Inner padding of cards.</summary>
    public static float CardPadding => 10f * Scale;

    /// <summary>Gap between an icon and the text next to it.</summary>
    public static float IconGap => 6f * Scale;

    // Surface alphas, applied to the current text color so cards read on dark and light themes alike.
    internal const float SurfaceAlpha = 0.045f;
    internal const float SurfaceHoverAlpha = 0.07f;
    internal const float BorderAlpha = 0.10f;
    internal const float BorderStrongAlpha = 0.22f;
    internal const float MutedAlpha = 0.62f;

    // ------------------------
    // COLORS
    // ------------------------

    /// <summary>Foreground color of a tone (text, icons, badge label), readable on dark backgrounds.</summary>
    public static Vector4 ToneColor(ImUiTone tone) => tone switch {
        ImUiTone.Success => new Vector4(0.40f, 0.82f, 0.42f, 1f),   // #66D16B
        ImUiTone.Danger => new Vector4(0.95f, 0.40f, 0.40f, 1f),    // #F26666
        ImUiTone.Warning => new Vector4(0.95f, 0.75f, 0.18f, 1f),   // #F2BF2E
        ImUiTone.Info => new Vector4(0.36f, 0.66f, 0.98f, 1f),      // #5CA8FA
        ImUiTone.Primary => AccentColor,
        _ => TextColor(MutedAlpha + 0.15f),
    };

    /// <summary>Plugin accent: the theme's header color, or blue on the Dalamud style.</summary>
    public static Vector4 AccentColor => ThemeManager.Resolve(ImGuiCol.Header, Style.Components.ButtonBlueHovered) with { W = 1f };

    /// <summary>Current text color with <paramref name="alpha"/> (multiplied).</summary>
    public static Vector4 TextColor(float alpha = 1f) =>
        ImGui.ColorConvertU32ToFloat4(ImGui.GetColorU32(ImGuiCol.Text, alpha));

    public static Vector4 MutedTextColor => TextColor(MutedAlpha);

    /// <summary>Normal / hovered / active button colors of a tone (<see cref="ImUiTone.Default"/> keeps the style's).</summary>
    public static (Vector4 Normal, Vector4 Hovered, Vector4 Active) ToneButtonColors(ImUiTone tone) {
        var c = Style.Components;
        return tone switch {
            ImUiTone.Success => (c.ButtonSuccessNormal, c.ButtonSuccessHovered, c.ButtonSuccessActive),
            ImUiTone.Danger => (c.ButtonDangerNormal, c.ButtonDangerHovered, c.ButtonDangerActive),
            ImUiTone.Warning => (c.ButtonWarningNormal, c.ButtonWarningHovered, c.ButtonWarningActive),
            ImUiTone.Info => (c.ButtonInfoNormal, c.ButtonInfoHovered, c.ButtonInfoActive),
            ImUiTone.Primary => (c.ButtonBlueNormal, c.ButtonBlueHovered, c.ButtonBlueActive),
            _ => (ImGui.ColorConvertU32ToFloat4(ImGui.GetColorU32(ImGuiCol.Button)),
                  ImGui.ColorConvertU32ToFloat4(ImGui.GetColorU32(ImGuiCol.ButtonHovered)),
                  ImGui.ColorConvertU32ToFloat4(ImGui.GetColorU32(ImGuiCol.ButtonActive))),
        };
    }

    /// <summary>Pushes the button colors of <paramref name="tone"/> (nothing for <see cref="ImUiTone.Default"/>).</summary>
    public static ImRaii.ColorDisposable PushToneButtonColors(ImUiTone tone) {
        var enabled = tone != ImUiTone.Default;
        var (normal, hovered, active) = enabled ? ToneButtonColors(tone) : default;
        return ImRaii.PushColor(ImGuiCol.Button, normal, enabled)
            .Push(ImGuiCol.ButtonHovered, hovered, enabled)
            .Push(ImGuiCol.ButtonActive, active, enabled);
    }

    internal static uint U32(Vector4 color, float alpha = 1f) =>
        ImGui.ColorConvertFloat4ToU32(color with { W = color.W * alpha });

    // ------------------------
    // DRAW HELPERS
    // ------------------------

    /// <summary>Size of a FontAwesome glyph in the icon font.</summary>
    public static Vector2 CalcIconSize(FontAwesomeIcon icon) {
        using (ImRaii.PushFont(UiBuilder.IconFont))
            return ImGui.CalcTextSize(icon.ToIconString());
    }

    /// <summary>Draws a FontAwesome glyph on <paramref name="drawList"/> without moving the cursor.</summary>
    public static void DrawIcon(ImDrawListPtr drawList, FontAwesomeIcon icon, Vector2 pos, uint color) {
        using (ImRaii.PushFont(UiBuilder.IconFont))
            drawList.AddText(ImGui.GetFont(), ImGui.GetFontSize(), pos, color, icon.ToIconString());
    }

    // open/closed state of collapsible components, keyed by ImGui id
    private static readonly Dictionary<uint, bool> OpenStates = [];

    private static bool GetOpenState(uint id, bool defaultOpen) =>
        OpenStates.TryGetValue(id, out var open) ? open : defaultOpen;

    private static void SetOpenState(uint id, bool open) => OpenStates[id] = open;
}
