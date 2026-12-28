using System;
using System.Numerics;

using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin.Services;

using MasterOfPuppets.Extensions;

namespace MasterOfPuppets.Movement;

/// <summary>
/// The one place that moves the character: a single move at a time, and a new one replaces the current.
/// Steers by writing an analog direction where the game reads the movement input, so it works in both the Standard
/// and Legacy control modes, and slows down as the character arrives. <see cref="MovementPlanner"/> decides, this applies.
/// Call it from the framework thread.
/// </summary>
internal sealed class MovementEngine : IDisposable, IFrameworkTickable {
    private const float FacingTolerance = 0.0175f;
    private const int MaxFacingFrames = 15;
    private const long PathOriginLossTimeoutMs = 1500;

    // Standard control mode only: the character does not turn by itself towards where it moves
    private const float TurnThreshold = 0.17f;
    private const float MinTurnDistance = 0.3f;

    // a character that follows a slot is always close to it, and would go backwards with the distance above
    private const float MinLiveTurnDistance = 0.05f;

    private readonly NativeStop _nativeStop = new();
    private readonly OverrideMovement _input = new() { IgnoreHeight = true, Precision = MovementPlanner.GoalTolerance / 2 };
    private readonly OverrideCamera _camera = new();
    private readonly SimpleMovementProgressTracker _stuckTracker = new();

    private MovementRequest? _request;
    private MovementPlanner? _planner;
    private PathFollower? _pathFollower;
    private long _pathOriginSeenMs;
    private Angle? _liveFacing;
    private bool _liveRelative;
    private int _stuckCount;

    private Angle? _pendingFacing;
    private int _facingFrames;
    private bool _wasFacing;

    // what to put back when the move ends
    private MovementControlState? _controlBaseline;

    public bool IsMoving => _request != null;
    public bool IsTurning => _pendingFacing != null;
    public MovementRequest? Request => _request;
    public Vector3? Destination => _planner?.Destination;
    public int RemainingWaypoints => _planner?.RemainingWaypoints ?? 0;
    public bool IsApproaching => _planner?.IsApproaching ?? false;

    /// <summary>Strength of the movement input, 0 to 1.</summary>
    public float InputScale => IsMoving && _input.Enabled ? _input.LastInputScale : 0f;

    /// <summary>How the last move ended, for the debug window.</summary>
    public string LastOutcome { get; private set; } = string.Empty;

    public void Dispose() {
        Release();
        _input.Dispose();
        _camera.Dispose();
    }

    /// <summary>Starts a move in place of the current one. False when the character cannot move now.</summary>
    public bool Start(MovementRequest request) {
        if (request.Waypoints.Count == 0 || !CanMove())
            return false;

        if (_request == null) {
            // ends auto-run and the game's own follow, which would pull the character away
            _nativeStop.Stop();
            GameFunctions.StopFollow();
        }

        _pendingFacing = null;
        _request = request;
        _planner = new MovementPlanner(request.Waypoints, request.Mode, request.Precision, request.IsInReach);
        _pathFollower = request.Path is { } path ? new PathFollower(path) : null;
        _pathOriginSeenMs = Environment.TickCount64;
        _liveFacing = request.Facing;
        _liveRelative = request.RelativeToFacing;
        _stuckCount = 0;
        _stuckTracker.Reset();
        _input.IgnoreUserInput = request.IgnoreUserInput;

        if (request.Mode == SimpleMovementMode.Natural || request.Path is { KeepFacing: true }) {
            // walking or running stays up to the user, and strafing needs the Standard control mode
            RestoreWalk();
            UseStandardControls();
        } else {
            RestoreControls();
        }
        return true;
    }

    public bool IsLiveMove(string trackingKey) =>
        _request is { Mode: SimpleMovementMode.Natural } request
        && string.Equals(request.TrackingKey, trackingKey, StringComparison.Ordinal);

    /// <summary>Moves the destination of the running live move.</summary>
    public void UpdateLiveMove(Vector3 destination, Angle? facing, bool relativeToFacing) {
        _planner?.UpdateDestination(destination);
        _liveFacing = facing;
        _liveRelative = relativeToFacing;
    }

    /// <summary>Turns the character without moving it. Ends the current move.</summary>
    public void Face(Angle facing) {
        if (_request != null)
            Stop();
        _pendingFacing = facing.Normalized();
        _facingFrames = 0;
        _wasFacing = false;
    }

