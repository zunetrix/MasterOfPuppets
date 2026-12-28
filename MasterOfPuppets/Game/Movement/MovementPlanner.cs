using System;
using System.Collections.Generic;
using System.Numerics;

using MasterOfPuppets.Extensions;

namespace MasterOfPuppets.Movement;

internal enum MovementStatus {
    Moving,

    /// <summary>On the live formation slot: no input until the slot moves away.</summary>
    Holding,
    Arrived,

    /// <summary>Close to the destination but unable to reach it (blocked, or the frame rate is too low for it).</summary>
    GaveUp,
}

/// <param name="Target">Where to walk this frame.</param>
/// <param name="ApproachStep">See <see cref="OverrideMovement.ApproachStep"/>.</param>
/// <param name="Walk">Walk instead of run.</param>
internal readonly record struct MovementPlan(MovementStatus Status, Vector3 Target, float ApproachStep = 0f, bool Walk = false);

/// <summary>
/// Decides, frame by frame, where to steer and how gently, for one move. Knows nothing about the game: the
/// <see cref="MovementEngine"/> feeds it the character's position and applies the plan.
/// Distances are horizontal (XZ).
/// </summary>
internal sealed class MovementPlanner {
    /// <summary>What the precise modes aim for; the requested precision is only what they accept if they cannot get closer.</summary>
    public const float GoalTolerance = 0.01f;
    public const float WaypointTolerance = 0.3f;
    public const float WalkSpeed = 2.4f;
    public const float RunSpeed = 6f;
    public const float MinWalkZone = 0.6f;
    public const float MaxWalkZone = 1.25f;
    public const float WalkZoneHysteresis = 0.25f;

    /// <summary>How much farther than the precision a held slot may move before the character follows it again.</summary>
    public const float HoldResumeBuffer = 0.08f;

    public const int NoProgressMs = 250;
    public const int ApproachTimeoutMs = 3000;

    /// <summary>A live slot that moved less than this is standing still.</summary>
    private const float SlotStillTolerance = 0.02f;

    /// <summary>A live slot is moving until it has stood still for this long.</summary>
    public const int SlotMotionHoldMs = 250;

    private const float ProgressEpsilon = 0.002f;
    private const float MinFrameSeconds = 1f / 60f;
    private const float MaxFrameSeconds = 0.1f;

    private readonly List<Vector3> _waypoints;
    private readonly SimpleMovementMode _mode;
    private readonly float _precision;
    private readonly Func<bool>? _isInReach;

    private int _index;
    private Vector3? _legStart;
    private float? _previousDistance;
    private bool _hasApproached;
    private bool _holding;

    // Natural
    private Vector3 _stillSlot;
    private bool _slotMoved;
    private long? _slotMovedMs;
    private bool _settling;
    private float _holdDistance;

    // final approach
    private bool _approaching;
    private long _approachStartMs;
    private float _bestDistance;
    private long _bestDistanceMs;

    /// <param name="isInReach">See <see cref="MovementRequest.IsInReach"/>.</param>
    public MovementPlanner(IEnumerable<Vector3> waypoints, SimpleMovementMode mode, float precision, Func<bool>? isInReach = null) {
        _waypoints = [.. waypoints];
        if (_waypoints.Count == 0)
            throw new ArgumentException("A move needs at least one waypoint", nameof(waypoints));
        _mode = mode;
        _precision = MathF.Max(precision, GoalTolerance);
        _isInReach = isInReach;
        ResetSlot();
    }

    public Vector3 Destination => _waypoints[^1];

    /// <summary>Waypoints not reached yet, the destination included.</summary>
    public int RemainingWaypoints => _waypoints.Count - _index;

    /// <summary>In the last stretch, where the character walks.</summary>
    public bool IsApproaching => _approaching;

    /// <summary>Moves the destination, for a formation slot that follows its anchor.</summary>
    public void UpdateDestination(Vector3 destination) {
        _waypoints[^1] = destination;
        if (_mode == SimpleMovementMode.Natural && destination.Distance2D(_stillSlot) > SlotStillTolerance) {
            _slotMoved = true;
            ResetSlot();
        }
    }

    /// <param name="walking">Whether the character is set to walk now.</param>
    public MovementPlan Plan(Vector3 position, long nowMs, float frameSeconds, bool walking) {
        // slower frames cover more ground each; above 60 FPS the step is not reduced, so the approach stays gentle
        frameSeconds = Math.Clamp(frameSeconds, MinFrameSeconds, MaxFrameSeconds);
        AdvanceWaypoints(position);

        if (RemainingWaypoints > 1)
            return new MovementPlan(MovementStatus.Moving, _waypoints[_index]);

        if (_isInReach?.Invoke() == true)
            return new MovementPlan(MovementStatus.Arrived, Destination);

        var distance = position.Distance2D(Destination);
        return _mode switch {
            SimpleMovementMode.Natural => PlanNatural(distance, nowMs, frameSeconds, walking),
#pragma warning disable CS0618 // old macros still use it
            SimpleMovementMode.Continuous => PlanContinuous(distance),
#pragma warning restore CS0618
            _ => PlanPrecise(distance, nowMs, frameSeconds),
        };
    }

