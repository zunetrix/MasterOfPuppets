using System;
using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace MasterOfPuppets.Formations;

/// <summary>
/// Draws the Auto Formation in the world while its page is open (also when the page window is collapsed),
/// and runs the "click in the world" pick: a transparent full-screen window takes the click, so the game does
/// not get it (it would change the target).
/// </summary>
internal sealed class AutoFormationPreviewRenderer : IDisposable {
    private const uint ColorShape = 0xA0FFFFFF;
    private const uint ColorAssigned = 0xFFFF9933;   // ABGR: light blue
    private const uint ColorEmpty = 0xFF909090;
    private const uint ColorCenter = 0xFFFF66CC;     // magenta
    private const uint ColorAnchor = 0xFF33DDFF;     // yellow
    private const uint ColorLine = 0xB0FFFFFF;
    private const uint FillAssigned = 0x40FF9933;
    private const uint FillEmpty = 0x30909090;
    private const uint FillCenter = 0x40FF66CC;
    private const string PickWindowName = "##MopAutoFormationPick";

    private readonly AutoFormationController _controller;

    // ground height under each slot, keyed by its rounded XZ (the plan is recomputed every frame)
    private readonly Dictionary<(int, int, int), Vector3> _groundCache = [];

    public AutoFormationPreviewRenderer(AutoFormationController controller) {
        _controller = controller;
        DalamudApi.PluginInterface.UiBuilder.Draw += Draw;
    }

    public void Dispose() {
        DalamudApi.PluginInterface.UiBuilder.Draw -= Draw;
    }

    private void Draw() {
        if (!DalamudApi.ClientState.IsLoggedIn || DalamudApi.ObjectTable.LocalPlayer == null) {
            _controller.PickingPosition = false;
            return;
        }

        if (_controller.PickingPosition)
            DrawPickWindow();

        var settings = _controller.Settings;
        if (!_controller.PageOpen || !settings.ShowPreview)
            return;

        var snapshot = _controller.Refresh();
        if (snapshot == null)
            return;

        var draw = WorldOverlayDraw.Begin();
        if (!draw.IsValid)
            return;

        if (_groundCache.Count > 512)
            _groundCache.Clear();

        var positions = new Vector3[snapshot.Slots.Count];
        for (var i = 0; i < positions.Length; i++)
            positions[i] = settings.PreviewGroundSnap ? Ground(snapshot.Slots[i].Position) : snapshot.Slots[i].Position;

        DrawContour(draw, settings.Shape, snapshot, positions);

        // anchor
        var anchor = settings.PreviewGroundSnap ? Ground(snapshot.AnchorPosition) : snapshot.AnchorPosition;
        draw.Line(anchor + new Vector3(-0.4f, 0, 0), anchor + new Vector3(0.4f, 0, 0), ColorAnchor, 2f);
        draw.Line(anchor + new Vector3(0, 0, -0.4f), anchor + new Vector3(0, 0, 0.4f), ColorAnchor, 2f);
        draw.Arrow(anchor + FormationMath.RotateOffset(new Vector3(0, 0, 1.2f), snapshot.FrameRotation), snapshot.FrameRotation, 0.6f, ColorAnchor, 2f);

        for (var i = 0; i < snapshot.Slots.Count; i++) {
            var slot = snapshot.Slots[i];
            var pos = positions[i];
            var (outline, fill) = slot.IsCenter
                ? (ColorCenter, FillCenter)
                : slot.Cid != 0 ? (ColorAssigned, FillAssigned) : (ColorEmpty, FillEmpty);

            if (settings.PreviewAssignmentLines && slot.CurrentPosition is { } current
                && Vector3.DistanceSquared(current, pos) > 0.25f)
                draw.DashedLine(current, pos, ColorLine, 1.5f);

            draw.FilledCircle(pos, 0.45f, fill);
            draw.Circle(pos, 0.45f, outline, 2f, 20);
            draw.Arrow(pos, slot.Rotation, 0.7f, outline, 2f);

            var label = slot.IsCenter ? "C" : (slot.Index + (snapshot.Slots[0].IsCenter ? 0 : 1)).ToString();
            draw.Text(pos, label, 0xFFFFFFFF);
            if (slot.Cid != 0)
                draw.Text(pos, slot.Name, outline, new Vector2(0, 16f * ImGuiHelpers.GlobalScale));
        }
    }