    public void Stop() {
        if (_request != null)
            LastOutcome = "Stopped";
        Release();
        if (DalamudApi.ClientState.IsLoggedIn && DalamudApi.ObjectTable.LocalPlayer != null)
            _nativeStop.Stop();
    }

    public void Tick(IFramework framework) {
        if (_request == null && _pendingFacing == null)
            return;

        try {
            var player = DalamudApi.ObjectTable.LocalPlayer;
            if (player == null || !CanMove()) {
                LastOutcome = "Interrupted";
                Release();
            } else if (_request != null) {
                UpdateMove(_request, _planner!, player, (float)framework.UpdateDelta.TotalSeconds);
            } else {
                UpdateFacing(player);
            }
        } catch (Exception ex) {
            // never leave the input held
            DalamudApi.PluginLog.Error(ex, "[MovementEngine] Move ended by an error");
            LastOutcome = "Error";
            Release();
        }
    }

    private static bool CanMove() =>
        DalamudApi.ClientState.IsLoggedIn
        && !DalamudApi.Condition[ConditionFlag.Performing]
        && !DalamudApi.Condition[ConditionFlag.BetweenAreas];

    private void UpdateMove(MovementRequest request, MovementPlanner planner, IPlayerCharacter player, float frameSeconds) {
        if (request.CancelOnUserInput && _input.UserInput) {
            LastOutcome = "Cancelled by the movement keys";
            Release();
            return;
        }

        var now = Environment.TickCount64;
        if (_pathFollower != null && FollowPath(request, planner, _pathFollower, player, now, frameSeconds))
            return;

        var plan = planner.Plan(player.Position, now, frameSeconds, SimpleMovementWalkState.Override.UserWalking);
        if (plan.Status is MovementStatus.Arrived or MovementStatus.GaveUp) {
            Finish(request, plan.Status, player.Position.Distance2D(planner.Destination));
            return;
        }
        if (IsStuck(request, planner, player.Position, now))
            return;

        ApplyWalk(request, plan.Walk);

        Turn(plan, player);

        _input.DesiredPosition = plan.Target;
        _input.ApproachStep = plan.ApproachStep;
        _input.MaxInputScale = 1f;
        _input.Enabled = plan.Status == MovementStatus.Moving;

        AlignCamera(request, plan.Target, player.Position);
    }

    /// <summary>One frame along the path. False when it has ended, and only the destination is left.</summary>
    private bool FollowPath(
        MovementRequest request, MovementPlanner planner, PathFollower follower, IPlayerCharacter player, long now, float frameSeconds) {
        if (request.PathOrigin?.Invoke() is not { } origin) {
            _input.Enabled = false;
            if (now - _pathOriginSeenMs >= PathOriginLossTimeoutMs) {
                Stop();
                LastOutcome = "Lost the origin of the path";
            }
            return true;
        }

        _pathOriginSeenMs = now;
        var step = follower.Step(player.Position, origin, now, frameSeconds, SimpleMovementWalkState.Override.UserWalking);
        planner.UpdateDestination(step.Position);
        var facing = step.FacingDegrees?.Degrees();
        if (step.Finished) {
            _pathFollower = null;
            _liveFacing = facing;
            return false;
        }

        var moving = step.Velocity != Vector2.Zero;
        var direction = moving ? Vector2.Normalize(step.Velocity) : Vector2.Zero;
        var target = player.Position + new Vector3(direction.X, 0f, direction.Y);

        ApplyWalk(request, step.Walk);
        if (follower.Path.KeepFacing) {
            if (facing is { } angle && !IsFacing(player, angle, FacingTolerance))
                GameFunctions.FaceDirection(angle);
        } else if (moving && !_input.IsLegacyMode) {
            var angle = Angle.FromDirectionXZ(target - player.Position);
            if (!IsFacing(player, angle, FacingTolerance))
                GameFunctions.FaceDirection(angle);
        }

        _input.DesiredPosition = target;
        _input.ApproachStep = 0f;
        _input.MaxInputScale = step.InputScale;
        _input.Enabled = moving;

        if (moving)
            AlignCamera(request, target, player.Position);
        return true;
    }

    private void Finish(MovementRequest request, MovementStatus status, float distance) {
        LastOutcome = status == MovementStatus.Arrived ? "Arrived" : "Could not get closer";
        DalamudApi.PluginLog.Debug($"[MovementEngine] {LastOutcome}: {distance:F4}y from the destination; mode={request.Mode}");

        var facing = _liveFacing;
        Release();
        // the next point of a continuous path follows right away
#pragma warning disable CS0618 // old macros still use it
        if (request.Mode != SimpleMovementMode.Continuous)
#pragma warning restore CS0618
            _nativeStop.Stop();
        if (facing is { } angle)
            Face(angle);
    }

