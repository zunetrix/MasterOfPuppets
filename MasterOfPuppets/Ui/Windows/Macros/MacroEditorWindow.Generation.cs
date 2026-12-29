using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Formations;
using MasterOfPuppets.Movement;

namespace MasterOfPuppets;

internal partial class MacroEditorWindow {
    private int _macroGenMode;
    private int _macroGenSource;
    private int _macroGenFormationIndex;
    private float _macroGenTravelSecondsPerUnit = 0.2f;
    private int _macroGenStep = 1;
    private bool _macroGenReverse;
    private int _macroGenExistingFormationCommandStyle;
    private int _macroGenFormationMoveMode;
    private bool _macroGenShapeUsePath = true;

    private readonly RouteWorldEditor _routeEditor = new();
    private readonly RouteWorldDrawer _routeDrawer;
    // who takes part in the path being drawn: the formation chosen when it began, and the current character's point
    private Formation? _drawnRouteAssignments;
    private int _drawnRouteOriginIndex;
    /// <summary>The points as edited in the world, in place of the ones of the shape or the formation.</summary>
    private Formation? _editedRoute;
    private int _editedRouteOriginIndex;
    private int _macroGenFormationMoveAnchorMode;
    private bool _macroGenLinkPetTraversalToMovement = true;
    private int _macroGenPetStep = 1;
    private bool _macroGenPetReverse;
    private string _macroGenPetActionCommand = "/pac \"Place\" <t>";

    private FormationShapeType _macroGenShapeType = FormationShapeType.Circle;
    private int _macroGenShapeCount = 8;
    private int _macroGenLastShapeAssignmentFormationIndex = -1;
    private float _macroGenShapeRadius = 5f;
    private float _macroGenShapeRadius2 = 3f;
    private float _macroGenShapeWidth = 8f;
    private float _macroGenShapeDepth = 4f;
    private float _macroGenShapeSpacing = 1.5f;
    private float _macroGenShapeAngleOffset;
    private int _macroGenShapeParamInt = 4;
    private int _macroGenShapeFaceMode = (int)FormationShapeFaceMode.Inward;
    private int _macroGenShapeAnchorMode = (int)FormationShapeAnchorMode.AnchorAtCenter;

    private static readonly string[] MacroGeneratorModeNames = ["Movement", "Pet Placement", "Movement + Pet Placement"];
    private static readonly string[] MacroGeneratorSourceNames = ["Existing Formation", "Generated Shape"];
    private static readonly string[] MacroGeneratorDirectionNames = ["Forward through point order", "Backward through point order"];
    private static readonly string[] MacroGeneratorExistingFormationCommandStyleNames = ["Broadcast formation move", "Local point commands", "Path per character"];
    private static readonly string[] MacroGeneratorMovementModeNames = ["Precise", "Natural (live tracking, preserve walk/run)"];
    private static readonly string[] MacroGeneratorBroadcastAnchorModeNames = ["Controller", "Controller target", "Controller focus target"];
    private static readonly string[] MacroGeneratorLocalPointAnchorModeNames = ["Point 1", "Point 1 target", "Point 1 focus target"];

