using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

using MasterOfPuppets.Formations;
using MasterOfPuppets.Movement;

namespace MasterOfPuppets;

/// <summary>
/// Draws the points of a generated route in the world and lets the user drag, add and remove them there. Works on the
/// formation it is given; one of its points is the origin, where the current character stands.
/// </summary>
internal sealed class RouteWorldEditor {
    private const string OverlayWindowName = "##MopRouteEditorOverlay";
    private const string ToolbarWindowName = "Edit points###MopRouteEditor";
    private const float GrabDistance = 16f;
    private const uint ColorAssigned = 0xFFFF9933; // ABGR: light blue
    private const uint ColorFree = 0xFFCCCCCC;
    private const uint ColorOrigin = 0xFF33DDFF;   // yellow
    private const uint ColorHovered = 0xFF55FF55;
    private const uint ColorLine = 0xB0FFFFFF;

    private readonly GroundHeightCache _groundHeights = new();
    private Formation? _initial;
    private int _initialOriginIndex;
    private int _dragging = -1;
    private int _hovered = -1;

    public bool IsEditing => _initial != null;

    public void Begin(Formation route, int originIndex) {
        _initial = route.Clone();
        _initialOriginIndex = originIndex;
        _dragging = _hovered = -1;
    }

    public void End() {
        _initial = null;
        _dragging = _hovered = -1;
    }

    /// <summary>Draws the points in the order they are visited: each one leads to the one <paramref name="step"/> after it.</summary>
    public void DrawRoute(Formation route, int originIndex, int step, Vector3 origin, float rotation) {
        var draw = WorldOverlayDraw.Begin();
        if (!draw.IsValid || !route.Points.IndexExists(originIndex))
            return;

        var destinations = Enumerable.Range(0, route.Points.Count).Where(i => i != originIndex).ToList();
        var positions = route.Points.Select(point => WorldPosition(route, originIndex, point, origin, rotation)).ToArray();
        if (destinations.Count > 1 && Math.Max(1, step) % destinations.Count is var stride and > 0) {
            // in the order they are walked; a stride may leave points for another round
            var left = Enumerable.Range(0, destinations.Count).ToHashSet();
            for (var start = 0; start < destinations.Count; start++) {
                var round = new List<Vector3>();
                for (var i = start; left.Remove(i); i = (i + stride) % destinations.Count)
                    round.Add(positions[destinations[i]]);
                draw.Polyline(round.ToArray(), ColorLine, 1.5f, closed: true);
                draw.DirectionArrows(round.ToArray(), ColorLine, closed: true);
            }
        }

        for (var i = 0; i < positions.Length; i++) {
            var color = i == _hovered || i == _dragging ? ColorHovered
                : i == originIndex ? ColorOrigin
                : IsAssigned(route.Points[i]) ? ColorAssigned : ColorFree;
            draw.Circle(positions[i], 0.35f, color, 2f, 20);
            draw.Text(positions[i], (i + 1).ToString(), 0xFFFFFFFF);
        }
    }

    /// <summary>One frame of editing. Returns false when the user is done.</summary>
    public bool DrawEditor(ref Formation route, ref int originIndex, Vector3 origin, float rotation) {
        if (_initial == null)
            return false;

        HandleMouse(route, ref originIndex, origin, rotation);
        return DrawToolbar(ref route, ref originIndex);
    }

    private void HandleMouse(Formation route, ref int originIndex, Vector3 origin, float rotation) {
        var io = ImGui.GetIO();
        var viewport = ImGui.GetMainViewport();
        if (_dragging < 0)
            _hovered = FindPointUnderMouse(route, originIndex, origin, rotation);

        // the game keeps the mouse, for the camera, unless there is something to do with it here
        var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoBackground
            | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBringToFrontOnFocus;
        if (_hovered < 0 && _dragging < 0 && !io.KeyShift && !io.KeyCtrl)
            flags |= ImGuiWindowFlags.NoInputs;

        ImGui.SetNextWindowPos(viewport.Pos);
        ImGui.SetNextWindowSize(viewport.Size);
        if (ImGui.Begin(OverlayWindowName, flags)) {
            var overWorld = ImGui.IsWindowHovered();
            if (_dragging >= 0) {
                if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
                    _dragging = -1;
                else if (WorldPositionPicker.TryScreenToWorld(ImGui.GetMousePos(), out var ground))
                    route.Points[_dragging].Offset = FormationOffset(route, originIndex, ground, origin, rotation);
            } else if (overWorld) {
                if (io.MouseWheel != 0f && io.KeyShift)
                    RouteEditing.Rotate(route, originIndex, -io.MouseWheel * 5f);
                else if (io.MouseWheel != 0f && io.KeyCtrl)
                    RouteEditing.Scale(route, originIndex, MathF.Pow(1.05f, io.MouseWheel));
                else if (ImGui.IsMouseClicked(ImGuiMouseButton.Left) && _hovered >= 0)
                    _dragging = _hovered;
                else if (ImGui.IsMouseClicked(ImGuiMouseButton.Left) && io.KeyShift
                    && WorldPositionPicker.TryScreenToWorld(ImGui.GetMousePos(), out var ground))
                    RouteEditing.Insert(route, ref originIndex, FormationOffset(route, originIndex, ground, origin, rotation));
                else if (ImGui.IsMouseClicked(ImGuiMouseButton.Right) && _hovered >= 0 && !IsAssigned(route.Points[_hovered])) {
                    RouteEditing.Remove(route, ref originIndex, _hovered);
                    _hovered = -1;
                }
            }
        }
        ImGui.End();
    }