    private bool IsStuck(MovementRequest request, MovementPlanner planner, Vector3 position, long now) {
        // a formation slot may stand still, and the final approach has its own limit
        if (!request.StopOnStuck || request.Mode == SimpleMovementMode.Natural || planner.IsApproaching)
            return false;
        if (!_stuckTracker.Update(position, now, request.StuckTolerance, request.StuckTimeoutMs))
            return false;

        if (_stuckCount++ < request.StuckRetries) {
            _stuckTracker.Reset();
            return false;
        }

        DalamudApi.PluginLog.Warning($"[MovementEngine] Stuck near {position}; destination={planner.Destination}; mode={request.Mode}; stopping.");
        Stop();
        LastOutcome = "Stuck";
        return true;
    }

    private void Turn(MovementPlan plan, IPlayerCharacter player) {
        var keepFacing = plan.Status == MovementStatus.Holding || _liveRelative;
        if (keepFacing) {
            if (_liveFacing is { } facing && !IsFacing(player, facing, FacingTolerance))
                GameFunctions.FaceDirection(facing);
            return;
        }

        // no turning around for the short correction at the end (Walk)
        var minDistance = _request is { Mode: SimpleMovementMode.Natural } && !plan.Walk ? MinLiveTurnDistance : MinTurnDistance;
        if (_input.IsLegacyMode || player.Position.Distance2D(plan.Target) < minDistance)
            return;
        var direction = Angle.FromDirectionXZ(plan.Target - player.Position);
        if (!IsFacing(player, direction, TurnThreshold))
            GameFunctions.FaceDirection(direction);
    }

    private void UpdateFacing(IPlayerCharacter player) {
        var facing = _pendingFacing!.Value;
        // the game may still undo a turn on the next frame, so it has to hold for two
        var isFacing = IsFacing(player, facing, FacingTolerance);
        if (isFacing && _wasFacing || _facingFrames++ >= MaxFacingFrames) {
            _pendingFacing = null;
            return;
        }

        _wasFacing = isFacing;
        if (!isFacing)
            GameFunctions.FaceDirection(facing);
    }

    private static bool IsFacing(IPlayerCharacter player, Angle angle, float tolerance) =>
        player.Rotation.Radians().AlmostEqual(angle, tolerance);

    private void AlignCamera(MovementRequest request, Vector3 target, Vector3 position) {
        _camera.Enabled = request.AlignCamera && position.Distance2D(target) >= MinTurnDistance;
        if (!_camera.Enabled)
            return;
        _camera.DesiredAzimuth = Angle.FromDirectionXZ(target - position) + 180.Degrees();
        _camera.DesiredAltitude = request.CameraHeight.Degrees();
    }

    private void ApplyWalk(MovementRequest request, bool walk) {
        // a path goes at walking pace when the user walks, its last stretch included
        walk |= request.Path != null && SimpleMovementWalkState.Override.UserWalking;
        if (walk || request.ForceRun)
            SimpleMovementWalkState.Override.Apply(walk);
        else
            RestoreWalk();
    }

    private void UseStandardControls() {
        _controlBaseline ??= new MovementControlState(
            DalamudApi.GameConfig.UiControl.GetUInt("MoveMode"),
            DalamudApi.GameConfig.UiConfig.GetUInt("PadMode"));
        DalamudApi.GameConfig.UiControl.Set("MoveMode", 0u);
        DalamudApi.GameConfig.UiConfig.Set("PadMode", 0u);
    }

    /// <summary>Lets go of the input and puts back everything the move changed.</summary>
    private void Release() {
        _request = null;
        _planner = null;
        _pathFollower = null;
        _pendingFacing = null;
        _input.Enabled = false;
        _camera.Enabled = false;
        RestoreWalk();
        RestoreControls();
    }

    private static void RestoreWalk() => SimpleMovementWalkState.Override.Release();

    private void RestoreControls() {
        if (_controlBaseline is not { } controls)
            return;
        _controlBaseline = null;
        DalamudApi.GameConfig.UiControl.Set("MoveMode", controls.MoveMode);
        DalamudApi.GameConfig.UiConfig.Set("PadMode", controls.PadMode);
    }
}
