using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Extensions;
using MasterOfPuppets.Movement;
using MasterOfPuppets.Resources;

namespace MasterOfPuppets.Debug;

/// <summary>
/// Movement test bench: live position and facing, a destination (typed, from the target or clicked in the world),
/// every way of moving there, and the measured error of each move.
/// </summary>
internal sealed class MovementDebugWidget : Widget {
    private const string PickWindowId = "##MopMovementDebugPick";
    private const int MaxResults = 50;
    private const uint ColorDestination = 0xFF66CC33;   // ABGR: green
    private const uint ColorPath = 0xFF33DDFF;          // yellow
    private const uint ColorWay = 0xAAFFFFFF;

    private enum DestinationKind {
        Absolute,
        Offset,
        OffsetFromFacing,
    }

    private enum MoveMethod {
        MopMove,
        Precise,
        Continuous,
        Forward,
        Natural,
    }

    private static readonly string[] DestinationLabels = ["World position", "Offset, map axes", "Offset, from my facing"];
    private static readonly string[] MethodLabels = ["/mop move", "Formation: precise", "Formation: continuous", "Formation: forward", "Formation: natural"];
    private static readonly string[] CompassNames = ["S", "SE", "E", "NE", "N", "NW", "W", "SW"];

    private readonly MovementManager _movementManager;
    private readonly SimpleInputMovement _simpleInput;
    private readonly MovementEngine _engine;
    private readonly MovementControl _control;
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;

    private readonly MovementProbe _probe = new();
    private readonly List<MovementMeasurement> _results = [];
    private readonly List<Vector3> _path = [];

    private DestinationKind _kind = DestinationKind.Absolute;
    private MoveMethod _method = MoveMethod.MopMove;
    private Vector3 _input;
    private bool _useFacing;
    private float _facingDegrees;
    private float _nudge = 1f;
    private float _precision = 0.1f;
    private string _characterName = string.Empty;
    private bool _showInWorld = true;
    private bool _picking;
    private bool _pickToPath;
    private bool _moveOnPick;
    private bool _stopInRange;
    private Vector3? _hover;
    private Vector3? _returnTo;

    // where the last move went, kept while an offset destination moves along with the character
    private Vector3? _lastDestination;

    private Vector3 _speedPosition;
    private long _speedMs;
    private float _speed;

    public MovementDebugWidget(
        MovementManager movementManager,
        SimpleInputMovement simpleInput,
        MovementEngine engine,
        MovementControl control,
        Configuration config,
        ConfigSync configSync) {
        _movementManager = movementManager;
        _simpleInput = simpleInput;
        _engine = engine;
        _control = control;
        _config = config;
        _configSync = configSync;
    }

    public override void OnHide() {
        _picking = false;
        _hover = null;
        _probe.Cancel();
    }

    public override void Draw() {
        var player = DalamudApi.ObjectTable.LocalPlayer;
        if (player == null) {
            ImUi.TextMuted("Log in to a character first.");
            return;
        }

        UpdateSpeed(player.Position);
        if (_probe.Update(player.Position, player.Rotation, _simpleInput.IsMoving || _engine.IsTurning, Environment.TickCount64) is { } result) {
            _results.Insert(0, result);
            if (_results.Count > MaxResults)
                _results.RemoveAt(MaxResults);
        }

        DrawLiveCard(player);
        DrawDestinationCard(player);
        DrawMoveCard(player);
        DrawResultsCard();
        DrawPathCard(player);

        if (_picking)
            DrawPick(player);
        if (_showInWorld)
            DrawInWorld(player);
    }

