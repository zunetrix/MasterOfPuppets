using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Graphics.Kernel;

using MasterOfPuppets.Formations;

namespace MasterOfPuppets;

/// <summary>
/// Draws world-space shapes on an ImGui draw list. Lines are clipped against the camera's near plane, so a line
/// with one end behind the camera is cut instead of disappearing or flipping across the screen.
/// Create one per frame with <see cref="Begin"/>.
/// </summary>
internal readonly unsafe struct WorldOverlayDraw {
    private const float NearW = 0.1f;
    private const uint OutlineColor = 0xC0000000;
    private const float OutlineThickness = 1f;

    private readonly ImDrawListPtr _drawList;
    private readonly Matrix4x4 _viewProjection;
    private readonly Vector2 _size;
    private readonly Vector2 _origin;

    public bool IsValid { get; }

    private WorldOverlayDraw(ImDrawListPtr drawList, Matrix4x4 viewProjection, Vector2 size, Vector2 origin) {
        _drawList = drawList;
        _viewProjection = viewProjection;
        _size = size;
        _origin = origin;
        IsValid = true;
    }

    /// <summary>Reads the camera matrix for this frame; draws on the main viewport's background list by default.</summary>
    public static WorldOverlayDraw Begin(ImDrawListPtr? drawList = null) {
        var control = Control.Instance();
        var device = Device.Instance();
        if (control == null || device == null)
            return default;

        return new WorldOverlayDraw(
            drawList ?? ImGui.GetBackgroundDrawList(ImGui.GetMainViewport()),
            control->ViewProjectionMatrix,
            new Vector2(device->Width, device->Height),
            ImGuiHelpers.MainViewport.Pos);
    }

    /// <summary>Screen position of a world point; false when it is behind the camera.</summary>
    public bool Project(Vector3 world, out Vector2 screen) {
        var clip = Vector4.Transform(new Vector4(world, 1f), _viewProjection);
        if (clip.W < NearW) {
            screen = default;
            return false;
        }
        screen = ToScreen(clip);
        return true;
    }

    /// <summary>Line with a dark edge on each side, so it can be seen on bright ground.</summary>
    public void Line(Vector3 a, Vector3 b, uint color, float thickness = 2f) => Polyline([a, b], color, thickness);

    /// <summary>Connected lines. The dark edges go first, so the edge of one line never covers the next one.</summary>
    public void Polyline(ReadOnlySpan<Vector3> points, uint color, float thickness = 2f, bool closed = false) {
        if (!IsValid)
            return;
        var count = closed ? points.Length : points.Length - 1;
        for (var i = 0; i < count; i++) {
            if (ProjectLine(points[i], points[(i + 1) % points.Length], out var from, out var to))
                DrawEdges(from, to, thickness);
        }
        for (var i = 0; i < count; i++) {
            if (ProjectLine(points[i], points[(i + 1) % points.Length], out var from, out var to))
                _drawList.AddLine(from, to, color, thickness);
        }
    }

    // beside the line and not under it: a dark line below would darken the translucent colors
    private void DrawEdges(Vector2 from, Vector2 to, float thickness) {
        var length = Vector2.Distance(from, to);
        if (length < 0.01f)
            return;
        var direction = (to - from) / length;
        var side = new Vector2(-direction.Y, direction.X) * ((thickness + OutlineThickness) * 0.5f);
        _drawList.AddLine(from + side, to + side, OutlineColor, OutlineThickness);
        _drawList.AddLine(from - side, to - side, OutlineColor, OutlineThickness);
    }

    private bool ProjectLine(Vector3 a, Vector3 b, out Vector2 from, out Vector2 to) {
        from = to = default;
        var ca = Vector4.Transform(new Vector4(a, 1f), _viewProjection);
        var cb = Vector4.Transform(new Vector4(b, 1f), _viewProjection);
        if (ca.W < NearW && cb.W < NearW)
            return false;

        // cut the part behind the near plane
        if (ca.W < NearW)
            ca = Vector4.Lerp(ca, cb, (NearW - ca.W) / (cb.W - ca.W));
        else if (cb.W < NearW)
            cb = Vector4.Lerp(cb, ca, (NearW - cb.W) / (ca.W - cb.W));

        from = ToScreen(ca);
        to = ToScreen(cb);
        return true;
    }

    public void DashedLine(Vector3 a, Vector3 b, uint color, float thickness = 1.5f, float dash = 0.4f, float gap = 0.3f) {
        var length = Vector3.Distance(a, b);
        if (length < 0.01f) return;
        var dir = (b - a) / length;
        for (var t = 0f; t < length; t += dash + gap)
            Line(a + dir * t, a + dir * MathF.Min(t + dash, length), color, thickness);
    }

    /// <summary>Circle lying on the XZ plane at <paramref name="center"/>'s height.</summary>
    public void Circle(Vector3 center, float radius, uint color, float thickness = 2f, int segments = 48) {
        if (radius <= 0f) return;
        Span<Vector3> points = stackalloc Vector3[segments];
        for (var i = 0; i < segments; i++) {
            var a = MathF.Tau * i / segments;
            points[i] = center + new Vector3(MathF.Cos(a) * radius, 0f, MathF.Sin(a) * radius);
        }
        Polyline(points, color, thickness, closed: true);
    }

    /// <summary>Filled disc on the XZ plane; skipped while any part of it is behind the camera.</summary>
    public void FilledCircle(Vector3 center, float radius, uint color, int segments = 24) {
        if (!IsValid || radius <= 0f) return;
        Span<Vector2> points = stackalloc Vector2[segments];
        for (var i = 0; i < segments; i++) {
            var a = MathF.Tau * i / segments;
            if (!Project(center + new Vector3(MathF.Cos(a) * radius, 0f, MathF.Sin(a) * radius), out points[i]))
                return;
        }
        _drawList.AddConvexPolyFilled(ref points[0], segments, color);
    }

    /// <summary>The formation arrow (tip towards <paramref name="rotation"/>), <paramref name="size"/> yalms long.</summary>
    public void Arrow(Vector3 position, float rotation, float size, uint color, float thickness = 2f) {
        var half = size * 0.5f;
        Span<Vector3> points = stackalloc Vector3[FormationWidget.ArrowVertices3D.Length];
        for (var i = 0; i < points.Length; i++)
            points[i] = FormationMath.RotateOffset(FormationWidget.ArrowVertices3D[i] * half, rotation) + position;
        Polyline(points, color, thickness, closed: true);
    }

    /// <summary>Small arrows along connected lines, at the same distance from each other, to show which way they go.</summary>
    public void DirectionArrows(ReadOnlySpan<Vector3> points, uint color, bool closed = false) {
        const float spacing = 2.5f;
        var next = spacing * 0.5f;
        var count = closed ? points.Length : points.Length - 1;
        for (var i = 0; i < count; i++)
            LegArrows(points[i], points[(i + 1) % points.Length], color, spacing, ref next);
    }

    private void LegArrows(Vector3 from, Vector3 to, uint color, float spacing, ref float next) {
        var length = Vector3.Distance(from, to);
        for (; next < length; next += spacing)
            Arrow(Vector3.Lerp(from, to, next / length), MathF.Atan2(to.X - from.X, to.Z - from.Z), 0.45f, color, 1.5f);
        next -= length;
    }

    /// <summary>Text centered on the world point (plus a pixel offset), with a dark outline for readability.</summary>
    public void Text(Vector3 position, string text, uint color, Vector2 pixelOffset = default) {
        if (!IsValid || string.IsNullOrEmpty(text) || !Project(position, out var screen))
            return;
        var pos = screen + pixelOffset - ImGui.CalcTextSize(text) * 0.5f;
        _drawList.AddText(pos + new Vector2(1, 1), OutlineColor, text);
        _drawList.AddText(pos + new Vector2(-1, -1), OutlineColor, text);
        _drawList.AddText(pos, color, text);
    }

    private Vector2 ToScreen(Vector4 clip) {
        var ndc = new Vector2(clip.X / clip.W, clip.Y / clip.W);
        return new Vector2(
            0.5f * _size.X * (ndc.X + 1f) + _origin.X,
            0.5f * _size.Y * (1f - ndc.Y) + _origin.Y);
    }
}
