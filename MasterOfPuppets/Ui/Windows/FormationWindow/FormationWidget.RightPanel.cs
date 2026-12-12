using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Formations;

namespace MasterOfPuppets;

/// <summary>
/// Details panel: the selected point (position, facing, who stands on it), the point list, tools that change the
/// whole formation, execution, and the formation's problems.
/// </summary>
internal partial class FormationWidget {
    private readonly AssignmentEditor _pointAssignment = new();
    private float _toolScalePercent = 100f;
    private float _toolRotateDegrees = 90f;
    private string _nearestGroup = string.Empty;

    /// <summary>Collapsed details: point numbers only, to select a point while collapsed.</summary>
    private void DrawDetailsStrip() {
        EditorPanels.DetailsExpandButton("FormationDetails", _config.FormationEditorLayout, _configSync.Save);

        var formation = SelectedFormation;
        if (formation == null) return;
        for (var i = 0; i < formation.Points.Count; i++) {
            using (ThemeManager.PushSelectionColors(i == _selPoint)) {
                if (ImGui.Selectable($"{i + 1}##StripPoint_{i}", i == _selPoint))
                    _selPoint = i;
            }
            ImUi.ToolTip(PointLabel(formation, i));
        }
    }

    private void DrawRightPanel() {
        EditorPanels.DetailsHeader("FORMATION", _config.FormationEditorLayout, _configSync.Save);

        var formation = SelectedFormation;
        if (formation == null) {
            ImUi.TextMuted("No formation selected");
            return;
        }

        using var scroll = ImRaii.Child("##FormationDetailsScroll", Vector2.Zero);
        if (!scroll) return;

        DrawPointSection(formation);
        ImGui.Spacing();
        DrawPointsSection(formation);
        ImGui.Spacing();
        DrawToolsSection(formation);
        ImGui.Spacing();
        DrawExecuteSection(formation);
        ImGui.Spacing();
        DrawChecksSection(formation);
    }

    #region Selected point

    private void DrawPointSection(Formation formation) {
        var point = _selPoint >= 0 && _selPoint < formation.Points.Count ? formation.Points[_selPoint] : null;
        if (!ImUi.Section(point == null ? "Point##FormationPointSection" : $"Point {_selPoint + 1}##FormationPointSection"))
            return;
        if (point == null) {
            ImUi.TextMuted("Select a point in the plot or in the list below.");
            return;
        }

        var labelWidth = ImGui.CalcTextSize("Facing").X + ImGui.GetStyle().ItemSpacing.X * 2;
        PointDrag("X", labelWidth, ref point.Offset.X, 0.01f, "%.2f y", "Left / right of point 1's frame (plot: right is -X).");
        PointDrag("Z", labelWidth, ref point.Offset.Z, 0.01f, "%.2f y", "Front / back (plot: up is +Z, the formation's front).");
        PointDrag("Facing", labelWidth, ref point.Angle, 1f, "%.0f°", "Facing relative to the formation's front: 0 = front, 180 = back.");
        point.Angle = FormationMath.NormalizeDegrees(point.Angle);

        if (_selPoint == FormationPointMovement.AnchorPointIndex && point.Cids.Count == 0 && point.GroupIds.Count == 0)
            ImUi.TextMuted("Unassigned point 1 is the origin: whoever runs the formation stands here.");

        ImGui.Spacing();
        DrawAssignments(formation, _selPoint);
    }