    private bool DrawToolbar(ref Formation route, ref int originIndex) {
        var keepEditing = true;
        var viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos + new Vector2(viewport.Size.X * 0.5f, 80f * ImGuiHelpers.GlobalScale), ImGuiCond.Appearing, new Vector2(0.5f, 0f));
        if (ImGui.Begin(ToolbarWindowName, ref keepEditing, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings)) {
            ImGui.TextUnformatted("Drag a point to move it.");
            ImGui.TextUnformatted("Shift + click the ground: add a point to the nearest stretch.");
            ImGui.TextUnformatted("Right click a grey point: remove it (blue ones are where a character starts).");
            ImGui.TextUnformatted("Shift + wheel: rotate everything. Ctrl + wheel: size.");
            ImGui.Separator();
            if (ImGui.Button("Done##routeDone"))
                keepEditing = false;
            ImGui.SameLine();
            if (ImGui.Button("Undo all##routeReset")) {
                route = _initial!.Clone();
                originIndex = _initialOriginIndex;
                _dragging = _hovered = -1;
            }
        }
        ImGui.End();
        return keepEditing;
    }

    private int FindPointUnderMouse(Formation route, int originIndex, Vector3 origin, float rotation) {
        var draw = WorldOverlayDraw.Begin();
        if (!draw.IsValid)
            return -1;

        var mouse = ImGui.GetMousePos();
        var best = -1;
        var bestDistance = GrabDistance * ImGuiHelpers.GlobalScale;
        for (var i = 0; i < route.Points.Count; i++) {
            if (i == originIndex || !draw.Project(WorldPosition(route, originIndex, route.Points[i], origin, rotation), out var screen))
                continue;
            var distance = Vector2.Distance(mouse, screen);
            if (distance < bestDistance)
                (best, bestDistance) = (i, distance);
        }
        return best;
    }

    private Vector3 WorldPosition(Formation route, int originIndex, FormationPoint point, Vector3 origin, float rotation) =>
        _groundHeights.Snap(FormationMath.GetMopRelativeWorld(route.Points[originIndex], point, origin, rotation).Position);

    private static Vector3 FormationOffset(Formation route, int originIndex, Vector3 world, Vector3 origin, float rotation) {
        var originOffset = route.Points[originIndex].Offset;
        var (offset, _) = FormationMath.ToMopRelative(world, 0f, origin, rotation);
        return (originOffset + offset) with { Y = originOffset.Y };
    }

    private static bool IsAssigned(FormationPoint point) => point.Cids.Count > 0 || point.GroupIds.Count > 0;
}

/// <summary>Changes to the points of a route, visited in order and back to the first, around one of them: the origin.</summary>
internal static class RouteEditing {
    /// <summary>Adds a point to the stretch of the route it is closest to.</summary>
    public static void Insert(Formation route, ref int originIndex, Vector3 offset) {
        var origin = originIndex;
        var destinations = Enumerable.Range(0, route.Points.Count).Where(i => i != origin).ToList();
        var index = route.Points.Count;
        var best = float.MaxValue;
        // from the last one: on a tie the point goes to the end
        for (var i = destinations.Count - 1; i >= 0; i--) {
            var distance = DistanceToSegment(offset, route.Points[destinations[i]].Offset, route.Points[destinations[(i + 1) % destinations.Count]].Offset);
            if (distance < best - 0.0001f)
                (best, index) = (distance, destinations[i] + 1);
        }

        route.Points.Insert(index, new FormationPoint { Offset = offset });
        if (index <= originIndex)
            originIndex++;
    }

    public static void Remove(Formation route, ref int originIndex, int index) {
        if (index == originIndex)
            return;
        route.Points.RemoveAt(index);
        if (index < originIndex)
            originIndex--;
    }

    public static void Rotate(Formation route, int originIndex, float degrees) {
        var origin = route.Points[originIndex].Offset;
        for (var i = 0; i < route.Points.Count; i++) {
            if (i == originIndex)
                continue;
            var point = route.Points[i];
            point.Offset = origin + FormationMath.RotateOffset(point.Offset - origin, degrees * Angle.DegToRad);
            point.Angle = FormationMath.NormalizeDegrees(point.Angle + degrees);
        }
    }

    public static void Scale(Formation route, int originIndex, float factor) {
        var origin = route.Points[originIndex].Offset;
        foreach (var point in route.Points)
            point.Offset = origin + (point.Offset - origin) * factor;
    }

    internal static float DistanceToSegment(Vector3 point, Vector3 from, Vector3 to) {
        var (p, a, b) = (new Vector2(point.X, point.Z), new Vector2(from.X, from.Z), new Vector2(to.X, to.Z));
        var leg = b - a;
        var progress = leg == Vector2.Zero ? 0f : Math.Clamp(Vector2.Dot(p - a, leg) / leg.LengthSquared(), 0f, 1f);
        return Vector2.Distance(p, a + leg * progress);
    }
}
