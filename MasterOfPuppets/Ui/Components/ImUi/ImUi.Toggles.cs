using System;
using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;

namespace MasterOfPuppets;

public static partial class ImUi {
    private const float ToggleAnimationSeconds = 0.12f;
    private const float DisabledAlpha = 0.4f;

    // thumb position (0 = off, 1 = on) of each toggle, keyed by ImGui id
    private static readonly Dictionary<uint, float> ToggleProgress = [];

    /// <summary>Size of the toggle track (without label).</summary>
    public static Vector2 ToggleTrackSize {
        get {
            var height = MathF.Round(ImGui.GetFrameHeight() * 0.78f);
            return new Vector2(MathF.Round(height * 1.85f), height);
        }
    }

    /// <summary>
    /// On/off switch, drop-in for <c>ImGui.Checkbox</c>: pill track, sliding thumb, clickable label on the right
    /// ("##id" hides it). The track takes the tone color when on.
    /// </summary>
    /// <returns>True on the frame the value changes.</returns>
    public static bool Toggle(string label, ref bool value, ImUiTone tone = ImUiTone.Primary, bool enabled = true, string? tooltip = null) {
        var style = ImGui.GetStyle();
        var drawList = ImGui.GetWindowDrawList();
        var track = ToggleTrackSize;
        var frameHeight = ImGui.GetFrameHeight();
        var text = VisibleLabel(label);
        var textWidth = text.Length > 0 ? style.ItemInnerSpacing.X + ImGui.CalcTextSize(text).X : 0f;

        var min = ImGui.GetCursorScreenPos();
        var id = ImGui.GetID(label);
        var changed = false;
        // hit area covers track and label, like a checkbox
        if (ImGui.InvisibleButton(label, new Vector2(track.X + textWidth, frameHeight)) && enabled) {
            value = !value;
            changed = true;
        }
        var hovered = enabled && ImGui.IsItemHovered();
        var held = enabled && ImGui.IsItemActive();
        if (hovered) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);

        var progress = AnimateToggle(id, value);
        // style alpha: also dimmed inside ImRaii.Disabled (TextColor and WindowBg already carry it)
        var styleAlpha = ImGui.GetStyle().Alpha;
        var dim = enabled ? 1f : DisabledAlpha;

        // track
        var trackMin = new Vector2(min.X, min.Y + (frameHeight - track.Y) * 0.5f);
        var trackMax = trackMin + track;
        var radius = track.Y * 0.5f;
        var on = ToneColor(tone);
        on.W *= styleAlpha;
        var offFill = TextColor(hovered ? 0.18f : 0.12f);
        var fill = Vector4.Lerp(offFill, on with { W = on.W * (hovered ? 0.85f : 1f) }, progress);
        drawList.AddRectFilled(trackMin, trackMax, U32(fill, dim), radius);
        if (progress < 1f)
            drawList.AddRect(trackMin, trackMax, U32(TextColor(BorderStrongAlpha), (1f - progress) * dim), radius);

        // thumb: muted when off, window background (contrast on the tone) when on
        var inset = 3f * Scale;
        var thumbRadius = radius - inset + (held ? 1f * Scale : 0f);
        var thumbX = float.Lerp(trackMin.X + radius, trackMax.X - radius, progress);
        var offThumb = TextColor(0.65f);
        var onThumb = ImGui.ColorConvertU32ToFloat4(ImGui.GetColorU32(ImGuiCol.WindowBg)) with { W = styleAlpha };
        drawList.AddCircleFilled(new Vector2(thumbX, trackMin.Y + radius), thumbRadius, U32(Vector4.Lerp(offThumb, onThumb, progress), dim), 20);

        // label
        if (text.Length > 0) {
            var textPos = new Vector2(trackMax.X + style.ItemInnerSpacing.X, min.Y + style.FramePadding.Y);
            drawList.AddText(textPos, U32(TextColor(), dim), text);
        }

        if (tooltip != null) ToolTip(tooltip);
        return changed;
    }

    private static float AnimateToggle(uint id, bool value) {
        var target = value ? 1f : 0f;
        if (!ToggleProgress.TryGetValue(id, out var progress)) {
            // first draw: no animation
            if (ToggleProgress.Count > 1024) ToggleProgress.Clear();
            ToggleProgress[id] = target;
            return target;
        }
        if (progress == target) return target;

        var step = ImGui.GetIO().DeltaTime / ToggleAnimationSeconds;
        progress = target > progress ? MathF.Min(target, progress + step) : MathF.Max(target, progress - step);
        ToggleProgress[id] = progress;
        return progress * progress * (3f - 2f * progress); // smoothstep
    }
}
