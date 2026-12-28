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
/// constant speed, so a slow frame or a late start is caught up, and characters that start together stay in step.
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

    private const float OriginSmoothingSeconds = 0.2f;
    private const float MaxOriginSpeed = 12f;

    private long? _startMs;
    private Vector2? _previousOrigin;
    private Vector2 _originVelocity;
    private bool _walking;

    public MovementPath Path => path;

    public PathStep Step(Vector3 position, Vector3 origin, long nowMs, float frameSeconds) {
        _startMs ??= nowMs;
        var seconds = (nowMs - _startMs.Value) / 1000d;
        UpdateOriginVelocity(new Vector2(origin.X, origin.Z), frameSeconds);

        var sample = path.SampleAt(seconds);
        var point = origin + new Vector3(sample.Offset.X, 0f, sample.Offset.Y);
        if (path.IsFinished(seconds))
            return new PathStep(true, Vector2.Zero, false, point, sample.FacingDegrees);

        var pathVelocity = sample.Direction * path.Speed + _originVelocity;
        var error = new Vector2(point.X - position.X, point.Z - position.Z);
        var velocity = pathVelocity + error * CatchUpGain;
        if (error.Length() < MaxLead && Vector2.Dot(velocity, pathVelocity) <= 0f)
            velocity = Vector2.Zero;

        var speed = velocity.Length();
        _walking = speed < (_walking ? RunAbove : WalkBelow);
        return new PathStep(false, velocity, _walking, point, sample.FacingDegrees);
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
