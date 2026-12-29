using System;
using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Formations;

namespace MasterOfPuppets;

internal enum RouteDrawingResult {
    Drawing,
    Done,
    Cancelled,
}

/// <summary>
/// Draws a new route on the ground: each click adds a point, and holding the button draws freehand. The points stay
/// where they were drawn, also when the character moves or turns meanwhile.
/// </summary>
internal sealed class RouteWorldDrawer {
    private const string OverlayWindowName = "##MopRouteDrawOverlay";
    private const string ToolbarWindowName = "Draw path###MopRouteDraw";
    private const uint ColorPoint = 0xFFFF9933; // ABGR: light blue
    private const uint ColorOrigin = 0xFF33DDFF; // yellow
    private const uint ColorLine = 0xE0FFFFFF;
    private const uint ColorNext = 0x90FFFFFF;

    private readonly WorldClickPicker _keys;
    private readonly RouteDrawing _drawing = new();

    public RouteWorldDrawer(WorldClickPicker keys) {
        _keys = keys;
    }

    public bool IsDrawing { get; private set; }

    /// <summary>The drawn points, in the world and in order.</summary>
    public IReadOnlyList<Vector3> Points => _drawing.Points;

    public void Begin() {
        _drawing.Clear();
        IsDrawing = true;
    }

    public void End() {
        _drawing.Clear();
        IsDrawing = false;
    }

    /// <summary>One frame of drawing.</summary>
    public RouteDrawingResult Draw(Vector3 origin) {
        _keys.CaptureKeys();
        var typing = ImGui.GetIO().WantTextInput;
        if (_keys.EscapePressed)
            return RouteDrawingResult.Cancelled;
        if (_keys.BackspacePressed && !typing)
            _drawing.Undo();

        var mouse = HandleMouse();
        DrawRoute(origin, mouse);
        return DrawToolbar();
    }

    /// <returns>The ground under the mouse, null when it is not over the world.</returns>
    private Vector3? HandleMouse() {
        var viewport = ImGui.GetMainViewport();
        var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoBackground
            | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBringToFrontOnFocus;
        // the game gets the mouse back, for the camera
        if (ImGui.GetIO().KeyCtrl && !_drawing.InStroke)
            flags |= ImGuiWindowFlags.NoInputs;

        Vector3? ground = null;
        ImGui.SetNextWindowPos(viewport.Pos);
        ImGui.SetNextWindowSize(viewport.Size);
        if (ImGui.Begin(OverlayWindowName, flags)) {
            var hovered = ImGui.IsWindowHovered();
            if ((hovered || _drawing.InStroke) && WorldPositionPicker.TryScreenToWorld(ImGui.GetMousePos(), out var world))
                ground = world;

            if (_drawing.InStroke && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
                _drawing.EndStroke();
            else if (_drawing.InStroke && ground is { } next)
                _drawing.ContinueStroke(next);
            else if (hovered && ground is { } start && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                _drawing.BeginStroke(start);
        }
        ImGui.End();
        return ground;
    }

    private void DrawRoute(Vector3 origin, Vector3? mouse) {
        var draw = WorldOverlayDraw.Begin();
        if (!draw.IsValid)
            return;

        draw.Circle(origin, 0.35f, ColorOrigin, 2f, 20);
        if (_drawing.Points.Count == 0)
            return;

        draw.Polyline([.. _drawing.Points], ColorLine);
        // the way to the mouse, and from the end back to the start
        var last = _drawing.Points[^1];
        if (!_drawing.InStroke && mouse is { } next) {
            draw.DashedLine(last, next, ColorNext);
            last = next;
        }
        draw.DashedLine(last, _drawing.Points[0], ColorNext);
        if (!_drawing.InStroke)
            draw.DirectionArrows([.. _drawing.Points], ColorLine);

        // no numbers during a freehand stroke, which has many more points until it ends
        for (var i = 0; i < _drawing.Points.Count && !_drawing.InStroke; i++) {
            draw.Circle(_drawing.Points[i], 0.2f, ColorPoint, 2f, 16);
            draw.Text(_drawing.Points[i], (i + 1).ToString(), 0xFFFFFFFF, new Vector2(0f, -ImGui.GetTextLineHeight()));
        }
    }

    private RouteDrawingResult DrawToolbar() {
        var open = true;
        var result = RouteDrawingResult.Drawing;
        var viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos + new Vector2(viewport.Size.X * 0.5f, 80f * ImGuiHelpers.GlobalScale), ImGuiCond.Appearing, new Vector2(0.5f, 0f));
        if (ImGui.Begin(ToolbarWindowName, ref open, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings)) {
            ImGui.TextUnformatted("Click the ground: add the next point. Hold and drag: draw freehand.");
            ImGui.TextUnformatted("Hold Ctrl: use the mouse for the camera. Backspace: undo. Esc: cancel.");
            ImGui.TextUnformatted("The path closes by itself, from the last point back to the first.");
            ImGui.Separator();
            using (ImRaii.Disabled(_drawing.InStroke || _drawing.Points.Count < 2)) {
                if (ImGui.Button("Done##routeDrawDone"))
                    result = RouteDrawingResult.Done;
            }
            ImGui.SameLine();
            using (ImRaii.Disabled(_drawing.Points.Count == 0)) {
                if (ImGui.Button("Undo##routeDrawUndo"))
                    _drawing.Undo();
                ImGui.SameLine();
                if (ImGui.Button("Clear##routeDrawClear"))
                    _drawing.Clear();
            }
            ImGui.SameLine();
            if (ImGui.Button("Cancel##routeDrawCancel"))
                result = RouteDrawingResult.Cancelled;
            ImGui.SameLine();
            ImGui.TextDisabled(_drawing.IsFull ? $"{RouteDrawing.MaxPoints} points: no more fit" : $"{_drawing.Points.Count} point(s)");
        }
        ImGui.End();
        return open ? result : RouteDrawingResult.Cancelled;
    }
}