    private void DrawMacroCommandGeneratorModal() {
        ImGui.SetNextWindowSize(new Vector2(520f, 0f), ImGuiCond.FirstUseEver);
        if (!ImGui.BeginPopupModal("Generate Commands##MacroCommandGenerator", ImGuiWindowFlags.AlwaysAutoResize))
            return;

        var formations = _config.Formations;
        if (formations.Count == 0) {
            ImGui.TextDisabled("Create or import a formation before generating macro commands.");
            DrawMacroGeneratorCancelButton();
            ImGui.EndPopup();
            return;
        }

        _macroGenFormationIndex = Math.Clamp(_macroGenFormationIndex, 0, formations.Count - 1);
        var selectedFormation = formations[_macroGenFormationIndex];

        ImGui.TextWrapped("This inserts commands for characters assigned to the selected formation. Point 1 is the formation origin.");
        ImGui.Separator();

        var localCid = DalamudApi.PlayerState.ContentId;
        var originResolved = FormationMacroGenerator.TryResolveAssignedPointIndex(selectedFormation, localCid, _config.CidsGroups, out var originPointIndex);
        var originLabel = originResolved
            ? FormatMacroGeneratorPointLabel(selectedFormation, originPointIndex)
            : "Current character is not assigned to this formation.";

        DrawMacroGeneratorSectionTitle("Source");

        DrawMacroGeneratorLabel("Mode", "What kind of commands to insert. Existing formation movement inserts one origin command containing one movement line per step. Generated shape movement inserts one /moppath, or /mopmoverelativeto steps, per character. Pet Placement targets each destination and runs the pet action.");
        ImGui.SetNextItemWidth(220);
        ImGui.Combo("##macroGenMode", ref _macroGenMode, MacroGeneratorModeNames, MacroGeneratorModeNames.Length);

        DrawMacroGeneratorLabel("Generate from", "Use an existing formation as-is, or generate a new shape while copying character assignments from a formation.");
        ImGui.SetNextItemWidth(220);
        if (ImGui.Combo("##macroGenSource", ref _macroGenSource, MacroGeneratorSourceNames, MacroGeneratorSourceNames.Length))
            _editedRoute = null;

        DrawMacroGeneratorLabel(
            _macroGenSource == 0 ? "Formation" : "Character assignments",
            _macroGenSource == 0
                ? "The formation whose points and assigned characters/groups will be used."
                : "The formation used only to decide which characters/groups receive generated shape commands. Assignments are copied by point number.");
        ImGui.SetNextItemWidth(220);
        var formationNames = formations.Select(f => f.Name).ToArray();
        if (ImGui.Combo("##macroGenFormation", ref _macroGenFormationIndex, formationNames, formationNames.Length))
            _editedRoute = null;
        selectedFormation = formations[_macroGenFormationIndex];

        originResolved = FormationMacroGenerator.TryResolveAssignedPointIndex(selectedFormation, localCid, _config.CidsGroups, out originPointIndex);
        originLabel = originResolved
            ? FormatMacroGeneratorPointLabel(selectedFormation, originPointIndex)
            : "Current character is not assigned to this formation.";
        if (_editedRoute != null && UsesRelativeMoves)
            originPointIndex = _editedRouteOriginIndex;

        if (_macroGenSource == 1) {
            ImGui.Separator();
            DrawMacroGeneratorSectionTitle("Shape");
            using (ImRaii.Disabled(_editedRoute != null))
                DrawMacroGeneratorShapeControls(selectedFormation.Points.Count);
        }

        ImGui.Separator();
        DrawMacroGeneratorSectionTitle("Route");
        DrawMacroGeneratorRouteControls(selectedFormation, originResolved, originPointIndex);

        ImGui.Separator();
        if (_macroGenMode != (int)FormationMacroGeneratorMode.PetPlacement) {
            DrawMacroGeneratorSectionTitle("Movement");
            DrawMacroGeneratorMovementControls();
        }

        if (_macroGenMode != (int)FormationMacroGeneratorMode.Movement) {
            DrawMacroGeneratorSectionTitle("Pet Placement");
            DrawMacroGeneratorPetControls();
        }

        DrawMacroGeneratorAdvancedControls();

        ImGui.Separator();

        var preview = PreviewGeneratedMacroCommands(selectedFormation, originResolved, originPointIndex);
        ImGui.TextWrapped($"Origin: {originLabel}");
        ImGui.TextWrapped(preview.Message);
        if (preview.Warnings.Count > 0)
            ImGui.TextDisabled($"{preview.Warnings.Count} warning(s). Insert will show details.");

        var disableInsert = !preview.CanInsert;
        using (ImRaii.Disabled(disableInsert)) {
            if (ImGui.Button("Insert Commands##macroGenInsert", new Vector2(140, 0))) {
                InsertGeneratedMacroCommands(selectedFormation, originPointIndex);
                ImGui.CloseCurrentPopup();
            }
        }

        ImGui.SameLine();
        DrawMacroGeneratorCancelButton();

        ImGui.EndPopup();
    }

    /// <summary>Shows the points in the world around the current character, with the button to edit them there.</summary>
    private void DrawMacroGeneratorRouteControls(Formation assignmentFormation, bool originResolved, int originPointIndex) {
        var route = BuildMacroGeneratorSourceFormation(assignmentFormation);
        var player = DalamudApi.ObjectTable.LocalPlayer;
        var unavailable = GetRouteUnavailableReason(player != null, originResolved);
        var cannotEdit = unavailable
            ?? (!UsesRelativeMoves ? "To edit the points: Advanced > Command style > Path per character."
                : !route.Points.IndexExists(originPointIndex) ? "The shape has no point for the current character: increase the point count."
                : null);

        if (cannotEdit == null && player != null)
            _routeEditor.DrawRoute(route, originPointIndex, _macroGenStep, player.Position, player.Rotation);

        DrawMacroGeneratorLabel("Points", "They are drawn in the world, around the current character. Edit them there to change the route; the saved formation is not changed.");
        using (ImRaii.Disabled(cannotEdit != null)) {
            if (ImGui.Button("Edit in the world##macroGenEditRoute")) {
                _editedRoute = route;
                _editedRouteOriginIndex = originPointIndex;
                _routeEditor.Begin(route, originPointIndex);
                ImGui.CloseCurrentPopup();
            }
        }
        ImGui.SameLine();
        var cannotDraw = unavailable
            ?? (_macroGenMode != (int)FormationMacroGeneratorMode.Movement ? "A path can be drawn only in the Movement mode." : null);
        using (ImRaii.Disabled(cannotDraw != null)) {
            if (ImGui.Button("Draw path##macroGenDrawRoute")) {
                _drawnRouteAssignments = assignmentFormation.Clone();
                _drawnRouteOriginIndex = FormationMacroGenerator.TryResolveAssignedPointIndex(
                    assignmentFormation, DalamudApi.PlayerState.ContentId, _config.CidsGroups, out var index) ? index : 0;
                _routeDrawer.Begin();
                ImGui.CloseCurrentPopup();
            }
        }
        ImUi.HelpMarker("Draw path: draw a new route on the ground, around the current character. The other characters of the formation start spread along it, and it becomes one /moppath per character.");
        if (_editedRoute != null && UsesRelativeMoves) {
            ImGui.SameLine();
            if (ImGui.Button("Discard edits##macroGenDiscardRoute"))
                _editedRoute = null;
            ImGui.SameLine();
            ImGui.TextDisabled($"{route.Points.Count} edited points");
        }
        if (cannotEdit != null)
            ImUi.TextMuted(cannotEdit);
        if (cannotDraw != null && cannotDraw != cannotEdit)
            ImUi.TextMuted(cannotDraw);
    }

