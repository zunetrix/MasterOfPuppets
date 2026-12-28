using System;
using System.Numerics;

using MasterOfPuppets.Extensions;

namespace MasterOfPuppets.Movement;

/// <param name="Error">Horizontal distance from the destination once the character stood still.</param>
/// <param name="FacingErrorDegrees">Null when the move had no facing.</param>
/// <param name="Seconds">Until the character last moved or turned.</param>
internal readonly record struct MovementMeasurement(
    string Label, float Distance, float Error, float? FacingErrorDegrees, float Seconds, float AverageFps);

/// <summary>
/// Measures a move from the outside, only from where the character is each frame, so different movement systems
/// can be compared.
/// </summary>
internal sealed class MovementProbe {
    public const int StillMs = 500;

    private const float MovedDistance = 0.001f;
    private const float TurnedRadians = 0.002f;

    private string _label = string.Empty;
    private Vector3 _start;
    private Vector3 _destination;
    private Angle? _facing;
    private Vector3 _lastPosition;
    private float _lastRotation;
    private long _startMs;
    private long _lastChangeMs;
    private int _frames;

    public bool IsRunning { get; private set; }

    public void Begin(string label, Vector3 start, float rotation, Vector3 destination, Angle? facing, long nowMs) {
        _label = label;
        _start = _lastPosition = start;
        _lastRotation = rotation;
        _destination = destination;
        _facing = facing;
        _startMs = _lastChangeMs = nowMs;
        _frames = 0;
        IsRunning = true;
    }

    public void Cancel() => IsRunning = false;

    /// <summary>The measurement, once the character has stood still for <see cref="StillMs"/>.</summary>
    /// <param name="busy">The movement system still has a move in progress.</param>
    public MovementMeasurement? Update(Vector3 position, float rotation, bool busy, long nowMs) {
        if (!IsRunning)
            return null;

        _frames++;
        var turned = !rotation.Radians().AlmostEqual(_lastRotation.Radians(), TurnedRadians);
        if (position.Distance2D(_lastPosition) > MovedDistance || turned) {
            _lastPosition = position;
            _lastRotation = rotation;
            _lastChangeMs = nowMs;
        }
        if (busy || nowMs - _lastChangeMs < StillMs)
            return null;

        IsRunning = false;
        return new MovementMeasurement(
            _label,
            _start.Distance2D(_destination),
            position.Distance2D(_destination),
            _facing is { } facing ? (rotation.Radians() - facing).Normalized().Abs().Deg : null,
            (_lastChangeMs - _startMs) / 1000f,
            _frames * 1000f / Math.Max(1, nowMs - _startMs));
    }
}
