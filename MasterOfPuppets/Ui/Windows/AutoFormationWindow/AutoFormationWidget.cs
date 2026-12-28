using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Colors;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Formations;
using MasterOfPuppets.Movement;

namespace MasterOfPuppets;

/// <summary>
/// Auto Formation (a tab of the Formation page): a shape generated on the fly around an anchor (the caller, a target, a character or a
/// world position), sent to the clients without saving a formation. Plan: docs/auto-formation-plan.md.
/// </summary>
internal sealed class AutoFormationWidget : Widget {
    private static readonly string[] AnchorLabels = ["Me (caller)", "My target", "My focus target", "Character by name", "Fixed position"];
    private static readonly string[] OrientationLabels = ["Anchor facing", "My camera", "World (north up)"];
    private static readonly string[] AssignmentLabels = ["Group order", "Nearest (least walking)"];
    private static readonly string[] SourceLabels = ["Generated shape", "Saved formation"];
    private static readonly string[] FormationCenterLabels = ["Point 1", "Middle of the points"];
    private static readonly SimpleMovementMode[] MovementModes = [SimpleMovementMode.Precise, SimpleMovementMode.Continuous, SimpleMovementMode.Forward, SimpleMovementMode.Natural];
    private static readonly string[] MovementLabels = ["Precise", "Continuous", "Forward", "Natural (follows the anchor)"];
    private const string AllCharacters = "All characters";

    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly AutoFormationController _controller;
    private readonly WindowManager _windows;

    private string _presetName = string.Empty;
    private string _presetSelected = string.Empty;
    private string _formationName = string.Empty;

    private int _lastSettingsHash;
    private bool _dirty;
    private bool _saveDirty;
    private long _lastExecuteMs;

    public AutoFormationWidget(Configuration config, ConfigSync configSync, AutoFormationController controller, WindowManager windows) {
        _config = config;
        _configSync = configSync;
        _controller = controller;
        _windows = windows;
    }

    public override string? Subtitle => "Shapes generated on the fly around an anchor";

    public override void OnHide() => _controller.PickingPosition = false;

    /// <summary>Moves it to its own window, or back to the Formation page's tab.</summary>
    public void SetDetached(bool detached) {
        Settings.Detached = detached;
        _config.Save();
        if (detached) {
            _windows.Open<AutoFormationWindow>();
        } else {
            _windows.Close<AutoFormationWindow>();
            _windows.OpenPage(Pages.Formation);
        }
    }

    private static float Scale => ImGuiHelpers.GlobalScale;
    private static float LabelWidth => 150f * Scale;
    private AutoFormationSettings Settings => _controller.Settings;

    public override void Draw() {
        _controller.MarkVisible();
        var snapshot = _controller.Refresh();

        DrawHeader(snapshot);
        ImGui.Separator();

        using (var child = ImRaii.Child("##afbody", new Vector2(0, -ImGui.GetFrameHeightWithSpacing() * 2f - ImGui.GetStyle().ItemSpacing.Y), false)) {
            if (child) {
                DrawShape();
                DrawAnchor();
                DrawParticipants(snapshot);
                DrawMovement();
                DrawSlots(snapshot);
                DrawPresets();
            }
        }

        DrawStatus(snapshot);
        DrawButtons();
        HandleChanges();
    }