    /// <summary>Why there is no route around the current character, null when there is one.</summary>
    private string? GetRouteUnavailableReason(bool loggedIn, bool originResolved) =>
        _macroGenMode == (int)FormationMacroGeneratorMode.PetPlacement ? "Pet Placement does not move the characters."
        : !loggedIn ? "Log in to see the points in the world."
        : !originResolved ? "The current character has to be on a point of this formation."
        : null;

    /// <summary>The world editor takes the place of the generator while it is open, because a modal keeps the mouse.</summary>
    private void DrawMacroGeneratorRouteEditor() {
        if (!_routeEditor.IsEditing)
            return;
        if (_editedRoute == null || DalamudApi.ObjectTable.LocalPlayer is not { } player) {
            _routeEditor.End();
            return;
        }

        _routeEditor.DrawRoute(_editedRoute, _editedRouteOriginIndex, _macroGenStep, player.Position, player.Rotation);
        if (_routeEditor.DrawEditor(ref _editedRoute, ref _editedRouteOriginIndex, player.Position, player.Rotation))
            return;
        _routeEditor.End();
        _openGenerator = true;
    }

    /// <summary>Like the editor above, for a path drawn from nothing. Cancelling keeps the route there was.</summary>
    private void DrawMacroGeneratorRouteDrawer() {
        if (!_routeDrawer.IsDrawing)
            return;
        if (_drawnRouteAssignments == null || DalamudApi.ObjectTable.LocalPlayer is not { } player) {
            EndRouteDrawing();
            return;
        }

        var result = _routeDrawer.Draw(player.Position);
        if (result == RouteDrawingResult.Drawing)
            return;
        if (result == RouteDrawingResult.Done) {
            var path = _routeDrawer.Points
                .Select(point => FormationMath.ToMopRelative(point, 0f, player.Position, player.Rotation).Offset with { Y = 0f })
                .ToList();
            var assignments = _drawnRouteAssignments.Points;
            _editedRoute = RouteDrawing.BuildRoute(
                path,
                assignments[_drawnRouteOriginIndex],
                assignments.Where((_, i) => i != _drawnRouteOriginIndex));
            _editedRouteOriginIndex = 0;

            // the only way to run it: in the order it was drawn, as one /moppath
            _macroGenExistingFormationCommandStyle = 2;
            _macroGenShapeUsePath = true;
            _macroGenStep = 1;
            _macroGenReverse = false;
        }
        EndRouteDrawing();
        _openGenerator = true;
    }

    private void EndRouteDrawing() {
        _routeDrawer.End();
        _drawnRouteAssignments = null;
    }

    private static void DrawMacroGeneratorCancelButton() {
        if (ImGui.Button("Cancel##macroGenCancel", new Vector2(100, 0)))
            ImGui.CloseCurrentPopup();
    }

    private void DrawMacroGeneratorMovementControls() {
        var originName = GetLocalPlayerNameWorld();
        DrawMacroGeneratorLabel("Current character", "Local point macros must be started by point 1.");
        ImGui.TextDisabled(string.IsNullOrWhiteSpace(originName) ? "Could not resolve current character." : originName);

        if (_macroGenSource == 0) {
            ImGui.TextDisabled("Existing formations can use broadcast steps, local point commands or a path (Advanced).");
            ImUi.HelpMarker("Broadcast uses controller steps. Local point commands run on each assigned client. Path per character goes through every point in one /moppath, without stopping.");
        } else if (_macroGenMode == (int)FormationMacroGeneratorMode.Movement) {
            DrawMacroGeneratorLabel("Single path", "One /moppath per character: goes through every point at a constant speed, without stopping. Off = a move and a wait for each point.");
            ImGui.Checkbox("##macroGenShapeUsePath", ref _macroGenShapeUsePath);
        }

        DrawMacroGenFloat("Seconds per unit", UsesPathCommand
                ? $"Seconds to cover each unit of the path: {Math.Clamp(1f / Math.Max(0.01f, _macroGenTravelSecondsPerUnit), MovementPath.MinSpeed, MovementPath.MaxSpeed):F1} units per second."
                : "Wait seconds per unit of path distance.", ref _macroGenTravelSecondsPerUnit, 0.01f, 0.01f, 10f, "%.2f");
        if (UsesPathCommand)
            return;
        DrawMacroGeneratorLabel("Global delay", "Subtracted from /mopwait because the macro engine adds it after each command.");
        ImGui.TextDisabled($"{_config.DelayBetweenActions:F2}s");
    }