    private void DrawLiveCard(IPlayerCharacter player) {
        using var card = ImUi.CollapsibleCard("Now##MovementNow", FontAwesomeIcon.MapMarkerAlt);
        if (!card.Open) return;

        var target = player.TargetObject;
        ImUi.InfoTable("##MovementNowTable",
            ("Position", Format(player.Position)),
            ("Facing", FormatFacing(player.Rotation.Radians())),
            ("Speed", $"{_speed:F2} y/s   ({ImGui.GetIO().Framerate:F0} FPS)"),
            ("Walking", SimpleMovementWalkState.IsWalking ? "Yes" : "No"),
            ("Control mode", GetControlMode()),
            ("Target", target == null ? string.Empty : $"{GameTargetManager.GetTargetName()} ({target.GameObjectId:X})"),
            ("Target position", target == null ? string.Empty : Format(target.Position)),
            ("Target facing", target == null ? string.Empty : FormatFacing(target.Rotation.Radians())),
            ("Target distance", target == null ? string.Empty
                : $"{player.Position.Distance2D(target.Position):F3}   (offset {Format(target.Position - player.Position)})"),
            ("In interaction range", target == null ? string.Empty
                : InteractionRange.IsInReach(target) ? "Yes" : "No"),
            ("Movement", GetMovementState(player.Position)),
            ("Last move ended", _engine.LastOutcome));

        if (ImUi.IconButton(FontAwesomeIcon.Copy, "##CopyMovementPosition", "Copy my position"))
            ImGui.SetClipboardText(ToCommandArguments(player.Position));
        ImGui.SameLine();
        using (ImRaii.Disabled(target == null)) {
            if (ImUi.IconButton(FontAwesomeIcon.Crosshairs, "##CopyMovementTarget", "Copy the target's position"))
                ImGui.SetClipboardText(ToCommandArguments(target!.Position));
        }
    }

    private void DrawDestinationCard(IPlayerCharacter player) {
        using var card = ImUi.CollapsibleCard("Destination##MovementDestination", FontAwesomeIcon.FlagCheckered);
        if (!card.Open) return;

        ImGui.SetNextItemWidth(220 * ImGuiHelpers.GlobalScale);
        if (ImUi.EnumCombo("Kind##MovementKind", ref _kind, labelsOverride: DestinationLabels))
            _input = _kind == DestinationKind.Absolute ? player.Position : Vector3.Zero;

        ImGui.SetNextItemWidth(320 * ImGuiHelpers.GlobalScale);
        ImGui.InputFloat3("X Y Z##MovementInput", ref _input, format: "%.3f");
        ImUi.HelpMarker(_kind == DestinationKind.OffsetFromFacing
            ? "X: + left / - right\nZ: + forward / - back\nY is not used to move."
            : "X: + east / - west\nZ: + south / - north\nY is not used to move.");

        DrawNudgeButtons();

        if (ImGui.Button("My position##MovementUseMine"))
            SetAbsolute(player.Position);
        ImGui.SameLine();
        using (ImRaii.Disabled(player.TargetObject == null)) {
            if (ImGui.Button("Target##MovementUseTarget"))
                SetAbsolute(player.TargetObject!.Position);
        }
        ImGui.SameLine();
        if (ImGui.Button("Click in the world##MovementPick")) {
            _picking = true;
            _pickToPath = false;
        }
        ImGui.SameLine();
        ImUi.Toggle("Move on click##MovementMoveOnPick", ref _moveOnPick,
            tooltip: "Each click moves there right away, until you cancel with the right button or Esc.");

        ImUi.Toggle("Face on arrival##MovementUseFacing", ref _useFacing);
        using (ImRaii.Disabled(!_useFacing)) {
            ImUi.StepSlider("##MovementFacing", ref _facingDegrees, -180f, 180f, 1f, 0f, "%.0f°", 260 * ImGuiHelpers.GlobalScale,
                "Game rotation, as in /mopmove: 0 = south, 90 = east, 180 = north, -90 = west.");
            ImGui.SameLine();
            ImGui.TextUnformatted(GetCompassName(_facingDegrees.Degrees()));
            ImGui.SameLine();
            if (ImGui.Button("Use mine##MovementFacingMine"))
                _facingDegrees = MathF.Round(player.Rotation.Radians().Normalized().Deg);
        }

        var destination = Resolve(player);
        ImUi.TextMuted($"Goes to {Format(destination)}, {player.Position.Distance2D(destination):F3}y away");
        ImUi.Toggle("Show in the world##MovementShowInWorld", ref _showInWorld);
    }

    private void DrawNudgeButtons() {
        var relative = _kind == DestinationKind.OffsetFromFacing;
        ReadOnlySpan<(string Label, Vector3 Direction)> directions = relative
            ? [("Forward", Vector3.UnitZ), ("Back", -Vector3.UnitZ), ("Left", Vector3.UnitX), ("Right", -Vector3.UnitX)]
            : [("North", -Vector3.UnitZ), ("South", Vector3.UnitZ), ("West", -Vector3.UnitX), ("East", Vector3.UnitX)];
        foreach (var (label, direction) in directions) {
            if (ImGui.Button($"{label}##MovementNudge"))
                _input += direction * _nudge;
            ImGui.SameLine();
        }
        ImGui.SetNextItemWidth(80 * ImGuiHelpers.GlobalScale);
        ImGui.DragFloat("Step##MovementNudgeStep", ref _nudge, 0.05f, 0.01f, 20f, "%.2f");
    }