    private void DrawHeader(AutoFormationSnapshot? snapshot) {
        var settings = Settings;
        var preview = settings.ShowPreview;
        if (ImGui.Checkbox("Preview##afpreview", ref preview))
            settings.ShowPreview = preview;
        ImGui.SameLine();
        var count = snapshot?.ParticipantCount ?? _controller.GetParticipants().Count;
        ImUi.TextMuted($"({count}) characters");
        ImUi.HelpMarker("Draws in the world where each character will stand: the shape, numbered slots with names, the anchor and a dashed line from each character to its slot.");

        var autoApply = settings.AutoApply;
        var detachIcon = settings.Detached ? FontAwesomeIcon.CompressAlt : FontAwesomeIcon.ExternalLinkAlt;
        ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX() + 20f * Scale, ImGui.GetContentRegionMax().X - 170f * Scale - ImUi.GetIconButtonWidth(detachIcon)));
        if (ImGui.Checkbox("Auto-apply##afauto", ref autoApply))
            settings.AutoApply = autoApply;
        ImUi.HelpMarker("Executes again when a setting changes: when a slider is released, and at most once per debounce interval while dragging.");
        ImGui.SameLine();
        if (ImUi.IconButton(detachIcon, "##afdetach", settings.Detached ? "Dock back into the Formation page" : "Open in its own window"))
            SetDetached(!settings.Detached);
    }

    private void DrawShape() {
        if (!ImUi.Section("Shape##afshape"))
            return;

        var layout = new ShapeLayout(LabelWidth, "af");
        var source = (int)Settings.Source;
        Row("Source");
        if (ImGui.Combo("##afsource", ref source, SourceLabels, SourceLabels.Length))
            Settings.Source = (AutoFormationSource)source;
        ImUi.HelpMarker("Generated shape: a circle, polygon, rows... made from the settings below. Saved formation: the points of a formation from the editor, placed on the anchor like a shape.");

        if (Settings.Source == AutoFormationSource.Formation) {
            DrawFormationSource(layout);
            return;
        }

        var shape = Settings.Shape;
        if (ShapeControls.TypeCombo(layout, ref shape))
            Settings.Shape = shape;
        ShapeControls.Parameters(layout, shape);
        ShapeControls.Facing(layout, shape);
        ShapeControls.Rotation(layout, shape, "Turns the whole shape (positions and facing) around the anchor, on top of the orientation (Anchor section).");

        var points = shape.PointCount;
        if (ShapeControls.SliderI(layout, "Slots", "Number of slots on the shape. Auto: one per character. More slots than characters leaves some empty; fewer leaves some characters where they are.",
                ref points, 0, AutoFormationPlanner.MaxPoints, 0, points == 0 ? "Auto (one per character)" : "%d"))
            shape.PointCount = Math.Max(0, points);
    }

    private void DrawFormationSource(ShapeLayout layout) {
        var settings = Settings;
        var names = _config.Formations.Select(f => f.Name).ToList();
        var name = settings.FormationName;
        Row("Formation");
        if (ImUi.SearchCombo("##afformation", names, ref name, names.Count == 0 ? "No formation yet" : "Choose a formation"))
            settings.FormationName = name;
        ImUi.HelpMarker("The formation's points and facing are used; the formation itself is not changed.");

        var scale = settings.FormationScale;
        if (ShapeControls.SliderF(layout, "Scale", "Distances between the points, 1 = as saved.", ref scale, 0.25f, 3f, 1f, "%.2fx"))
            settings.FormationScale = scale;

        var center = settings.FormationCenterOnMiddle ? 1 : 0;
        Row("Anchor on");
        if (ImGui.Combo("##afformationcenter", ref center, FormationCenterLabels, FormationCenterLabels.Length))
            settings.FormationCenterOnMiddle = center == 1;
        ImUi.HelpMarker("Point 1: point 1 is placed on the anchor, as when the formation is executed; left unassigned, the anchor stands there. Middle: the middle of all points is on the anchor, and point 1 is a normal point.");

        var shape = settings.Shape;
        var facingOffset = shape.FacingOffsetDegrees;
        if (ShapeControls.SliderF(layout, "Facing offset", "Turns every character on top of the saved facing, without moving the points.", ref facingOffset, -180f, 180f, 0f, "%.0f°"))
            shape.FacingOffsetDegrees = facingOffset;
        ShapeControls.Rotation(layout, shape, "Turns the whole formation (positions and facing) around the anchor, on top of the orientation (Anchor section).");

        if (_controller.SourceFormation is { } formation) {
            ShapeControls.Indent(LabelWidth);
            ImUi.TextMuted($"{formation.Points.Count} point(s)");
        }
    }

    private void DrawAnchor() {
        if (!ImUi.Section("Anchor##afanchor"))
            return;

        var settings = Settings;
        var source = (int)settings.AnchorSource;
        Row("Anchor");
        if (ImGui.Combo("##afanchorsrc", ref source, AnchorLabels, AnchorLabels.Length))
            settings.AnchorSource = (AutoFormationAnchorSource)source;
        ImUi.HelpMarker("Center of the shape. Me: the character executing it. Target / focus: whatever this character targets. Fixed position: a point picked in the world or typed.");

        switch (settings.AnchorSource) {
            case AutoFormationAnchorSource.Named: {
                    var name = settings.AnchorName;
                    Row("Character");
                    if (ImGui.InputTextWithHint("##afanchorname", "Name or Name@World", ref name, 64))
                        settings.AnchorName = name;
                    ImUi.HelpMarker("A visible character (or object) by name.");
                    break;
                }
            case AutoFormationAnchorSource.Position:
                DrawFixedPosition();
                break;
        }

        var orientation = (int)settings.Orientation;
        Row("Orientation");
        if (ImGui.Combo("##aforient", ref orientation, OrientationLabels, OrientationLabels.Length))
            settings.Orientation = (AutoFormationOrientation)orientation;
        ImUi.HelpMarker("Where the shape's front points. Anchor facing: turns with the anchor (for a fixed position: my facing when it was set). My camera: the direction the camera looks. World: always the same, north up.");
    }

    private void DrawFixedPosition() {
        ImGui.Dummy(new Vector2(LabelWidth - ImGui.GetStyle().ItemSpacing.X, 0));
        ImGui.SameLine();
        if (ImUi.ButtonStyled(_controller.PickingPosition ? "Click the ground...##afpick" : "Pick in world##afpick", _controller.PickingPosition ? ImUiTone.Warning : ImUiTone.Default))
            _controller.PickingPosition = !_controller.PickingPosition;
        ImGui.SameLine();
        if (ImGui.Button("My position##afmypos") && DalamudApi.ObjectTable.LocalPlayer is { } player)
            _controller.SetFixedPosition(player.Position);
        ImUi.HelpMarker("Pick in world: the preview follows the mouse and a click on the ground sets the position (right click or Esc cancels). While picking, the mouse wheel rotates it and Ctrl + wheel changes its size (spacing, radius... or the scale of a saved formation); hold Shift for finer steps. My position: where you stand now.");

        var startOnPick = Settings.StartOnPick;
        ImGui.Dummy(new Vector2(LabelWidth - ImGui.GetStyle().ItemSpacing.X, 0));
        ImGui.SameLine();
        if (ImGui.Checkbox("Start on click##afstartonpick", ref startOnPick))
            Settings.StartOnPick = startOnPick;
        ImUi.HelpMarker("With Pick in world: every click on the ground moves the formation there right away, and picking stays on until right click or Esc. Off: the click only sets the position; press Start to send it.");

        if (_controller.FixedPosition is { } position) {
            var value = position;
            Row("Position");
            if (ImGui.DragFloat3("##affixedpos", ref value, 0.1f, -4096f, 4096f, "%.2f"))
                _controller.SetFixedPosition(value);
            ImUi.HelpMarker("X, Y (height), Z of the anchor. Drag or Ctrl+click to type.");
        } else {
            ImGui.Dummy(new Vector2(LabelWidth - ImGui.GetStyle().ItemSpacing.X, 0));
            ImGui.SameLine();
            ImUi.TextMuted("No position set");
        }
    }

    private void DrawParticipants(AutoFormationSnapshot? snapshot) {
        if (!ImUi.Section("Characters##afchars"))
            return;

        var settings = Settings;
        var groups = new List<string> { AllCharacters };
        groups.AddRange(_config.CidsGroups.Select(g => g.Name).Where(n => !string.IsNullOrWhiteSpace(n)));
        var selected = string.IsNullOrWhiteSpace(settings.GroupName) ? AllCharacters : settings.GroupName;
        Row("Group");
        if (ImUi.SearchCombo("##afgroup", groups, ref selected))
            settings.GroupName = selected == AllCharacters ? string.Empty : selected;
        ImUi.HelpMarker("Characters on the shape, in the group's order.");

        var fromFormation = settings.Source == AutoFormationSource.Formation;
        var onlineOnly = settings.OnlineOnly;
        Row("Options");
        if (ImGui.Checkbox("Online only##afonline", ref onlineOnly))
            settings.OnlineOnly = onlineOnly;
        ImGui.SameLine();
        if (fromFormation) {
            var saved = settings.FormationSavedAssignments;
            if (ImGui.Checkbox("Saved assignments##afsaved", ref saved))
                settings.FormationSavedAssignments = saved;
            ImUi.HelpMarker("Online only: skips characters whose client is not running. Saved assignments: each character goes to its point as saved in the formation (characters of the group above only); off: the assignment below, ignoring the saved one.");
            if (settings.FormationSavedAssignments)
                return;
        } else {
            var center = settings.CallerInCenter;
            if (ImGui.Checkbox("Me in the center##afcenter", ref center))
                settings.CallerInCenter = center;
            ImUi.HelpMarker("Online only: skips characters whose client is not running. Me in the center: the caller stands on the anchor instead of a slot (with anchor = me, it does not move). A character of the group used as anchor always stays in the center.");
        }

        var assignment = (int)settings.AssignmentMode;
        Row("Assignment");
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - (ImUi.GetIconButtonWidth(FontAwesomeIcon.ChevronLeft) * 2 + ImGui.GetStyle().ItemSpacing.X * 2) - HelpWidth);
        if (ImGui.Combo("##afassign", ref assignment, AssignmentLabels, AssignmentLabels.Length))
            settings.AssignmentMode = (AutoFormationAssignmentMode)assignment;
        using (ImRaii.Disabled(settings.AssignmentMode != AutoFormationAssignmentMode.GroupOrder)) {
            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.ChevronLeft, "afshiftl", "Everyone one slot back"))
                _controller.Shift--;
            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.ChevronRight, "afshiftr", "Everyone one slot forward"))
                _controller.Shift++;
        }
        ImUi.HelpMarker("Group order: slot 1 gets the first character, and so on (the arrows move everyone along the shape). Nearest: each character goes to a slot so the total walk is the shortest, which avoids crossing paths; it uses group order when a character is not visible.");

        if (snapshot?.Plan.UsedGroupOrderFallback == true) {
            ImGui.Dummy(new Vector2(LabelWidth - ImGui.GetStyle().ItemSpacing.X, 0));
            ImGui.SameLine();
            ImUi.TextMuted("Some characters are not visible: using group order");
        }
    }

    private void DrawMovement() {
        if (!ImUi.Section("Movement##afmove"))
            return;

        var settings = Settings;
        var modeIndex = Math.Max(0, Array.IndexOf(MovementModes, settings.MovementMode));
        Row("Movement");
        if (ImGui.Combo("##afmovemode", ref modeIndex, MovementLabels, MovementLabels.Length))
            settings.MovementMode = MovementModes[modeIndex];
        ImUi.HelpMarker("Natural keeps the formation while the anchor moves (when the anchor is a character or object): the characters walk or run with it and the shape turns with it. The anchor is never moved: when it has a slot on the shape, the shape is placed around it. With a fixed position there is nothing to follow, so it works as Precise.");

        var maxDistance = settings.MaxDistance;
        Row("Max distance");
        if (ImGui.SliderFloat("##afmaxdist", ref maxDistance, 0f, 100f, maxDistance <= 0f ? "No limit" : "%.0f y"))
            settings.MaxDistance = Math.Max(0f, maxDistance);
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
            settings.MaxDistance = new AutoFormationSettings().MaxDistance;
        ImUi.HelpMarker("A client farther than this from its slot ignores the command (avoids running across the zone by mistake). 0 = no limit.");

        var debounce = settings.AutoApplyDebounceMs;
        Row("Auto-apply delay");
        if (ImGui.SliderInt("##afdebounce", ref debounce, 100, 2000, "%d ms"))
            settings.AutoApplyDebounceMs = Math.Clamp(debounce, 100, 5000);
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
            settings.AutoApplyDebounceMs = new AutoFormationSettings().AutoApplyDebounceMs;
        ImUi.HelpMarker("With Auto-apply on, while dragging a slider the formation is sent at most once per this interval.");

        var ground = settings.PreviewGroundSnap;
        Row("Preview");
        if (ImGui.Checkbox("Snap to ground##afground", ref ground))
            settings.PreviewGroundSnap = ground;
        ImGui.SameLine();
        var lines = settings.PreviewAssignmentLines;
        if (ImGui.Checkbox("Paths##aflines", ref lines))
            settings.PreviewAssignmentLines = lines;
        ImUi.HelpMarker("Snap to ground: markers follow slopes and stairs. Paths: dashed line from each character to its slot.");
    }

    private void DrawSlots(AutoFormationSnapshot? snapshot) {
        if (snapshot == null || !ImUi.Section("Slots##afslots", snapshot.Slots.Count, defaultOpen: false))
            return;

        using var table = ImRaii.Table("##afslotstable", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.SizingStretchProp);
        if (!table)
            return;
        ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed, 30f * Scale);
        ImGui.TableSetupColumn("Character");
        ImGui.TableSetupColumn("Distance", ImGuiTableColumnFlags.WidthFixed, 80f * Scale);
        ImGui.TableHeadersRow();

        var numberOffset = snapshot.Slots.Count > 0 && snapshot.Slots[0].IsCenter ? 0 : 1;
        foreach (var slot in snapshot.Slots) {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(slot.IsCenter ? "C" : (slot.Index + numberOffset).ToString());
            ImGui.TableNextColumn();
            if (slot.Cid == 0) ImUi.TextMuted("(empty)");
            else ImGui.TextUnformatted(slot.Name);
            ImGui.TableNextColumn();
            if (slot.CurrentPosition is { } current)
                ImGui.TextUnformatted($"{Vector2.Distance(new Vector2(current.X, current.Z), new Vector2(slot.Position.X, slot.Position.Z)):F1} y");
            else if (slot.Cid != 0)
                ImUi.TextMuted("not visible");
        }
    }

    private void DrawPresets() {
        if (!ImUi.Section("Presets##afpresets", Settings.Presets.Count, defaultOpen: false))
            return;

        var settings = Settings;
        var names = settings.Presets.Select(p => p.Name).ToList();
        Row("Preset");
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - 140f * Scale);
        if (ImUi.SearchCombo("##afpreset", names, ref _presetSelected, "Choose a preset")) {
            if (settings.Presets.FirstOrDefault(p => p.Name == _presetSelected) is { } preset) {
                settings.Shape = preset.Shape.Clone();
                _presetName = preset.Name;
            }
        }
        ImGui.SameLine();
        using (ImRaii.Disabled(string.IsNullOrEmpty(_presetSelected))) {
            if (ImUi.IconButtonStyled(FontAwesomeIcon.Trash, ImUiTone.Danger, "afpresetdel", "Delete preset (hold Ctrl)") && ImGui.GetIO().KeyCtrl) {
                settings.Presets.RemoveAll(p => p.Name == _presetSelected);
                _presetSelected = string.Empty;
                _config.Save();
            }
        }

        Row("Save shape as");
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - 140f * Scale);
        ImGui.InputTextWithHint("##afpresetname", "Preset name", ref _presetName, 64);
        ImGui.SameLine();
        using (ImRaii.Disabled(string.IsNullOrWhiteSpace(_presetName))) {
            if (ImGui.Button("Save preset##afpresetsave")) {
                var name = _presetName.Trim();
                settings.Presets.RemoveAll(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                settings.Presets.Add(new AutoFormationPreset { Name = name, Shape = settings.Shape.Clone() });
                _presetSelected = name;
                _config.Save();
            }
        }
        ImUi.HelpMarker("A preset keeps the shape, its size, facing, rotation and slot count.");

        Row("Save as formation");
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - 140f * Scale);
        ImGui.InputTextWithHint("##afformationname", "Formation name", ref _formationName, 64);
        ImGui.SameLine();
        using (ImRaii.Disabled(string.IsNullOrWhiteSpace(_formationName))) {
            if (ImGui.Button("Create##afformationsave"))
                SaveAsFormation(_formationName.Trim());
        }
        ImUi.HelpMarker("Creates a normal formation (Formation page) with the current slots and assignments: point 1 is the center, unassigned unless someone stands there.");
    }

    private void DrawStatus(AutoFormationSnapshot? snapshot) {
        if (snapshot == null) {
            using (ImRaii.PushColor(ImGuiCol.Text, ImGuiColors.DalamudRed))
                ImGui.TextUnformatted(_controller.LastError);
            return;
        }

        var assigned = snapshot.Slots.Count(s => s.Cid != 0);
        ImUi.TextMuted($"{assigned} of {snapshot.Slots.Count} slots assigned");
    }

    private void DrawButtons() {
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var width = (ImGui.GetContentRegionAvail().X - spacing * 2) / 3f;
        var size = new Vector2(width, 0);
        using (ImRaii.Disabled(_controller.Current == null)) {
            if (ImUi.ButtonStyled("Start##afstart", ImUiTone.Success, size))
                Execute();
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("Sends the formation to every client");
        ImGui.SameLine();
        if (ImUi.ButtonStyled("Stop##afstop", ImUiTone.Danger, size))
            _controller.Stop();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Stops the movement on every client");
        ImGui.SameLine();
        var fromFormation = Settings.Source == AutoFormationSource.Formation;
        if (ImGui.Button("Default##afdefault", size)) {
            if (fromFormation) {
                Settings.FormationScale = 1f;
                Settings.Shape.RotationDegrees = 0f;
                Settings.Shape.FacingOffsetDegrees = 0f;
            } else {
                Settings.Shape = AutoFormationShape.DefaultsFor(Settings.Shape.Type);
            }
            _controller.Shift = 0;
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(fromFormation ? "Scale 1, no rotation, no facing offset" : "Default parameters for this shape");
    }

    private void Execute() {
        if (_controller.Execute())
            _lastExecuteMs = Environment.TickCount64;
        _dirty = false;
    }

    /// <summary>Auto-apply and the (local) save when the settings change.</summary>
    private void HandleChanges() {
        var hash = SettingsHash();
        if (hash != _lastSettingsHash) {
            if (_lastSettingsHash != 0) {
                _dirty = true;
                _saveDirty = true;
            }
            _lastSettingsHash = hash;
        }

        var editing = ImGui.IsAnyItemActive();
        if (_saveDirty && !editing) {
            _saveDirty = false;
            _config.Save();
        }

        // still choosing where: the click sends it
        if (_controller.PickingPosition) {
            _dirty = false;
            return;
        }

        if (!_dirty || !Settings.AutoApply)
            return;
        var now = Environment.TickCount64;
        if (!editing || now - _lastExecuteMs >= Settings.AutoApplyDebounceMs) {
            if (_controller.Current != null)
                Execute();
            else
                _dirty = false;
        }
    }

    private int SettingsHash() {
        var s = Settings;
        var shape = s.Shape;
        var hash = new HashCode();
        hash.Add(shape.Type);
        hash.Add(shape.Radius);
        hash.Add(shape.Radius2);
        hash.Add(shape.Width);
        hash.Add(shape.Depth);
        hash.Add(shape.Spacing);
        hash.Add(shape.IntParameter);
        hash.Add(shape.FaceMode);
        hash.Add(shape.RotationDegrees);
        hash.Add(shape.FacingOffsetDegrees);
        hash.Add(shape.PointCount);
        hash.Add(s.Source);
        hash.Add(s.FormationName);
        hash.Add(s.FormationScale);
        hash.Add(s.FormationCenterOnMiddle);
        hash.Add(s.FormationSavedAssignments);
        hash.Add(s.GroupName);
        hash.Add(s.OnlineOnly);
        hash.Add(s.AssignmentMode);
        hash.Add(s.CallerInCenter);
        hash.Add(s.AnchorSource);
        hash.Add(s.AnchorName);
        hash.Add(s.Orientation);
        hash.Add(s.MovementMode);
        hash.Add(s.MaxDistance);
        hash.Add(_controller.Shift);
        hash.Add(_controller.FixedPosition);
        // UI-only settings: saved, but they do not trigger auto-apply on their own
        var result = hash.ToHashCode();
        return result == 0 ? 1 : result;
    }

    private void SaveAsFormation(string name) {
        if (_config.Formations.Any(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) {
            DalamudApi.ShowNotification($"A formation named '{name}' already exists", NotificationType.Warning, 4000);
            return;
        }
        var snapshot = _controller.Current;
        if (snapshot == null) {
            DalamudApi.ShowNotification($"Auto Formation: {_controller.LastError}", NotificationType.Error, 4000);
            return;
        }

        // saved formations turn with the anchor's facing: keep the rotation slider, drop the orientation
        var sliderRotation = Settings.Shape.RotationDegrees * Angle.DegToRad;
        var formation = new Formation { Name = name };
        var centerSlot = snapshot.Plan.Slots.FirstOrDefault(s => s.IsCenter);
        ulong centerCid = centerSlot?.Cid ?? 0;
        if (centerCid == 0 && Settings.AnchorSource == AutoFormationAnchorSource.Self && Settings.CallerInCenter)
            centerCid = DalamudApi.PlayerState.ContentId;
        if (centerCid == 0 && snapshot.AnchorContentId != 0 && Settings.AnchorSource != AutoFormationAnchorSource.Self)
            centerCid = snapshot.AnchorContentId;

        formation.Points.Add(new FormationPoint { Offset = Vector3.Zero, Cids = centerCid != 0 ? [centerCid] : [] });
        foreach (var slot in snapshot.Plan.Slots.Where(s => !s.IsCenter)) {
            var (offset, angle) = AutoFormationPlanner.ToFrame(slot.Offset, slot.AngleDegrees, sliderRotation, 0f);
            formation.Points.Add(new FormationPoint {
                Offset = offset,
                Angle = angle,
                Cids = slot.Cid != 0 ? [slot.Cid] : [],
            });
        }

        _config.Formations.Add(formation);
        _configSync.Save();
        _formationName = string.Empty;
        DalamudApi.ShowNotification($"Formation '{name}' created ({formation.Points.Count} points)", NotificationType.Success, 4000);
    }

    // ---- layout: label on the left, control filling the row, help marker on the right (see ShapeControls) ----

    private const string ResetHint = ShapeControls.ResetHint;

    private static float HelpWidth => ShapeControls.HelpWidth;

    private static void Row(string label) => ShapeControls.Row(label, LabelWidth);
}