    private bool UsesPathCommand =>
        _macroGenMode == (int)FormationMacroGeneratorMode.Movement
        && (_macroGenSource == 1 ? _macroGenShapeUsePath : _macroGenExistingFormationCommandStyle == 2);

    /// <summary>Coordinates written in the macro, turned to where the current character faces now.</summary>
    private bool UsesRelativeMoves =>
        _macroGenMode != (int)FormationMacroGeneratorMode.PetPlacement
        && (_macroGenSource == 1 || _macroGenExistingFormationCommandStyle == 2);

    private void DrawMacroGeneratorPetControls() {
        DrawMacroGeneratorLabel("Pet action", "Command to run after targeting each destination.");
        ImGui.SetNextItemWidth(220);
        ImGui.InputText("##macroGenPetAction", ref _macroGenPetActionCommand, 256);
    }

    private void DrawMacroGeneratorShapeControls(int assignmentPointCount) {
        if (_macroGenLastShapeAssignmentFormationIndex != _macroGenFormationIndex) {
            _macroGenShapeCount = Math.Max(1, assignmentPointCount);
            _macroGenLastShapeAssignmentFormationIndex = _macroGenFormationIndex;
        }

        DrawMacroGeneratorLabel("Shape", "Shape used to create movement points.");
        ImGui.SetNextItemWidth(220);
        int shapeTypeInt = (int)_macroGenShapeType;
        if (ImGui.Combo("##macroGenShape", ref shapeTypeInt, FormationShapeGenerator.ShapeNames, FormationShapeGenerator.ShapeNames.Length))
            _macroGenShapeType = (FormationShapeType)shapeTypeInt;

        _macroGenShapeCount = Math.Max(1, _macroGenShapeCount);
        DrawMacroGenInt("Point count", "Number of generated points.", ref _macroGenShapeCount, 1, 64);
        if (_macroGenShapeCount != assignmentPointCount)
            ImGui.TextDisabled("Assignments are copied by point index; unmatched shape points are unassigned.");

        DrawMacroGeneratorLabel("Anchor mode", "Where point 1 is placed in the generated shape.");
        ImGui.SetNextItemWidth(180);
        ImGui.Combo("##macroGenShapeAnchor", ref _macroGenShapeAnchorMode, FormationShapeGenerator.AnchorModeNames, FormationShapeGenerator.AnchorModeNames.Length);

        DrawMacroGeneratorShapeParameterControls();

        DrawMacroGenFloat("Rotation offset", "Rotates generated points before commands are created.", ref _macroGenShapeAngleOffset, 1f, -180f, 180f, "%.0f deg");
        DrawMacroGeneratorLabel("Facing", "Facing direction assigned to generated points.");
        ImGui.SetNextItemWidth(160);
        ImGui.Combo("##macroGenShapeFace", ref _macroGenShapeFaceMode, FormationShapeGenerator.FaceModeNames, FormationShapeGenerator.FaceModeNames.Length);
    }