    private void PointDrag(string label, float labelWidth, ref float value, float speed, string format, string tooltip) {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);
        ImGui.SameLine(labelWidth);
        ImGui.SetNextItemWidth(-1);
        ImGui.DragFloat($"##PointDrag{label}", ref value, speed, -500f, 500f, format);
        if (ImGui.IsItemDeactivatedAfterEdit()) _configSync.Save();
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) {
            value = 0f;
            _configSync.Save();
        }
        ImUi.ToolTip(tooltip + " Right click to reset.");
    }

    /// <summary>Characters and groups on the other points, with the reason shown when they cannot be added here.</summary>
    private (Dictionary<ulong, string> Characters, Dictionary<string, string> Groups) TakenElsewhere(Formation formation, int pointIndex) {
        var characters = new Dictionary<ulong, string>();
        var groups = new Dictionary<string, string>();
        for (var i = 0; i < formation.Points.Count; i++) {
            if (i == pointIndex) continue;
            foreach (var cid in formation.Points[i].GetEffectiveCids(_config.CidsGroups))
                characters.TryAdd(cid, $"On point {i + 1}");
            foreach (var name in formation.Points[i].GroupIds)
                groups.TryAdd(name, $"On point {i + 1}");
        }
        return (characters, groups);
    }

    /// <summary>Who stands on the point, as in the macro editor: two multi-select combos, or a checklist.</summary>
    private void DrawAssignments(Formation formation, int pointIndex) {
        var point = formation.Points[pointIndex];
        var (characters, groups) = TakenElsewhere(formation, pointIndex);
        if (_pointAssignment.Draw($"Point{pointIndex}", point.Cids, point.GroupIds, _config.Characters, _config.CidsGroups, characters, groups,
                new AssignmentEditor.Texts("Nobody on this point",
                    "Characters that stand on this point. More than one: the first one online takes it",
                    "Groups whose characters stand on this point")))
            _configSync.Save();
    }

    private string CharacterName(ulong cid) => _config.Characters.FirstOrDefault(c => c.Cid == cid)?.Name ?? "?";

    #endregion

    #region Points list

    /// <summary>"1 · Ana +2", "1 · origin" or "3 · empty".</summary>
    private string PointLabel(Formation formation, int index) {
        var point = formation.Points[index];
        var names = point.Cids.Select(CharacterName).Concat(point.GroupIds).ToList();
        var who = names.Count switch {
            0 => index == FormationPointMovement.AnchorPointIndex ? "origin (caller)" : "empty",
            1 => names[0],
            _ => $"{names[0]} +{names.Count - 1}",
        };
        return $"{index + 1} · {who}";
    }

    private void DrawPointsSection(Formation formation) {
        if (!ImUi.Section("Points##FormationPointsSection", formation.Points.Count))
            return;
        if (formation.Points.Count == 0) {
            ImUi.TextMuted("Shift+click the plot to add a point, or generate a shape.");
            return;
        }

        var rowHeight = ImGui.GetFrameHeightWithSpacing();
        var height = Math.Min(formation.Points.Count, 10) * rowHeight + ImGui.GetStyle().WindowPadding.Y;
        var deleteIndex = -1;
        int moveFrom = -1, moveTo = -1;

        if (ImGui.BeginTable("##FormationPointList", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.NoSavedSettings, new Vector2(-1, height))) {
            ImGui.TableSetupColumn("Point", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("##del", ImGuiTableColumnFlags.WidthFixed, ImGui.GetFrameHeight());
            for (var i = 0; i < formation.Points.Count; i++) {
                using var id = ImRaii.PushId(i);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                using (ThemeManager.PushSelectionColors(i == _selPoint)) {
                    if (ImGui.Selectable(PointLabel(formation, i), i == _selPoint))
                        _selPoint = i;
                }
                var p = formation.Points[i];
                ImUi.ToolTip($"X {p.Offset.X:0.00}  Z {p.Offset.Z:0.00}  Facing {p.Angle:0}°\nDrag to reorder");

                if (ImGui.BeginDragDropSource()) {
                    unsafe {
                        var index = i;
                        ImGui.SetDragDropPayload("DND_FORMATION_POINT", new ReadOnlySpan<byte>(&index, sizeof(int)), ImGuiCond.None);
                    }
                    ImGui.Text($"#{i + 1}");
                    ImGui.EndDragDropSource();
                }
                using (ImRaii.PushColor(ImGuiCol.DragDropTarget, Style.Components.DragDropTarget)) {
                    if (ImGui.BeginDragDropTarget()) {
                        var payload = ImGui.AcceptDragDropPayload("DND_FORMATION_POINT");
                        unsafe {
                            if (!payload.IsNull && payload.IsDelivery()) {
                                moveFrom = *(int*)payload.Data;
                                moveTo = i;
                            }
                        }
                        ImGui.EndDragDropTarget();
                    }
                }

                ImGui.TableNextColumn();
                if (ImUi.GuardIconButton(FontAwesomeIcon.Trash, "##DeletePoint", "Delete point", ImUiTone.Danger))
                    deleteIndex = i;
            }
            ImGui.EndTable();
        }

        if (moveFrom >= 0 && moveFrom != moveTo) {
            var moved = formation.Points[moveFrom];
            formation.Points.RemoveAt(moveFrom);
            formation.Points.Insert(moveTo, moved);
            if (_selPoint == moveFrom) _selPoint = moveTo;
            _configSync.Save();
        }
        if (deleteIndex >= 0) {
            formation.Points.RemoveAt(deleteIndex);
            _selPoint = formation.Points.Count > 0 ? Math.Clamp(_selPoint, -1, formation.Points.Count - 1) : -1;
            _configSync.Save();
        }

        if (ImUi.GuardButton("Clear all##FormationClearPoints", "Delete every point (Ctrl+Z undoes it)", ImUiTone.Danger, new Vector2(-1, 0))) {
            formation.Points.Clear();
            _selPoint = -1;
            _configSync.Save();
        }
    }

    #endregion

    #region Tools

    private void DrawToolsSection(Formation formation) {
        if (!ImUi.Section("Tools##FormationToolsSection", defaultOpen: false))
            return;

        using var disabled = ImRaii.Disabled(formation.Points.Count == 0);
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var applyWidth = ImGui.CalcTextSize("Apply").X + ImGui.GetStyle().FramePadding.X * 2;
        var labelWidth = ImGui.CalcTextSize("Rotate").X + spacing * 2;

        ImGui.AlignTextToFramePadding();
        ImGui.Text("Scale");
        ImGui.SameLine(labelWidth);
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - applyWidth - spacing);
        ImGui.SliderFloat("##ToolScale", ref _toolScalePercent, 10f, 300f, "%.0f%%");
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) _toolScalePercent = 100f;
        ImUi.ToolTip("Distance of every point from the origin (0, 0). Right click to reset");
        ImGui.SameLine();
        if (ImGui.Button("Apply##ToolScaleApply")) {
            FormationTransforms.Scale(formation, _toolScalePercent / 100f);
            _configSync.Save();
        }

        ImGui.AlignTextToFramePadding();
        ImGui.Text("Rotate");
        ImGui.SameLine(labelWidth);
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - applyWidth - spacing);
        ImGui.SliderFloat("##ToolRotate", ref _toolRotateDegrees, -180f, 180f, "%.0f°");
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) _toolRotateDegrees = 90f;
        ImUi.ToolTip("Turns every point (position and facing) clockwise around the origin. Right click to reset");
        ImGui.SameLine();
        if (ImGui.Button("Apply##ToolRotateApply")) {
            FormationTransforms.Rotate(formation, _toolRotateDegrees);
            _configSync.Save();
        }

        if (ImUi.IconButton(FontAwesomeIcon.ArrowsAltH, "##ToolMirrorX", "Mirror left / right")) {
            FormationTransforms.MirrorX(formation);
            _configSync.Save();
        }
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.ArrowsAltV, "##ToolMirrorZ", "Mirror front / back")) {
            FormationTransforms.MirrorZ(formation);
            _configSync.Save();
        }
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Crosshairs, "##ToolCenterPoint1", "Move every point so point 1 is at the origin")) {
            FormationTransforms.CenterOnPoint(formation, FormationPointMovement.AnchorPointIndex);
            _configSync.Save();
        }
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.CompressArrowsAlt, "##ToolCenterCentroid", "Move every point so the middle of the formation is at the origin")) {
            FormationTransforms.CenterOnCentroid(formation);
            _configSync.Save();
        }
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.ArrowCircleLeft, "##ShiftAssignedPointsBackward", "Shift characters/groups one point backward")) {
            formation.ShiftAssignments(forward: false);
            _configSync.Save();
        }
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.ArrowCircleRight, "##ShiftAssignedPointsForward", "Shift characters/groups one point forward")) {
            formation.ShiftAssignments(forward: true);
            _configSync.Save();
        }

        ImGui.Spacing();
        ImUi.SectionLabel("Assign nearest");
        var groupNames = new List<string> { string.Empty };
        groupNames.AddRange(_config.CidsGroups.Select(g => g.Name));
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize("Assign now").X - ImGui.GetStyle().FramePadding.X * 2 - spacing);
        if (!groupNames.Contains(_nearestGroup)) _nearestGroup = string.Empty;
        ImUi.SearchCombo("##NearestGroup", groupNames, ref _nearestGroup);
        ImUi.ToolTip(string.IsNullOrEmpty(_nearestGroup) ? "Characters already on the formation's points" : $"Characters of {_nearestGroup}");
        ImGui.SameLine();
        if (ImGui.Button("Assign now##NearestAssign"))
            AssignNearest(formation);
        ImUi.TextMuted("Puts each visible character on the closest point, as the world preview places them now (once: saved assignments do not change by themselves).");
    }

    /// <summary>
    /// Assigns the visible participants to the points so the total walk is the shortest, with the points placed in the
    /// world as the world preview places them. An unassigned point 1 stays the origin (the anchor stands there).
    /// </summary>
    private void AssignNearest(Formation formation) {
        if (!TryGetWorldSlots(formation, out var slots, out var anchorCid, out var error)) {
            DalamudApi.ShowNotification(error, NotificationType.Warning, 4000);
            return;
        }

        var keepOrigin = FormationAnchorRules.IsPointOneUnassigned(formation);
        IEnumerable<ulong> candidates = string.IsNullOrEmpty(_nearestGroup)
            ? formation.Points.SelectMany(p => p.GetEffectiveCids(_config.CidsGroups))
            : _config.CidsGroups.FirstOrDefault(g => g.Name == _nearestGroup)?.Cids ?? [];
        var participants = candidates.Distinct().Where(cid => !keepOrigin || cid != anchorCid).ToList();

        var visible = FormationCharacterLocator.FindVisible(_config, participants);
        var people = participants.Where(visible.ContainsKey).ToList();
        var columns = Enumerable.Range(0, formation.Points.Count).Where(i => !keepOrigin || i != FormationPointMovement.AnchorPointIndex).ToList();
        if (people.Count == 0 || columns.Count == 0) {
            DalamudApi.ShowNotification(people.Count == 0 ? "No participant is visible." : "No point to assign.", NotificationType.Warning, 4000);
            return;
        }

        var cost = new float[people.Count, columns.Count];
        for (var r = 0; r < people.Count; r++) {
            var from = visible[people[r]].Position;
            for (var c = 0; c < columns.Count; c++) {
                var to = slots[columns[c]].Position;
                cost[r, c] = Vector2.Distance(new Vector2(from.X, from.Z), new Vector2(to.X, to.Z));
            }
        }
        var result = AutoFormationAssignment.Solve(cost);

        foreach (var c in columns) {
            formation.Points[c].Cids.Clear();
            formation.Points[c].GroupIds.Clear();
        }
        for (var r = 0; r < people.Count; r++) {
            if (result[r] >= 0)
                formation.Points[columns[result[r]]].Cids.Add(people[r]);
        }

        var skipped = participants.Count - people.Count;
        var left = people.Count - result.Count(x => x >= 0);
        var notes = new List<string>();
        if (skipped > 0) notes.Add($"{skipped} not visible");
        if (left > 0) notes.Add($"{left} without a point");
        DalamudApi.ShowNotification($"Assigned {result.Count(x => x >= 0)} character(s) to the nearest point" + (notes.Count > 0 ? $" ({string.Join(", ", notes)})." : "."),
            NotificationType.Success, 4000);
        _configSync.Save();
    }

    #endregion

    #region Execute and checks

    private void DrawExecuteSection(Formation formation) {
        if (!ImUi.Section("Execute##FormationExecuteSection", defaultOpen: false))
            return;

        var labelWidth = ImGui.CalcTextSize("Precision").X + ImGui.GetStyle().ItemSpacing.X * 2;
        ImGui.AlignTextToFramePadding();
        ImGui.Text("Movement");
        ImGui.SameLine(labelWidth);
        ImGui.SetNextItemWidth(-1);
        var mode = Math.Max(0, Array.IndexOf(ExecuteModes, _executeMode));
        if (ImGui.Combo("##FormationExecuteMode", ref mode, ExecuteModeLabels, ExecuteModeLabels.Length))
            _executeMode = ExecuteModes[mode];

        var precision = _config.FormationMovePrecision;
        ImGui.AlignTextToFramePadding();
        ImGui.Text("Precision");
        ImGui.SameLine(labelWidth);
        ImGui.SetNextItemWidth(-1);
        if (ImGui.DragFloat("##FormationPrecisionInput", ref precision, 0.01f, 0.01f, 5f, "%.2f y")) {
            _config.FormationMovePrecision = precision;
            _configSync.Save();
        }
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) {
            _config.FormationMovePrecision = 0.1f;
            _configSync.Save();
        }
        ImUi.ToolTip("How close to the point is close enough. Right click to reset");

        var width = (ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ItemSpacing.X * 2) / 3f;
        if (ImUi.ButtonStyled("On me##FormationExecSelf", ImUiTone.Success, new Vector2(width, 0)))
            _ipcProvider.ExecuteFormation(formation.Name, FormationAnchorReference.Self, _executeMode);
        ImGui.SameLine();
        if (ImUi.ButtonStyled("On target##FormationExecTarget", ImUiTone.Success, new Vector2(width, 0)))
            _ipcProvider.ExecuteFormation(formation.Name, FormationAnchorReference.Target, _executeMode);
        ImGui.SameLine();
        if (ImUi.ButtonStyled("On focus##FormationExecFocus", ImUiTone.Success, new Vector2(width, 0)))
            _ipcProvider.ExecuteFormation(formation.Name, FormationAnchorReference.FocusTarget, _executeMode);
    }

    private void DrawChecksSection(Formation formation) {
        var issues = FormationValidation.Validate(formation, _config.Characters, _config.CidsGroups);
        if (!ImUi.Section("Checks##FormationChecksSection", issues.Count, defaultOpen: issues.Count > 0))
            return;

        if (issues.Count == 0)
            ImUi.TextMuted("No problem found.");
        foreach (var issue in issues) {
            ImUi.TextIcon(FontAwesomeIcon.ExclamationTriangle, ImUi.ToneColor(ImUiTone.Warning));
            ImGui.SameLine();
            if (ImGui.Selectable($"{issue.Message}##issue{issue.GetHashCode()}") && issue.PointIndex >= 0)
                _selPoint = issue.PointIndex;
        }
        ImGui.Spacing();
        ImUi.TextMuted("Point 1 left unassigned is the origin: whoever runs the formation (or the target) stands there and the others are placed around it.");
    }

    #endregion
}
