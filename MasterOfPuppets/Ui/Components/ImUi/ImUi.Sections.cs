using System;
using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace MasterOfPuppets;

public static partial class ImUi {
    private static readonly Dictionary<string, string> UpperLabels = [];

    private static string Upper(string text) {
        if (!UpperLabels.TryGetValue(text, out var upper)) {
            if (UpperLabels.Count > 512) UpperLabels.Clear();
            upper = UpperLabels[text] = text.ToUpperInvariant();
        }
        return upper;
    }

    /// <summary>
    /// Collapsible group header: chevron, upper-case muted label and optional count, hover tint.
    /// Not indented, meant to split the settings inside a card. The open state is kept per label ("Label##id").
    /// </summary>
    /// <returns>Whether the section is open.</returns>
    public static bool Section(string label, int? count = null, bool defaultOpen = true) {
        var stateId = ImGui.GetID(label);
        var open = GetOpenState(stateId, defaultOpen);
        Section(label, ref open, count);
        SetOpenState(stateId, open);
        return open;
    }

    /// <inheritdoc cref="Section(string, int?, bool)"/>
    /// <remarks>The open state is owned by the caller.</remarks>
    public static bool Section(string label, ref bool open, int? count = null) {
        var drawList = ImGui.GetWindowDrawList();
        var min = ImGui.GetCursorScreenPos();
        var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        var height = ImGui.GetFrameHeight();

        if (ImGui.InvisibleButton($"##section{label}", new Vector2(width, height))) open = !open;
        var hovered = ImGui.IsItemHovered();
        var held = ImGui.IsItemActive();
        if (hovered || held) {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            drawList.AddRectFilled(min, min + new Vector2(width, height),
                U32(TextColor(held ? SurfaceHoverAlpha * 1.5f : SurfaceHoverAlpha)), Rounding * 0.5f);
        }

        var muted = U32(TextColor(hovered ? MutedAlpha + 0.2f : MutedAlpha));
        var textY = min.Y + (height - ImGui.GetTextLineHeight()) * 0.5f;
        var x = min.X + 4f * Scale;

        DrawIcon(drawList, open ? FontAwesomeIcon.ChevronDown : FontAwesomeIcon.ChevronRight, new Vector2(x, textY), muted);
        x += CalcIconSize(FontAwesomeIcon.ChevronDown).X + IconGap;

        var text = Upper(VisibleLabel(label));
        drawList.AddText(new Vector2(x, textY), muted, text);

        if (count != null) {
            x += ImGui.CalcTextSize(text).X + IconGap;
            drawList.AddText(new Vector2(x, textY), U32(TextColor(MutedAlpha * 0.7f)), count.Value.ToString());
        }

        return open;
    }

    /// <summary>Upper-case label followed by a line to the right edge: splits a card without folding.</summary>
    public static void SectionLabel(string text, ImUiTone tone = ImUiTone.Default) {
        var label = Upper(text);
        var color = tone == ImUiTone.Default ? MutedTextColor : ToneColor(tone);
        var drawList = ImGui.GetWindowDrawList();
        var min = ImGui.GetCursorScreenPos();
        var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        var textSize = ImGui.CalcTextSize(label);
        var height = textSize.Y + 4f * Scale;

        ImGui.Dummy(new Vector2(width, height));

        var textY = min.Y + 2f * Scale;
        drawList.AddText(new Vector2(min.X, textY), U32(color), label);

        var lineStart = min.X + textSize.X + IconGap * 1.5f;
        var lineEnd = min.X + width;
        if (lineEnd > lineStart) {
            var lineY = textY + textSize.Y * 0.5f;
            drawList.AddLine(new Vector2(lineStart, lineY), new Vector2(lineEnd, lineY), U32(TextColor(BorderAlpha * 1.5f)), 1f * Scale);
        }
    }
}