    private void DrawMacroGeneratorShapeParameterControls() {
        switch (_macroGenShapeType) {
            case FormationShapeType.Circle:
            case FormationShapeType.FigureEight:
            case FormationShapeType.Heart:
            case FormationShapeType.Arc:
            case FormationShapeType.Lissajous:
                DrawMacroGenFloat("Radius / scale", "Overall size of the generated shape.", ref _macroGenShapeRadius);
                break;
            case FormationShapeType.Rectangle:
                DrawMacroGenFloat("Width", "Horizontal size of the generated rectangle.", ref _macroGenShapeWidth);
                DrawMacroGenFloat("Depth", "Vertical size of the generated rectangle.", ref _macroGenShapeDepth);
                break;
            case FormationShapeType.Line:
            case FormationShapeType.Chevron:
                DrawMacroGenFloat("Spacing", "Distance between neighboring generated points.", ref _macroGenShapeSpacing);
                break;
            case FormationShapeType.Cross:
                DrawMacroGenFloat("Spacing", "Distance between neighboring generated points.", ref _macroGenShapeSpacing);
                DrawMacroGenFloat("Arm length", "Length of each cross arm.", ref _macroGenShapeWidth);
                break;
            case FormationShapeType.StaggeredLine:
            case FormationShapeType.Zigzag:
                DrawMacroGenFloat("Step spacing", "Distance between neighboring generated points along the path.", ref _macroGenShapeSpacing);
                DrawMacroGenFloat("Amplitude / depth", "Side-to-side or front-to-back offset of the generated points.", ref _macroGenShapeRadius);
                break;
            case FormationShapeType.Spiral:
                DrawMacroGenFloat("Radial step", "How quickly the spiral moves away from the center.", ref _macroGenShapeRadius);
                DrawMacroGenFloat("Rotations", "Number of turns in the spiral.", ref _macroGenShapeRadius2);
                break;
            case FormationShapeType.LogarithmicSpiral:
                DrawMacroGenFloat("A parameter", "Base scale of the logarithmic spiral.", ref _macroGenShapeRadius);
                DrawMacroGenFloat("B parameter", "Growth rate of the logarithmic spiral.", ref _macroGenShapeRadius2);
                break;
            case FormationShapeType.Polygon:
            case FormationShapeType.StarPolygon:
                DrawMacroGenFloat("Radius", "Distance from the center to the generated polygon points.", ref _macroGenShapeRadius);
                DrawMacroGenInt("Sides", "Number of polygon sides used to generate the path.", ref _macroGenShapeParamInt, 3, 32);
                break;
            case FormationShapeType.Rose:
                DrawMacroGenFloat("Radius", "Overall size of the rose curve.", ref _macroGenShapeRadius);
                DrawMacroGenInt("Petals", "Number of rose petals in the generated path.", ref _macroGenShapeParamInt, 1, 32);
                break;
            case FormationShapeType.Star:
                DrawMacroGenFloat("Outer radius", "Distance from center to outer star points.", ref _macroGenShapeRadius);
                DrawMacroGenFloat("Inner radius", "Distance from center to inner star points.", ref _macroGenShapeRadius2);
                DrawMacroGenInt("Points", "Number of star tips.", ref _macroGenShapeParamInt, 2, 32);
                break;
            case FormationShapeType.SpokedWheel:
                DrawMacroGenFloat("Outer radius", "Distance from center to outer wheel points.", ref _macroGenShapeRadius);
                DrawMacroGenFloat("Inner radius", "Distance from center to inner wheel points.", ref _macroGenShapeRadius2);
                DrawMacroGenInt("Spokes", "Number of wheel spokes.", ref _macroGenShapeParamInt, 1, 32);
                break;
            case FormationShapeType.Ellipse:
                DrawMacroGenFloat("Radius X", "Horizontal radius of the ellipse.", ref _macroGenShapeRadius);
                DrawMacroGenFloat("Radius Z", "Vertical radius of the ellipse.", ref _macroGenShapeRadius2);
                break;
            case FormationShapeType.SineWave:
                DrawMacroGenFloat("Amplitude", "Height of the sine wave.", ref _macroGenShapeRadius);
                DrawMacroGenFloat("Wavelength", "Distance between wave repeats.", ref _macroGenShapeRadius2);
                DrawMacroGenFloat("Total length", "Total horizontal length of the generated wave.", ref _macroGenShapeWidth);
                break;
            case FormationShapeType.Grid:
                DrawMacroGenFloat("X spacing", "Horizontal spacing between grid points.", ref _macroGenShapeSpacing);
                DrawMacroGenFloat("Z spacing", "Vertical spacing between grid points.", ref _macroGenShapeWidth);
                DrawMacroGenInt("Columns", "Number of grid columns.", ref _macroGenShapeParamInt, 1, 32);
                break;
            case FormationShapeType.Hypotrochoid:
                DrawMacroGenFloat("R", "Outer radius parameter for the hypotrochoid.", ref _macroGenShapeRadius);
                DrawMacroGenFloat("r", "Inner radius parameter for the hypotrochoid.", ref _macroGenShapeRadius2);
                DrawMacroGenFloat("d", "Pen distance parameter for the hypotrochoid.", ref _macroGenShapeWidth);
                DrawMacroGenFloat("Rotations", "Number of rotations used to trace the curve.", ref _macroGenShapeDepth);
                break;
            case FormationShapeType.RingWithCenter:
                DrawMacroGenFloat("Radius", "Radius of the outer ring.", ref _macroGenShapeRadius);
                DrawMacroGenInt("Center points", "Number of generated points placed in the center before ring points.", ref _macroGenShapeParamInt, 1, 16);
                break;
        }
    }

