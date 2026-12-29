using System;
using System.Numerics;

namespace MasterOfPuppets.Movement;

/// <param name="Velocity">Where to go (X, Z) and how fast, in yalms per second. Zero = wait.</param>
/// <param name="Position">The point of the path the character should be at now.</param>
internal readonly record struct PathStep(bool Finished, Vector2 Velocity, bool Walk, Vector3 Position, float? FacingDegrees) {
    /// <summary>Strength of the movement input for <see cref="Velocity"/>, 0 to 1.</summary>
    public float InputScale =>
        Math.Clamp(Velocity.Length() / (Walk ? MovementPlanner.WalkSpeed : MovementPlanner.RunSpeed), 0f, 1f);
}

/// <summary>
/// Follows a <see cref="MovementPath"/> by the clock: the character goes with a point that runs along the path at a
/// constant speed (at walking pace while the user walks), so a slow frame or a late start is caught up, and characters that start together stay in step.
/// Knows nothing about the game, like <see cref="MovementPlanner"/>.
/// </summary>
internal sealed class PathFollower(MovementPath path) {
    /// <summary>Speed added per yalm of distance from the moving point.</summary>
    private const float CatchUpGain = 3f;

    /// <summary>Ahead of the point by less than this, wait for it instead of turning back.</summary>
    private const float MaxLead = 1.5f;

    // changing between walk and run at a single speed would flicker
    private const float WalkBelow = 2.1f;
    private const float RunAbove = MovementPlanner.WalkSpeed;

    /// <summary>Pace along the path when the user walks: just under the walking speed, to be able to catch up.</summary>
    private const float WalkingPace = 2.1f;

    private const float OriginSmoothingSeconds = 0.2f;
    private const float MaxOriginSpeed = 12f;

    private long? _lastMs;
    private double _pathSeconds;
    private Vector2? _previousOrigin;
    private Vector2 _originVelocity;
    private float? _turn;
    private float _turnSpeed;
    private bool _walking;

    public MovementPath Path => path;

    /// <param name="turn">How far the path is turned around its origin, in radians.</param>
    public PathStep Step(Vector3 position, Vector3 origin, long nowMs, float frameSeconds, bool userWalking = false, float turn = 0f) {
        // time along the path, which goes by slower while walking so the point does not run away
        var pace = userWalking ? MathF.Min(path.Speed, WalkingPace) : path.Speed;
        _pathSeconds += (nowMs - (_lastMs ?? nowMs)) / 1000d * (pace / path.Speed);
        _lastMs = nowMs;
        var seconds = _pathSeconds;
        UpdateOriginVelocity(new Vector2(origin.X, origin.Z), frameSeconds);
        UpdateTurn(turn, frameSeconds);

        var sample = path.SampleAt(seconds);
        var offset = Rotate(sample.Offset);
        var facing = sample.FacingDegrees + _turn * Angle.RadToDeg;
        var point = origin + new Vector3(offset.X, 0f, offset.Y);
        if (path.IsFinished(seconds))
            return new PathStep(true, Vector2.Zero, false, point, facing);

        // the last term is how fast this point goes around the origin while the path turns
        var pathVelocity = Rotate(sample.Direction) * pace + _originVelocity + new Vector2(offset.Y, -offset.X) * _turnSpeed;
        var error = new Vector2(point.X - position.X, point.Z - position.Z);
        var velocity = pathVelocity + error * CatchUpGain;
        if (error.Length() < MaxLead && Vector2.Dot(velocity, pathVelocity) <= 0f)
            velocity = Vector2.Zero;

        var speed = velocity.Length();
        _walking = userWalking || speed < (_walking ? RunAbove : WalkBelow);
        return new PathStep(false, velocity, _walking, point, facing);
    }

    /// <summary>The path turns with a leader that turns, a little later: a sudden turn does not send everyone across it.</summary>
    private void UpdateTurn(float turn, float frameSeconds) {
        if (_turn is not { } previous) {
            _turn = turn;
            return;
        }
        if (frameSeconds <= 0f)
            return;
        var change = MathF.IEEERemainder(turn - previous, MathF.Tau) * Math.Clamp(frameSeconds / OriginSmoothingSeconds, 0f, 1f);
        _turn = previous + change;
        _turnSpeed = change / frameSeconds;
    }

    private Vector2 Rotate(Vector2 offset) {
        var (sin, cos) = MathF.SinCos(_turn ?? 0f);
        return new Vector2(offset.X * cos + offset.Y * sin, offset.Y * cos - offset.X * sin);
    }

    /// <summary>The path goes along with a leader that moves.</summary>
    private void UpdateOriginVelocity(Vector2 origin, float frameSeconds) {
        if (_previousOrigin is { } previous && frameSeconds > 0f) {
            var velocity = (origin - previous) / frameSeconds;
            if (velocity.Length() > MaxOriginSpeed) // a teleport
                velocity = Vector2.Zero;
            _originVelocity = Vector2.Lerp(_originVelocity, velocity, Math.Clamp(frameSeconds / OriginSmoothingSeconds, 0f, 1f));
        }
        _previousOrigin = origin;
    }
}