    private void DrawMoveCard(IPlayerCharacter player) {
        using var card = ImUi.CollapsibleCard("Move##MovementMove", FontAwesomeIcon.Running);
        if (!card.Open) return;

        var useEngine = _config.UseMovementEngine;
        if (ImUi.Toggle("New movement engine##MovementUseEngine", ref useEngine,
                tooltip: "Off: the two previous systems (path following for /mop move, simulated keys for formations).\nSaved and sent to the other clients, so formations can be compared too.")) {
            StopAll();
            _config.UseMovementEngine = useEngine;
            _configSync.Save();
        }

        ImGui.SetNextItemWidth(220 * ImGuiHelpers.GlobalScale);
        ImUi.EnumCombo("Method##MovementMethod", ref _method, labelsOverride: MethodLabels);

        using (ImRaii.Disabled(_method == MoveMethod.MopMove))
            ImUi.StepSlider("##MovementPrecision", ref _precision, 0.01f, 1f, 0.01f, _config.FormationMovePrecision, "Precision %.2f",
                260 * ImGuiHelpers.GlobalScale, "Formation moves only. The new engine always aims for 0.01 and accepts this when it cannot get closer.");

        if (ImUi.IconButton(FontAwesomeIcon.Play, "##MovementStart", "Move to the destination"))
            Move(player, Resolve(player));
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Stop, "##MovementStop", "Stop every movement on this client"))
            StopAll();
        ImGui.SameLine();
        using (ImRaii.Disabled(_returnTo == null)) {
            if (ImUi.IconButton(FontAwesomeIcon.Undo, "##MovementReturn", "Go back to where the last move started, to repeat it"))
                Move(player, _returnTo!.Value);
        }
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Compass, "##MovementFace", "Only turn, to the angle above"))
            _movementManager.FaceDirection(_facingDegrees.Degrees());
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Walking, "##MovementWalk", "Toggle walk / run"))
            MovementManager.ToggleWalking();

        using (ImRaii.Disabled(player.TargetObject == null)) {
            if (ImGui.Button("Move to target##MovementToTarget")) {
                BeginProbe(player, player.TargetObject!.Position, null, _stopInRange ? "To target, in range" : "To target");
                _movementManager.MoveToTarget(_stopInRange);
            }
        }
        ImGui.SameLine();
        ImUi.Toggle("Stop in range##MovementStopInRange", ref _stopInRange,
            tooltip: "Same as /mop movetotarget range. The measured error is then the distance from the target's center.\nAn aetheryte or shard is always approached only into range.");

        ImGui.SetNextItemWidth(220 * ImGuiHelpers.GlobalScale);
        ImGui.InputTextWithHint("##MovementCharacter", "Character name", ref _characterName, 255, ImGuiInputTextFlags.AutoSelectAll);
        ImGui.SameLine();
        if (ImGui.Button("Use target##MovementCharacterTarget"))
            _characterName = GameTargetManager.GetTargetName();
        ImGui.SameLine();
        using (ImRaii.Disabled(string.IsNullOrWhiteSpace(_characterName))) {
            if (ImGui.Button("Move to character##MovementToCharacter")
                && MovementManager.GetObjectPosition(_characterName) is { } position) {
                BeginProbe(player, position, null, "To character");
                _movementManager.MoveTo(_characterName);
            }
        }
    }

    private void DrawResultsCard() {
        using var card = ImUi.CollapsibleCard("Measured moves##MovementResults", FontAwesomeIcon.Ruler,
            trailing: _probe.IsRunning ? "measuring..." : null);
        if (!card.Open) return;

        if (_results.Count == 0) {
            ImUi.TextMuted("Each move made here is measured once the character stands still.");
            return;
        }

        if (ImUi.IconButton(FontAwesomeIcon.Copy, "##MovementCopyResults", "Copy as text"))
            ImGui.SetClipboardText(ResultsToText());
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Trash, "##MovementClearResults", "Clear"))
            _results.Clear();

        using var table = ImRaii.Table("##MovementResultsTable", 6, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit);
        if (!table) return;
        foreach (var header in (ReadOnlySpan<string>)["Move", "Distance", "Error", "Facing error", "Time", "FPS"])
            ImGui.TableSetupColumn(header);
        ImGui.TableHeadersRow();
        foreach (var result in _results) {
            Cell(result.Label);
            Cell($"{result.Distance:F2}y");
            Cell($"{result.Error:F4}y");
            Cell(result.FacingErrorDegrees is { } facing ? $"{facing:F1}°" : "-");
            Cell($"{result.Seconds:F2}s");
            Cell($"{result.AverageFps:F0}");
        }

        static void Cell(string text) {
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(text);
        }
    }

    private void DrawPathCard(IPlayerCharacter player) {
        using var card = ImUi.CollapsibleCard("Path##MovementPath", FontAwesomeIcon.Route, badge: _path.Count.ToString(), defaultOpen: false);
        if (!card.Open) return;

        if (ImGui.Button("Add my position##MovementPathMine"))
            _path.Add(player.Position);
        ImGui.SameLine();
        if (ImGui.Button("Add destination##MovementPathDestination"))
            _path.Add(Resolve(player));
        ImGui.SameLine();
        if (ImGui.Button("Click points in the world##MovementPathPick")) {
            _picking = true;
            _pickToPath = true;
        }

        for (var i = 0; i < _path.Count; i++) {
            if (ImGui.Selectable($"[{i + 1:00}] {Format(_path[i])}##MovementPath{i}") && ImGui.GetIO().KeyCtrl) {
                _path.RemoveAt(i);
                break;
            }
            ImUi.ToolTip(Language.CtrlGuardProceedInstructionTooltip);
        }

        using (ImRaii.Disabled(_path.Count == 0)) {
            if (ImGui.Button("Walk the path##MovementPathMove")) {
                BeginProbe(player, _path[^1], null, $"Path of {_path.Count}");
                List<Vector3> path = [.. _path];
                _ = DalamudApi.Framework.RunOnFrameworkThread(() => _movementManager.MoveToPath(path));
            }
            ImGui.SameLine();
            if (ImGui.Button("Clear##MovementPathClear"))
                _path.Clear();
        }
    }

    private void DrawPick(IPlayerCharacter player) {
        var keepsPicking = _pickToPath || _moveOnPick;
        var hint = _pickToPath ? "Click the ground to add a point  (right click / Esc: stop)"
            : _moveOnPick ? "Click the ground to move there  (right click / Esc: stop)"
            : "Click the ground to set the destination  (right click / Esc: cancel)";
        var result = WorldClickPicker.Draw(PickWindowId, hint, out _hover);
        if (result == WorldClickResult.None)
            return;

        if (result == WorldClickResult.Picked && _hover is { } position) {
            if (_pickToPath) {
                _path.Add(position);
            } else {
                SetAbsolute(position);
                if (_moveOnPick)
                    Move(player, position);
            }
        }
        if (result == WorldClickResult.Cancelled || !keepsPicking) {
            _picking = false;
            _hover = null;
        }
    }

    private void DrawInWorld(IPlayerCharacter player) {
        var draw = WorldOverlayDraw.Begin();
        if (!draw.IsValid)
            return;

        var destination = _hover ?? (_simpleInput.IsMoving || _probe.IsRunning ? _lastDestination : null) ?? Resolve(player);
        draw.Circle(destination, MathF.Max(_precision, 0.05f), ColorDestination);
        draw.Circle(destination, 0.5f, ColorDestination, 1f);
        draw.DashedLine(player.Position, destination, ColorWay);
        if (_useFacing)
            draw.Arrow(destination, _facingDegrees * Angle.DegToRad, 0.8f, ColorDestination);
        draw.Text(destination, $"{player.Position.Distance2D(destination):F2}y", 0xFFFFFFFF, new Vector2(0, -ImGui.GetTextLineHeight()));

        for (var i = 0; i < _path.Count; i++) {
            draw.Circle(_path[i], 0.2f, ColorPath);
            draw.Text(_path[i], $"{i + 1}", ColorPath, new Vector2(0, -ImGui.GetTextLineHeight()));
            if (i > 0)
                draw.Line(_path[i - 1], _path[i], ColorPath, 1.5f);
        }
    }

    private void Move(IPlayerCharacter player, Vector3 destination) {
        Angle? facing = _useFacing ? _facingDegrees.Degrees() : null;
        BeginProbe(player, destination, facing, MethodLabels[(int)_method]);

        if (_method == MoveMethod.MopMove) {
            _movementManager.MoveTo(destination, facing);
            return;
        }

        var mode = _method switch {
            MoveMethod.Continuous => SimpleMovementMode.Continuous,
            MoveMethod.Forward => SimpleMovementMode.Forward,
            MoveMethod.Natural => SimpleMovementMode.Natural,
            _ => SimpleMovementMode.Precise,
        };
        _simpleInput.MoveTo(destination, _precision, facing?.Rad, mode,
            _config.StopOnStuck, _config.StuckTolerance, _config.StuckTimeoutMs);
    }

    private void BeginProbe(IPlayerCharacter player, Vector3 destination, Angle? facing, string label) {
        _returnTo = player.Position;
        _lastDestination = destination;
        _probe.Begin($"{(_config.UseMovementEngine ? "New" : "Old")}: {label}",
            player.Position, player.Rotation, destination, facing, Environment.TickCount64);
    }

    private void StopAll() {
        _probe.Cancel();
        _control.StopAllLocal();
    }

    private void SetAbsolute(Vector3 position) {
        _kind = DestinationKind.Absolute;
        _input = position;
    }

    private Vector3 Resolve(IPlayerCharacter player) => _kind switch {
        DestinationKind.Offset => player.Position + _input,
        DestinationKind.OffsetFromFacing => player.Position
            + player.Rotation.Radians().ToDirectionXZ() * _input.Z
            + (player.Rotation.Radians() + 90.Degrees()).ToDirectionXZ() * _input.X
            + Vector3.UnitY * _input.Y,
        _ => _input,
    };

    private void UpdateSpeed(Vector3 position) {
        var now = Environment.TickCount64;
        var elapsed = now - _speedMs;
        if (elapsed < 200)
            return;
        // a first sample, or one after the tab was hidden, has nothing to compare with
        _speed = elapsed < 1000 ? position.Distance2D(_speedPosition) * 1000f / elapsed : 0f;
        _speedPosition = position;
        _speedMs = now;
    }

    private string GetMovementState(Vector3 position) {
        if (_engine.IsMoving) {
            var waypoints = _engine.RemainingWaypoints > 1 ? $", {_engine.RemainingWaypoints} points left" : string.Empty;
            return $"{_engine.Request!.Mode}{(_engine.IsApproaching ? ", arriving" : string.Empty)}{waypoints}: "
                + $"{position.Distance2D(_engine.Destination!.Value):F3}y left, input {_engine.InputScale:P0}";
        }
        if (_engine.IsTurning)
            return "Turning";
        return _simpleInput.IsMoving ? "Moving (previous system)" : "Idle";
    }

    private static string GetControlMode() =>
        DalamudApi.GameConfig.UiControl.TryGetUInt("MoveMode", out var mode) ? mode == 1 ? "Legacy" : "Standard" : string.Empty;

    private string ResultsToText() {
        var lines = new List<string> { "Move\tDistance\tError\tFacing error\tTime\tFPS" };
        foreach (var result in _results)
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"{result.Label}\t{result.Distance:F2}\t{result.Error:F4}\t{result.FacingErrorDegrees:F1}\t{result.Seconds:F2}\t{result.AverageFps:F0}"));
        return string.Join('\n', lines);
    }

    private static string Format(Vector3 position) =>
        string.Create(CultureInfo.InvariantCulture, $"{position.X:F3}, {position.Y:F3}, {position.Z:F3}");

    private static string ToCommandArguments(Vector3 position) =>
        string.Create(CultureInfo.InvariantCulture, $"{position.X:F4} {position.Y:F4} {position.Z:F4}");

    private static string FormatFacing(Angle rotation) {
        var normalized = rotation.Normalized();
        var compass = (180f - normalized.Deg + 360f) % 360f;
        return $"{normalized.Deg:F1}°  ({normalized.Rad:F3} rad)  {GetCompassName(rotation)}   compass {compass:F0}°";
    }

    /// <summary>The nearest of the eight compass points of a game rotation (0 = south, 90 = east).</summary>
    private static string GetCompassName(Angle rotation) {
        var degrees = (rotation.Normalized().Deg + 360f) % 360f;
        return CompassNames[(int)MathF.Round(degrees / 45f) % CompassNames.Length];
    }
}