    private static void DrawContour(WorldOverlayDraw draw, AutoFormationShape shape, AutoFormationSnapshot snapshot, Vector3[] positions) {
        var ringStart = snapshot.Slots.Count > 0 && snapshot.Slots[0].IsCenter ? 1 : 0;
        var ring = positions.AsSpan(ringStart);
        if (ring.Length < 2)
            return;

        switch (shape.Type) {
            case FormationShapeType.Circle:
            case FormationShapeType.RingWithCenter:
                draw.Circle(snapshot.AnchorPosition with { Y = ring[0].Y }, MathF.Max(0.1f, Vector2.Distance(
                    new Vector2(snapshot.AnchorPosition.X, snapshot.AnchorPosition.Z),
                    new Vector2(ring[0].X, ring[0].Z))), ColorShape, 1.5f, 64);
                break;
            case FormationShapeType.Polygon:
            case FormationShapeType.Rectangle:
            case FormationShapeType.Star:
            case FormationShapeType.StarPolygon:
            case FormationShapeType.Heart:
            case FormationShapeType.Ellipse:
            case FormationShapeType.Rose:
            case FormationShapeType.Hypotrochoid:
            case FormationShapeType.Lissajous:
            case FormationShapeType.FigureEight:
                if (ring.Length >= 3)
                    draw.PolylineClosed(ring, ColorShape, 1.5f);
                break;
            case FormationShapeType.Line:
            case FormationShapeType.StaggeredLine:
            case FormationShapeType.Zigzag:
            case FormationShapeType.SineWave:
            case FormationShapeType.Arc:
            case FormationShapeType.Spiral:
            case FormationShapeType.LogarithmicSpiral:
            case FormationShapeType.Chevron:
                for (var i = 0; i < ring.Length - 1; i++)
                    draw.Line(ring[i], ring[i + 1], ColorShape, 1.5f);
                break;
        }
    }

    private Vector3 Ground(Vector3 position) {
        var key = ((int)MathF.Round(position.X * 10f), (int)MathF.Round(position.Y), (int)MathF.Round(position.Z * 10f));
        if (_groundCache.TryGetValue(key, out var ground))
            return ground;
        WorldPositionPicker.TryGetGround(position, out ground);
        _groundCache[key] = ground;
        return ground;
    }

    private void DrawPickWindow() {
        var viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos);
        ImGui.SetNextWindowSize(viewport.Size);
        ImGui.SetNextWindowBgAlpha(0f);
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings
            | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoNav;
        if (ImGui.Begin(PickWindowName, flags)) {
            var mouse = ImGui.GetMousePos();
            var dl = ImGui.GetForegroundDrawList(viewport);
            var hint = _controller.Settings.StartOnPick
                ? "Click the ground to move the Auto Formation there  (right click / Esc: stop)"
                : "Click the ground for the Auto Formation anchor  (right click / Esc: cancel)";
            var textPos = mouse + new Vector2(18f, 18f) * ImGuiHelpers.GlobalScale;
            dl.AddRectFilled(textPos - new Vector2(4, 2), textPos + ImGui.CalcTextSize(hint) + new Vector2(4, 2), 0xC0000000, 4f);
            dl.AddText(textPos, 0xFFFFFFFF, hint);

            // the preview is drawn around the ground under the mouse
            _controller.HoverPosition = ImGui.IsWindowHovered() && WorldPositionPicker.TryScreenToWorld(mouse, out var hover) ? hover : null;

            if (ImGui.IsMouseClicked(ImGuiMouseButton.Right) || ImGui.IsKeyPressed(ImGuiKey.Escape)) {
                _controller.PickingPosition = false;
            } else if (ImGui.IsWindowHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Left)) {
                // Start on click: execute there and keep picking until cancelled
                var keepPicking = false;
                if (WorldPositionPicker.TryScreenToWorld(mouse, out var picked)) {
                    _controller.SetFixedPosition(picked);
                    if (_controller.Settings.StartOnPick) {
                        _controller.Execute();
                        keepPicking = true;
                    }
                }
                if (!keepPicking)
                    _controller.PickingPosition = false;
            }
        }
        ImGui.End();
    }
}
