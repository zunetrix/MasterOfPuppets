using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Bindings.ImPlot;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Extensions;
using MasterOfPuppets.Extensions.Dalamud;
using MasterOfPuppets.Formations;
using MasterOfPuppets.Movement;

namespace MasterOfPuppets;

internal partial class FormationWidget {
    private void DrawMiddlePanel() {
        var formation = SelectedFormation;

        DrawToolbar(formation);

        if (formation == null) {
            ImUi.TextMuted("Select or create a formation on the left");
            return;
        }

        DrawPlot(formation);

        if (_worldOverlay) DrawWorldOverlay(formation);
    }

    private void DrawToolbar(Formation? formation) {
        using (ImRaii.Disabled(formation == null)) {
            if (ImUi.IconButton(FontAwesomeIcon.DrawPolygon, "##FormationGenerate", "Generate a shape (circle, polygon, rows...)"))
                ImGui.OpenPopup(ShapeModalId);

            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.PeopleGroup, "##FormationFromParty", "From party: one point per party member where they stand now, relative to the party leader") && formation != null)
                SnapshotParty(formation);

            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.UsersViewfinder, "##FormationFromGroup", "From group: one point per visible character of a group, in group order, relative to you"))
                ImGui.OpenPopup("##FormationFromGroupMenu");
        }
        DrawFromGroupMenu(formation);
        DrawShapeGeneratorModal(formation);

        ImGui.SameLine();
        using (ImRaii.Disabled(!CanUndo)) {
            if (ImUi.IconButton(FontAwesomeIcon.Undo, "##FormationUndo", $"Undo (Ctrl+Z) {_history.UndoCount}"))
                Undo();
        }
        ImGui.SameLine();
        using (ImRaii.Disabled(!CanRedo)) {
            if (ImUi.IconButton(FontAwesomeIcon.Redo, "##FormationRedo", $"Redo (Ctrl+Y / Ctrl+Shift+Z) {_history.RedoCount}"))
                Redo();
        }

        ImGui.SameLine();
        ImGui.Checkbox("World##fiwov", ref _worldOverlay);
        ImUi.ToolTip("Draw the formation in the world, around the selected anchor (right click for options)");
        using (var popup = ImUi.ContextMenu("##fiwovmenu")) {
            if (popup) DrawWorldOverlayOptions();
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(46 * Scale);
        ImGui.DragFloat("##mszpi", ref _arrowSize, 0.01f, 0.1f, 3f, "%.2f");
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) _arrowSize = 0.5f;
        ImUi.ToolTip("Arrow size in the plot. Right click to reset");

        ImGui.SameLine();
        ImUi.HelpMarker("""
            Shift+click: add a point
            Drag: move (Ctrl: snap to 1 y, Shift: snap to 0.25 y)
            Alt+drag: turn the point
            Ctrl+Z / Ctrl+Y: undo / redo
            """);
    }

    private void DrawFromGroupMenu(Formation? formation) {
        using var popup = ImRaii.Popup("##FormationFromGroupMenu");
        if (!popup || formation == null) return;

        ImUi.TextMuted("Capture positions of the group");
        ImGui.Checkbox("Append to existing points##fromgroupappend", ref _appendMode);
        ImGui.Separator();
        if (_config.CidsGroups.Count == 0)
            ImUi.TextMuted("No group yet (create groups on the Characters page)");
        foreach (var group in _config.CidsGroups) {
            if (ImGui.Selectable($"{group.Name}  ({group.Cids.Count})##fromgroup_{group.Name}")) {
                SnapshotGroup(formation, group);
                ImGui.CloseCurrentPopup();
            }
        }
    }

    private void DrawPlot(Formation formation) {
        float limit = 8f;
        if (formation.Points.Count > 0) {
            float max = formation.Points.Max(p => MathF.Max(MathF.Abs(p.Offset.X), MathF.Abs(p.Offset.Z)));
            if (float.IsFinite(max)) limit = MathF.Max(max + 3f, 8f);
        }

        // Always set axis limits - ImPlotCond.Once only applies once per plot lifetime,
        // so it respects user zoom after the first frame but resets when formation changes
        ImPlot.SetNextAxisLimits(ImAxis.X1, -limit, limit, ImPlotCond.Once);
        ImPlot.SetNextAxisLimits(ImAxis.Y1, -limit, limit, ImPlotCond.Once);

        var plotSize = ImGui.GetContentRegionAvail();
        if (!ImPlot.BeginPlot("##fmipplot", plotSize,
                ImPlotFlags.Equal | ImPlotFlags.NoTitle | ImPlotFlags.NoLegend |
                ImPlotFlags.NoMenus | ImPlotFlags.NoBoxSelect))
            return;

        ImPlot.PushPlotClipRect();
        var dl = ImPlot.GetPlotDrawList();

        dl.AddCircle(ImPlot.PlotToPixels(0.0f, 0.0f), 4f, 0x88FFFFFF);
        DrawNorthMarker(dl, limit);

        bool anyDragged = false;
        int pointId = 0;
        bool keyAlt = ImGui.GetIO().KeyAlt;
        bool keyCtrl = ImGui.GetIO().KeyCtrl;
        bool keyShift = ImGui.GetIO().KeyShift;

        for (int i = 0; i < formation.Points.Count; i++) {
            var pt = formation.Points[i];
            bool selected = i == _selPoint;
            // Color an unassigned point 1 (wildcard origin) magenta to make its role obvious.
            bool origin = i == FormationPointMovement.AnchorPointIndex && FormationAnchorRules.IsPointOneUnassigned(formation);
            uint color = selected ? 0xFFFFAA00u : (origin ? 0xFFCC66FFu : 0xFF3377CCu);

            // Use OffsetToPlot for consistent coordinate mapping
            var plot = pt.Offset.OffsetToPlot();
            double x = plot.X;
            double y = plot.Y;

            DrawArrow(dl, (float)x, (float)y, pt.Angle, color, _arrowSize);

            var ptPx = ImPlot.PlotToPixels((float)x, (float)y);
            var label = $"{i + 1}";
            var labelSz = ImGui.CalcTextSize(label);
            ImGui.GetForegroundDrawList().AddText(ptPx - labelSz * 0.5f, 0xFFFFFFFF, label);

            var edgePx = ImPlot.PlotToPixels((float)x + _arrowSize * 0.5f, (float)y);
            float clickR = MathF.Max(Vector2.Distance(ptPx, edgePx), 8f);

            if (ImPlot.IsPlotHovered() &&
                Vector2.Distance(ptPx, ImGui.GetMousePos()) < clickR &&
                ImGui.IsMouseClicked(ImGuiMouseButton.Left)) {
                _selPoint = i;
                anyDragged = true;
            }

            double origX = x, origY = y;

            if (ImPlot.DragPoint(pointId++, ref x, ref y, ImGui.ColorConvertU32ToFloat4(color))) {
                anyDragged = true;
                _selPoint = i;

                if (keyAlt) {
                    x = origX;
                    y = origY;
                    pt.Angle = FormationMath.NormalizeDegrees(pt.Angle + ImGui.GetIO().MouseDelta.X);
                    if (ImGui.IsMouseReleased(ImGuiMouseButton.Left)) {
                        _configSync.Save();
                    }
                } else {
                    if (keyCtrl) {
                        x = Math.Round(x, MidpointRounding.AwayFromZero);
                        y = Math.Round(y, MidpointRounding.AwayFromZero);
                    } else if (keyShift) {
                        x = Math.Round(x * 4, MidpointRounding.AwayFromZero) / 4;
                        y = Math.Round(y * 4, MidpointRounding.AwayFromZero) / 4;
                    }

                    // Always update offset while dragging so preview stays in sync
                    pt.Offset = new Vector2((float)x, (float)y).PlotToOffset();

                    if (ImGui.IsMouseReleased(ImGuiMouseButton.Left)) {
                        _configSync.Save();
                    }
                }
            }
        }

        if (!anyDragged && ImPlot.IsPlotHovered() &&
                ImGui.IsMouseClicked(ImGuiMouseButton.Left) && keyShift) {
            var mp = ImPlot.GetPlotMousePos();
            formation.Points.Add(new FormationPoint {
                // Use PlotToOffset for new points added via click
                Offset = new Vector2((float)mp.X, (float)mp.Y).PlotToOffset(),
            });
            _selPoint = formation.Points.Count - 1;
            _configSync.Save();
        }

        if (!anyDragged && ImPlot.IsPlotHovered() &&
                ImGui.IsMouseClicked(ImGuiMouseButton.Left) && !keyShift) {
            _selPoint = -1;
        }

        ImPlot.PopPlotClipRect();
        ImPlot.EndPlot();
    }

    private static void DrawArrow(ImDrawListPtr dl, float px, float py, float angleDeg, uint color, float size = 0.5f) {
        var mat = Matrix3x2.CreateRotation(angleDeg * Angle.DegToRad);
        float h = size * 0.5f;

        var pts = new Vector2[4];
        for (int i = 0; i < 4; i++) {
            var rotated = Vector2.Transform(ArrowVertices2D[i] * h, mat) + new Vector2(px, py);
            pts[i] = ImPlot.PlotToPixels(rotated.X, rotated.Y);
        }

        dl.AddPolyline(ref pts[0], 4, color, ImDrawFlags.Closed, 1.5f);
    }

    private static void DrawNorthMarker(ImDrawListPtr dl, float limit) {
        var top = ImPlot.PlotToPixels(0f, limit * 0.86f);
        var bottom = ImPlot.PlotToPixels(0f, limit * 0.72f);
        var left = ImPlot.PlotToPixels(-limit * 0.035f, limit * 0.79f);
        var right = ImPlot.PlotToPixels(limit * 0.035f, limit * 0.79f);
        var label = "N";
        var labelSize = ImGui.CalcTextSize(label);

        dl.AddLine(bottom, top, 0x99FFFFFF, 1.5f);
        dl.AddLine(top, left, 0x99FFFFFF, 1.5f);
        dl.AddLine(top, right, 0x99FFFFFF, 1.5f);
        dl.AddText(top - new Vector2(labelSize.X * 0.5f, labelSize.Y + 4f), 0xCCFFFFFF, label);
    }

    private const string ShapeModalId = "Generate Shape##FormationShapeGenerator";

    private void DrawShapeGeneratorModal(Formation? formation) {
        using var modal = ImRaii.PopupModal(ShapeModalId, ImGuiWindowFlags.AlwaysAutoResize);
        if (!modal) return;

        var previewSize = 240f * Scale;
        var layout = new ShapeLayout(130f * Scale, "fishape");
        using (ImRaii.Child("##ShapeGeneratorControls", new Vector2(440f * Scale, 330f * Scale))) {
            ShapeControls.TypeCombo(layout, ref _shape);
            ShapeControls.SliderI(layout, "Points", "How many points the shape gets.", ref _shapeN, 1, AutoFormationPlanner.MaxPoints, 8);
            ShapeControls.Parameters(layout, _shape);
            ShapeControls.Facing(layout, _shape);
            ShapeControls.Rotation(layout, _shape, "Turns the whole shape (positions and facing).");

            ShapeControls.Row("Point 1", layout.LabelWidth);
            ImGui.Combo("##shapeAnchorMode", ref _shapeAnchorMode, ["On the shape", "At the center"], 2);
            ImUi.HelpMarker("""
                On the shape: every point lies on the shape.
                At the center: point 1 (the origin, or the first character of the group) is in the middle, the others form the shape around it.
                """);

            DrawShapeAssignmentControls(layout);
            ShapeControls.Indent(layout.LabelWidth);
            ImGui.Checkbox("Append to existing points##shapeAppend", ref _appendMode);
        }

        ImGui.SameLine();
        DrawShapeMiniPreview(BuildShapePoints(withAssignments: false), previewSize);

        ImGui.Separator();
        using (ImRaii.Disabled(formation == null)) {
            if (ImUi.ButtonStyled(_appendMode ? "Append##shapeGenerate" : "Replace points##shapeGenerate", ImUiTone.Primary, new Vector2(140 * Scale, 0)) && formation != null) {
                GenerateShape(formation);
                ImGui.CloseCurrentPopup();
            }
        }
        if (!_appendMode && formation is { Points.Count: > 0 })
            ImUi.ToolTip($"Replaces the {formation.Points.Count} point(s) of the formation (Ctrl+Z undoes it)");

        ImGui.SameLine();
        if (ImGui.Button("Cancel##shapeCancel", new Vector2(100 * Scale, 0)))
            ImGui.CloseCurrentPopup();

        ImGui.SameLine();
        if (ImGui.Button("Defaults##shapeDefaults")) {
            _shape = AutoFormationShape.DefaultsFor(_shape.Type);
            _shapeN = 8;
        }
    }

    /// <summary>Small top-down view of generated points: north (the formation's front) up, point 1 highlighted.</summary>
    private static void DrawShapeMiniPreview(List<FormationPoint> points, float size) {
        var origin = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(size));
        var dl = ImGui.GetWindowDrawList();
        var center = origin + new Vector2(size * 0.5f);
        dl.AddRectFilled(origin, origin + new Vector2(size), 0x40000000, 4f);
        dl.AddRect(origin, origin + new Vector2(size), 0x40FFFFFF, 4f);
        dl.AddLine(center - new Vector2(6, 0), center + new Vector2(6, 0), 0x60FFFFFF);
        dl.AddLine(center - new Vector2(0, 6), center + new Vector2(0, 6), 0x60FFFFFF);
        dl.AddText(new Vector2(center.X - ImGui.CalcTextSize("N").X * 0.5f, origin.Y + 2), 0x99FFFFFF, "N");
        if (points.Count == 0) return;

        var extent = points.Max(p => MathF.Max(MathF.Abs(p.Offset.X), MathF.Abs(p.Offset.Z)));
        var scale = (size * 0.5f - 18f) / MathF.Max(extent, 1f);
        var arrow = MathF.Min(10f, MathF.Max(5f, scale * 0.6f));

        for (var i = 0; i < points.Count; i++) {
            var plot = points[i].Offset.OffsetToPlot();
            var at = center + new Vector2(plot.X, -plot.Y) * scale;
            var mat = Matrix3x2.CreateRotation(points[i].Angle * Angle.DegToRad);
            var pts = new Vector2[4];
            for (var v = 0; v < 4; v++) {
                var r = Vector2.Transform(ArrowVertices2D[v], mat);
                pts[v] = at + new Vector2(r.X, -r.Y) * arrow;
            }
            var color = i == 0 ? 0xFFCC66FFu : 0xFF3388FFu;
            dl.AddPolyline(ref pts[0], 4, color, ImDrawFlags.Closed, 1.5f);
            if (points.Count <= 24)
                dl.AddText(at + new Vector2(arrow, -arrow), 0xCCFFFFFF, (i + 1).ToString());
        }
    }

    private void DrawShapeAssignmentControls(ShapeLayout layout) {
        var groupNames = _config.CidsGroups.Select(g => g.Name).ToList();
        if (!string.IsNullOrWhiteSpace(_shapeAssignGroupSelected)
            && _config.CidsGroups.All(g => !g.Name.Equals(_shapeAssignGroupSelected, StringComparison.OrdinalIgnoreCase)))
            _shapeAssignGroupSelected = string.Empty;

        ShapeControls.Row("Assign group", layout.LabelWidth);
        ImGui.SetNextItemWidth(MathF.Max(60f * Scale, ImGui.GetContentRegionAvail().X - ShapeControls.HelpWidth - ImGui.GetFrameHeight() - ImGui.GetStyle().ItemSpacing.X));
        using (ImRaii.Disabled(groupNames.Count == 0)) {
            if (ImUi.SearchCombo("##shapeAssignGroup", groupNames, ref _shapeAssignGroupSelected)) {
                var group = GetShapeAssignmentGroup();
                if (group != null)
                    _shapeN = Math.Clamp(group.Cids.Count, 1, AutoFormationPlanner.MaxPoints);
            }
        }
        ImGui.SameLine();
        using (ImRaii.Disabled(string.IsNullOrWhiteSpace(_shapeAssignGroupSelected))) {
            if (ImUi.IconButton(FontAwesomeIcon.Times, "##shapeAssignGroupClear", "No group: points are left unassigned"))
                _shapeAssignGroupSelected = string.Empty;
        }
        ImUi.HelpMarker("Each point gets one character of the group, in group order. Picking a group sets Points to its size.");

        ShapeControls.Indent(layout.LabelWidth);
        var selectedGroup = GetShapeAssignmentGroup();
        if (selectedGroup != null) {
            var assigned = Math.Min(_shapeN, selectedGroup.Cids.Count);
            var centerText = _shapeAnchorMode == (int)FormationShapeAnchorMode.AnchorAtCenter && assigned > 0
                ? " The first is at the center."
                : string.Empty;
            ImUi.TextMuted($"{assigned} of {selectedGroup.Cids.Count} character(s) assigned.{centerText}");
        } else {
            ImUi.TextMuted(groupNames.Count == 0 ? "No character group yet." : "Points will be unassigned.");
        }
    }

    /// <summary>
    /// One point per visible character of <paramref name="group"/>, in group order, relative to the local player
    /// (position and facing). Characters not visible here are skipped.
    /// </summary>
    private void SnapshotGroup(Formation formation, CidGroup group) {
        var player = DalamudApi.ObjectTable.LocalPlayer;
        if (player == null) return;

        var visible = FormationCharacterLocator.FindVisible(_config, group.Cids);
        if (visible.Count == 0) {
            DalamudApi.ShowNotification($"No character of '{group.Name}' is visible.", NotificationType.Warning, 4000);
            return;
        }

        if (!_appendMode) formation.Points.Clear();
        foreach (var cid in group.Cids) {
            if (!visible.TryGetValue(cid, out var obj)) continue;
            var (offset, angleDegrees) = FormationMath.ToMopRelative(obj.Position, obj.Rotation, player.Position, player.Rotation);
            formation.Points.Add(new FormationPoint {
                Offset = new Vector3(offset.X, 0, offset.Z),
                Angle = angleDegrees,
                Cids = [cid],
            });
        }

        var missing = group.Cids.Count - visible.Count;
        if (missing > 0)
            DalamudApi.ShowNotification($"{missing} character(s) of '{group.Name}' are not visible and were skipped.", NotificationType.Info, 4000);

        _selPoint = -1;
        _configSync.Save();
    }

    private void SnapshotParty(Formation formation) {
        var player = DalamudApi.ObjectTable.LocalPlayer;
        if (player == null) return;

        // Find the party leader's GameObject to use as origin
        IGameObject? leaderObj = null;
        var leaderMember = DalamudApi.PartyList.FirstOrDefault(m => m.IsPartyLeader());
        if (leaderMember != null)
            leaderObj = DalamudApi.ObjectTable.FirstOrDefault(o => o.EntityId == leaderMember.EntityId);

        var originPos = leaderObj?.Position ?? player.Position;
        var originRot = leaderObj?.Rotation ?? player.Rotation;

        if (!_appendMode) formation.Points.Clear();

        foreach (var member in DalamudApi.PartyList) {
            var obj = DalamudApi.ObjectTable.FirstOrDefault(o => o.EntityId == member.EntityId);
            if (obj == null) continue;

            var (offset, angleDegrees) = FormationMath.ToMopRelative(obj.Position, obj.Rotation, originPos, originRot);

            var point = new FormationPoint {
                Offset = new Vector3(offset.X, 0, offset.Z),
                Angle = angleDegrees,
            };

            if (member.ContentId != 0)
                point.Cids.Add((ulong)member.ContentId);

            formation.Points.Add(point);
        }

        _selPoint = -1;
        _configSync.Save();
    }
}