    private void DrawMacroGeneratorAdvancedControls() {
        if (!ImGui.CollapsingHeader("Advanced##macroGenAdvanced"))
            return;

        var movementEnabled = _macroGenMode != (int)FormationMacroGeneratorMode.PetPlacement;
        var petEnabled = _macroGenMode != (int)FormationMacroGeneratorMode.Movement;
        var existingFormationMovement = _macroGenSource == 0 && movementEnabled;

        if (movementEnabled) {
            DrawMacroGenInt("Movement stride", "Point skip amount for movement steps.", ref _macroGenStep, 1, 64);

            DrawMacroGeneratorLabel("Movement direction", "Point order for movement steps.");
            var direction = _macroGenReverse ? 1 : 0;
            ImGui.SetNextItemWidth(220);
            if (ImGui.Combo("##macroGenDirection", ref direction, MacroGeneratorDirectionNames, MacroGeneratorDirectionNames.Length))
                _macroGenReverse = direction == 1;
        }

        if (existingFormationMovement) {
            DrawMacroGeneratorLabel("Command style", "Broadcast sends controller steps. Local point commands run on each assigned client. Path per character goes through every point in one /moppath, turned to where the current character faces now.");
            ImGui.SetNextItemWidth(220);
            ImGui.Combo("##macroGenExistingFormationCommandStyle", ref _macroGenExistingFormationCommandStyle, MacroGeneratorExistingFormationCommandStyleNames, MacroGeneratorExistingFormationCommandStyleNames.Length);

        }

        if (existingFormationMovement && !UsesRelativeMoves) {
            DrawMacroGeneratorLabel("Movement mode", "Precise stops on each point. Natural follows the origin while it moves. To go through the points without stopping, use the command style Path per character.");
            ImGui.SetNextItemWidth(160);
            ImGui.Combo("##macroGenFormationMoveMode", ref _macroGenFormationMoveMode, MacroGeneratorMovementModeNames, MacroGeneratorMovementModeNames.Length);

            var localPointCommands = _macroGenExistingFormationCommandStyle == 1;
            var anchorNames = localPointCommands
                ? MacroGeneratorLocalPointAnchorModeNames
                : MacroGeneratorBroadcastAnchorModeNames;
            _macroGenFormationMoveAnchorMode = Math.Clamp(_macroGenFormationMoveAnchorMode, 0, anchorNames.Length - 1);
            DrawMacroGeneratorLabel(
                "Origin",
                localPointCommands
                    ? "Where point 1 is placed ($mop_origin, $mop_origin_target, or $mop_origin_ftarget). Run local point macros from point 1."
                    : "Where the controller places the formation (self, target, or focus target).");
            ImGui.SetNextItemWidth(160);
            ImGui.Combo("##macroGenFormationMoveAnchor", ref _macroGenFormationMoveAnchorMode, anchorNames, anchorNames.Length);
        }

        if (petEnabled) {
            DrawMacroGeneratorLabel("Pet follows movement", "Use movement stride and direction for pet targeting.");
            ImGui.Checkbox("##macroGenLinkPetTraversal", ref _macroGenLinkPetTraversalToMovement);

            if (!_macroGenLinkPetTraversalToMovement) {
                DrawMacroGenInt("Pet stride", "Point skip amount for pet targets.", ref _macroGenPetStep, 1, 64);

                DrawMacroGeneratorLabel("Pet direction", "Point order for pet targets.");
                var petDirection = _macroGenPetReverse ? 1 : 0;
                ImGui.SetNextItemWidth(220);
                if (ImGui.Combo("##macroGenPetDirection", ref petDirection, MacroGeneratorDirectionNames, MacroGeneratorDirectionNames.Length))
                    _macroGenPetReverse = petDirection == 1;
            }
        }

        ImGui.TextDisabled("Generated commands always loop back to the first destination.");
    }

    private static void DrawMacroGeneratorSectionTitle(string label) {
        ImGui.Text(label);
        ImGui.Separator();
    }

    private static void DrawMacroGeneratorLabel(string label, string help) {
        ImGui.Text(label);
        ImUi.HelpMarker(help);
        ImGui.SameLine(180);
    }

    private static void DrawMacroGenFloat(string label, string help, ref float value, float speed = 0.1f, float min = 0f, float max = 100f, string format = "%.1f") {
        DrawMacroGeneratorLabel(label, help);
        ImGui.SetNextItemWidth(140);
        ImGui.DragFloat($"##macroGen_{label}", ref value, speed, min, max, format);
    }

    private static void DrawMacroGenInt(string label, string help, ref int value, int min, int max) {
        DrawMacroGeneratorLabel(label, help);
        ImGui.SetNextItemWidth(110);
        ImGui.DragInt($"##macroGen_{label}", ref value, 0.2f, min, max);
    }