    /// <summary>
    /// Distance from the destination where walking starts: far enough that a run does not overshoot, with the
    /// frame or two the game takes to react, and no farther, because walking is slow.
    /// </summary>
    public static float GetWalkZone(float frameSeconds) =>
        Math.Clamp(0.4f + RunSpeed * frameSeconds * 2f, MinWalkZone, MaxWalkZone);

    private MovementPlan PlanPrecise(float distance, long nowMs, float frameSeconds) {
#pragma warning disable CS0618 // old macros still use it
        if (distance <= GoalTolerance || _mode == SimpleMovementMode.Forward && distance <= _precision)
#pragma warning restore CS0618
            return new MovementPlan(MovementStatus.Arrived, Destination);

        var walkZone = GetWalkZone(frameSeconds);
        if (distance > walkZone + (_approaching ? WalkZoneHysteresis : 0f)) {
            _approaching = false;
            return new MovementPlan(MovementStatus.Moving, Destination);
        }

        if (!_approaching) {
            _approaching = true;
            _approachStartMs = nowMs;
            _bestDistance = distance;
            _bestDistanceMs = nowMs;
        } else if (distance < _bestDistance - ProgressEpsilon) {
            _bestDistance = distance;
            _bestDistanceMs = nowMs;
        }

        var stalled = nowMs - _bestDistanceMs >= NoProgressMs;
        if (stalled && distance <= _precision)
            return new MovementPlan(MovementStatus.Arrived, Destination);
        if (nowMs - _approachStartMs >= ApproachTimeoutMs)
            return new MovementPlan(MovementStatus.GaveUp, Destination);

        // stalled outside the precision: the gentle input may be too small to move, so push fully
        return new MovementPlan(MovementStatus.Moving, Destination, stalled ? 0f : WalkSpeed * frameSeconds, Walk: true);
    }

    private MovementPlan PlanContinuous(float distance) {
        var progress = SimpleInputMovement.UpdateContinuousProgress(distance, _precision, _previousDistance, _hasApproached);
        _previousDistance = distance;
        _hasApproached = progress.HasApproached;
        return new MovementPlan(progress.Complete ? MovementStatus.Arrived : MovementStatus.Moving, Destination);
    }

    /// <summary>
    /// The game ignores a weak input, so at a low frame rate a run stops short of the slot, or swings around it. When that
    /// happens on a slot that stands still, walk the rest of the way, and settle for the place reached if even that fails.
    /// </summary>
    private MovementPlan PlanNatural(float distance, long nowMs, float frameSeconds, bool walking) {
        var step = (walking ? WalkSpeed : RunSpeed) * frameSeconds;
        if (_slotMoved) {
            _slotMoved = false;
            _slotMovedMs = nowMs;
        }
        // on a slot that moves, holding would stop and turn to the slot's facing every few steps
        if (nowMs - _slotMovedMs < SlotMotionHoldMs) {
            _holding = false;
            return new MovementPlan(MovementStatus.Moving, Destination, step);
        }

        _holding = ShouldHold(distance, _holdDistance, _holding);
        if (_holding) {
            _settling = false;
            _bestDistance = float.MaxValue;
            return new MovementPlan(MovementStatus.Holding, Destination);
        }

        if (distance < _bestDistance - ProgressEpsilon) {
            _bestDistance = distance;
            _bestDistanceMs = nowMs;
        }

        var stalled = nowMs - _bestDistanceMs >= NoProgressMs;
        if (!_settling && stalled && distance <= MaxWalkZone) {
            _settling = true;
            _approachStartMs = nowMs;
            _bestDistance = distance;
            _bestDistanceMs = nowMs;
            stalled = false;
        }

        if (!_settling)
            return new MovementPlan(MovementStatus.Moving, Destination, step);

        if (nowMs - _approachStartMs >= ApproachTimeoutMs) {
            _holdDistance = distance;
            _holding = true;
            return new MovementPlan(MovementStatus.Holding, Destination);
        }

        return new MovementPlan(MovementStatus.Moving, Destination, stalled ? 0f : WalkSpeed * frameSeconds, Walk: true);
    }

    private void ResetSlot() {
        _stillSlot = Destination;
        _settling = false;
        _holdDistance = _precision;
        _bestDistance = float.MaxValue;
    }

    public static bool ShouldHold(float distance, float precision, bool wasHolding) =>
        distance <= MathF.Max(0f, precision) + (wasHolding ? HoldResumeBuffer : 0f);

    /// <summary>Skips the intermediate waypoints that are close enough or were passed.</summary>
    private void AdvanceWaypoints(Vector3 position) {
        _legStart ??= position;
        while (RemainingWaypoints > 1) {
            var waypoint = _waypoints[_index];
            var leg = Flat(waypoint - _legStart.Value);
            var passed = leg != Vector2.Zero && Vector2.Dot(leg, Flat(position - waypoint)) >= 0f;
            if (!passed && position.Distance2D(waypoint) > WaypointTolerance)
                return;

            _legStart = waypoint;
            _index++;
        }
    }

    private static Vector2 Flat(Vector3 value) => new(value.X, value.Z);
}