    private MacroCommandGeneratorPreview PreviewGeneratedMacroCommands(
        Formation assignmentFormation,
        bool originResolved,
        int originPointIndex) {
        if (!originResolved)
            return new MacroCommandGeneratorPreview(false, "Current character must be assigned to the selected formation before commands can be generated.", []);

        var sourceFormation = BuildMacroGeneratorSourceFormation(assignmentFormation);
        if (!sourceFormation.Points.IndexExists(originPointIndex))
            return new MacroCommandGeneratorPreview(false, "The generated shape does not have the point assigned to your current character.", []);

        var movementEnabled = _macroGenMode != (int)FormationMacroGeneratorMode.PetPlacement;
        var useLocalFormationPointCommand = _macroGenSource == 0
            && movementEnabled
            && _macroGenExistingFormationCommandStyle == 1;
        if (useLocalFormationPointCommand && originPointIndex != FormationPointMovement.AnchorPointIndex)
            return new MacroCommandGeneratorPreview(false, "Local point commands must be started by point 1.", []);
        if (UsesRelativeMoves && string.IsNullOrWhiteSpace(GetLocalPlayerNameWorld()))
            return new MacroCommandGeneratorPreview(false, "Current character name/world must be resolved before movement commands can be created.", []);
        if (UsesRelativeMoves && GetLocalPlayerRotation() == null)
            return new MacroCommandGeneratorPreview(false, "Current character rotation must be resolved before movement commands can be created.", []);

        var result = GenerateMacroCommands(sourceFormation, originPointIndex);
        if (result.Macro.Commands.Count == 0)
            return new MacroCommandGeneratorPreview(false, "No commands can be generated from the currently assigned formation points.", result.Warnings);

        var insertIndex = MacroItem.Commands.IndexExists(SelectedCommandIndex)
            ? SelectedCommandIndex + 1
            : MacroItem.Commands.Count;
        var insertionText = MacroItem.Commands.Count == 0
            ? "at the start of this macro"
            : $"after command {insertIndex}";

        var message = $"Will insert {result.Macro.Commands.Count} command(s) {insertionText}.";
        if (UsesPathCommand) {
            message = $"Will insert {result.Macro.Commands.Count} path command(s) {insertionText}.";
        } else if (_macroGenSource == 0 && movementEnabled) {
            var petCommands = Math.Max(0, result.Macro.Commands.Count - 1);
            var movementSteps = Math.Max(0, sourceFormation.Points.Count - 1);
            if (_macroGenExistingFormationCommandStyle == 0) {
                message = _macroGenMode == (int)FormationMacroGeneratorMode.Movement
                    ? $"Will insert 1 origin movement command containing {movementSteps} movement step(s) {insertionText}."
                    : $"Will insert 1 origin movement command containing {movementSteps} movement step(s) + {petCommands} pet command(s) {insertionText}.";
            } else {
                message = _macroGenMode == (int)FormationMacroGeneratorMode.Movement
                    ? $"Will insert {result.Macro.Commands.Count} local point movement command(s) {insertionText}."
                    : $"Will insert local point movement commands + {petCommands} pet command(s) {insertionText}.";
            }
        } else if (_macroGenSource == 1 && movementEnabled) {
            message = $"Will insert {result.Macro.Commands.Count} generated shape command(s) {insertionText}.";
        }

        return new MacroCommandGeneratorPreview(true, message, result.Warnings);
    }

    private FormationMacroGenerationResult GenerateMacroCommands(Formation sourceFormation, int originPointIndex) {
        var useFormationMove = _macroGenSource == 0
            && _macroGenMode != (int)FormationMacroGeneratorMode.PetPlacement
            && _macroGenExistingFormationCommandStyle == 0;
        var useLocalFormationPointCommand = _macroGenSource == 0
            && _macroGenMode != (int)FormationMacroGeneratorMode.PetPlacement
            && _macroGenExistingFormationCommandStyle == 1;
        var originName = GetLocalPlayerNameWorld();
        var result = FormationMacroGenerator.GenerateLoopMacroWithDiagnostics(
            sourceFormation,
            new FormationMacroGeneratorOptions {
                MacroName = MacroItem.Name,
                Mode = (FormationMacroGeneratorMode)_macroGenMode,
                AnchorPointIndex = useLocalFormationPointCommand ? FormationPointMovement.AnchorPointIndex : originPointIndex,
                OriginReference = originName,
                UseFormationMoveCommand = useFormationMove,
                UseLocalFormationPointCommand = useLocalFormationPointCommand,
                UsePathCommand = UsesPathCommand,
                FormationMoveName = sourceFormation.Name,
                OriginContentId = DalamudApi.PlayerState.ContentId,
                TravelSecondsPerUnit = _macroGenTravelSecondsPerUnit,
                GlobalDelaySeconds = Math.Max(0f, (float)_config.DelayBetweenActions),
                Step = _macroGenStep,
                Reverse = _macroGenReverse,
                FormationMoveMode = _macroGenFormationMoveMode switch {
                    1 => MovementMode.Natural,
                    _ => MovementMode.Precise,
                },
                FormationMoveAnchorMode = _macroGenFormationMoveAnchorMode switch {
                    2 => FormationMoveAnchorMode.FocusTarget,
                    1 => FormationMoveAnchorMode.Target,
                    _ => FormationMoveAnchorMode.Self,
                },
                ClosedLoop = true,
                UseMatchingGroups = false,
                PetActionCommand = string.IsNullOrWhiteSpace(_macroGenPetActionCommand) ? "/pac \"Place\" <t>" : _macroGenPetActionCommand.Trim(),
                LinkPetTraversalToMovement = _macroGenLinkPetTraversalToMovement,
                PetStep = _macroGenPetStep,
                PetReverse = _macroGenPetReverse,
                TransformRelativeMovesByOriginRotation = UsesRelativeMoves,
                EmitRelativeMoveFacing = UsesRelativeMoves,
                OriginRotationRadians = GetLocalPlayerRotation() ?? 0f,
            },
            _config.CidsGroups,
            _config.Characters);

        return result;
    }

    private void InsertGeneratedMacroCommands(Formation assignmentFormation, int originPointIndex) {
        var sourceFormation = BuildMacroGeneratorSourceFormation(assignmentFormation);
        var result = GenerateMacroCommands(sourceFormation, originPointIndex);

        if (result.Macro.Commands.Count == 0) {
            _dialog.Show("No Commands Generated", "No assigned formation points produced commands.", ImUiTone.Info);
            return;
        }

        var insertIndex = MacroItem.Commands.IndexExists(SelectedCommandIndex)
            ? SelectedCommandIndex + 1
            : MacroItem.Commands.Count;
        MacroItem.Commands.InsertRange(insertIndex, result.Macro.Commands.Select(command => command.Clone()).ToList());
        SelectedCommandIndex = insertIndex;
        _editedRoute = null;

        if (result.Warnings.Count > 0) {
            var warningText = string.Join("\n", result.Warnings.Distinct().Take(8));
            if (result.Warnings.Count > 8)
                warningText += $"\n...and {result.Warnings.Count - 8} more.";
            _dialog.Show("Commands Generated With Warnings", warningText, ImUiTone.Warning);
        } else {
            DalamudApi.ShowNotification($"Inserted {result.Macro.Commands.Count} generated commands", NotificationType.Success, 5000);
        }
    }

    /// <summary>Turns the /mopmoverelativeto loops of this macro into /moppath lines. Saved only with the macro.</summary>
    private void ConvertMovesToPath() {
        var count = MacroPathConverter.Convert(MacroItem, _config.DelayBetweenActions);
        if (count == 0) {
            _dialog.Show("Nothing to convert",
                "Only commands made of /mopmoverelativeto and /mopwait lines around the same character, with an optional /moploop at the end, become a /moppath.",
                ImUiTone.Info);
            return;
        }

        DalamudApi.ShowNotification($"Converted {count} of {MacroItem.Commands.Count} command(s) to /moppath. Save the macro to keep it.", NotificationType.Success, 6000);
    }

    private Formation BuildMacroGeneratorSourceFormation(Formation assignmentFormation) {
        if (_editedRoute != null && UsesRelativeMoves)
            return _editedRoute.Clone();
        if (_macroGenSource == 0)
            return assignmentFormation.Clone();

        var generated = new Formation {
            Name = $"{FormationShapeGenerator.ShapeNames[(int)_macroGenShapeType]} Commands",
            Points = FormationShapeGenerator.Generate(new FormationShapeSpec {
                Type = _macroGenShapeType,
                Count = _macroGenShapeCount,
                Radius = _macroGenShapeRadius,
                Radius2 = _macroGenShapeRadius2,
                Width = _macroGenShapeWidth,
                Depth = _macroGenShapeDepth,
                Spacing = _macroGenShapeSpacing,
                AngleOffsetDegrees = _macroGenShapeAngleOffset,
                IntParameter = _macroGenShapeParamInt,
                FaceMode = (FormationShapeFaceMode)_macroGenShapeFaceMode,
                AnchorMode = (FormationShapeAnchorMode)_macroGenShapeAnchorMode,
            }),
        };

        for (var i = 0; i < generated.Points.Count && i < assignmentFormation.Points.Count; i++) {
            generated.Points[i].Cids = [.. assignmentFormation.Points[i].Cids];
            generated.Points[i].GroupIds = [.. assignmentFormation.Points[i].GroupIds];
        }

        return generated;
    }

    private string FormatMacroGeneratorPointLabel(Formation formation, int pointIndex) {
        if (!formation.Points.IndexExists(pointIndex))
            return $"Point {pointIndex + 1}";

        var point = formation.Points[pointIndex];
        var names = new List<string>();
        names.AddRange(point.Cids
            .Select(cid => _config.Characters.FirstOrDefault(character => character.Cid == cid)?.Name ?? cid.ToString())
            .Where(name => !string.IsNullOrWhiteSpace(name)));
        names.AddRange(point.GroupIds.Select(groupId => $"Group: {groupId}"));

        return names.Count == 0
            ? $"Point {pointIndex + 1}"
            : $"Point {pointIndex + 1}, {string.Join(", ", names)}";
    }

    private static string GetLocalPlayerNameWorld() {
        try {
            if (string.IsNullOrWhiteSpace(DalamudApi.PlayerState.CharacterName))
                return string.Empty;

            var world = DalamudApi.PlayerState.HomeWorld.Value.Name.ToString();
            return string.IsNullOrWhiteSpace(world)
                ? DalamudApi.PlayerState.CharacterName
                : $"{DalamudApi.PlayerState.CharacterName}@{world}";
        } catch {
            return string.Empty;
        }
    }

    private static float? GetLocalPlayerRotation() =>
        DalamudApi.ObjectTable.LocalPlayer?.Rotation;

    private sealed record MacroCommandGeneratorPreview(bool CanInsert, string Message, List<string> Warnings);
}
