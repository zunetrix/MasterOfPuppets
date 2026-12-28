using System;
using System.Collections.Concurrent;
using System.Numerics;

namespace MasterOfPuppets.Movement;

/// <summary>Moves for formations, through the <see cref="MovementEngine"/>.</summary>
[AutoConstruct]
internal sealed partial class SimpleInputMovement {
    public const float ContinuousPassEpsilon = 0.01f;

    // macros run outside the framework thread
    private static readonly ConcurrentDictionary<SimpleMovementMode, byte> WarnedModes = new();

    private readonly MovementEngine _engine;

    public bool IsMoving => _engine.IsMoving;

    public bool IsActiveLiveFormationMove(string trackingKey) => _engine.IsLiveMove(trackingKey);

    public void StopMove() {
        if (DalamudApi.Framework.IsInFrameworkUpdateThread)
            _engine.Stop();
        else
            _ = DalamudApi.Framework.RunOnFrameworkThread(_engine.Stop);
    }

    public void MoveTo(
        Vector3 destination,
        float precision = 0.3f,
        float? faceDirection = null,
        SimpleMovementMode movementMode = SimpleMovementMode.Precise,
        bool stopOnStuck = false,
        float stuckTolerance = 0.05f,
        int stuckTimeoutMs = 500,
        string? trackingKey = null,
        bool useFormationRelativeMovement = false) {
        if (!DalamudApi.Framework.IsInFrameworkUpdateThread) {
            _ = DalamudApi.Framework.RunOnFrameworkThread(() => MoveTo(
                destination,
                precision,
                faceDirection,
                movementMode,
                stopOnStuck,
                stuckTolerance,
                stuckTimeoutMs,
                trackingKey,
                useFormationRelativeMovement));
            return;
        }

        if (movementMode == SimpleMovementMode.Natural && trackingKey != null && _engine.IsLiveMove(trackingKey)) {
            _engine.UpdateLiveMove(destination, faceDirection?.Radians(), useFormationRelativeMovement);
            return;
        }

        _engine.Start(new MovementRequest {
            Waypoints = [destination],
            Mode = movementMode,
            Precision = precision,
            Facing = faceDirection?.Radians(),
            TrackingKey = trackingKey,
            RelativeToFacing = useFormationRelativeMovement,
#pragma warning disable CS0618 // old macros still use it
            ForceRun = movementMode is SimpleMovementMode.Precise or SimpleMovementMode.Forward,
#pragma warning restore CS0618
            IgnoreUserInput = true,
            StopOnStuck = stopOnStuck,
            StuckTolerance = stuckTolerance,
            StuckTimeoutMs = stuckTimeoutMs,
        });
    }

    public static ContinuousMovementProgress UpdateContinuousProgress(
        float distance,
        float precision,
        float? previousDistance,
        bool hasApproached) {
        if (distance <= precision)
            return new ContinuousMovementProgress(true, hasApproached);

        if (previousDistance is not { } previous)
            return new ContinuousMovementProgress(false, hasApproached);

        var approached = hasApproached || distance < previous - ContinuousPassEpsilon;
        var passedClosestApproach = approached && distance > previous + ContinuousPassEpsilon;
        return new ContinuousMovementProgress(passedClosestApproach, approached);
    }

    /// <summary>Modes that only old macros still use.</summary>
    public static bool IsObsolete(SimpleMovementMode mode) =>
        mode is not (SimpleMovementMode.Precise or SimpleMovementMode.Natural);

    /// <summary>Tells the user, once per mode, that a command uses a mode that will be removed.</summary>
    public static void WarnIfObsolete(string command, SimpleMovementMode mode) {
        if (!IsObsolete(mode) || !WarnedModes.TryAdd(mode, 0))
            return;
        DalamudApi.PluginLog.Warning(
            $"[{command}] the movement mode \"{FormatMode(mode)}\" is obsolete and will be removed: use \"precise\", or /moppath to go through several points without stopping");
    }

    public static string FormatMode(SimpleMovementMode mode) =>
        mode.ToString().ToLowerInvariant();

    public static SimpleMovementMode ParseModeOrDefault(string value, SimpleMovementMode fallback = SimpleMovementMode.Precise) {
        return TryParseMode(value, out var mode) ? mode : fallback;
    }

    public static bool TryParseMode(string value, out SimpleMovementMode mode) {
        mode = SimpleMovementMode.Precise;
        if (value.Equals("continuous", StringComparison.OrdinalIgnoreCase)) {
#pragma warning disable CS0618 // old macros still use it
            mode = SimpleMovementMode.Continuous;
#pragma warning restore CS0618
            return true;
        }

        if (value.Equals("precise", StringComparison.OrdinalIgnoreCase)) {
            mode = SimpleMovementMode.Precise;
            return true;
        }

        if (value.Equals("forward", StringComparison.OrdinalIgnoreCase)) {
#pragma warning disable CS0618 // old macros still use it
            mode = SimpleMovementMode.Forward;
#pragma warning restore CS0618
            return true;
        }

        if (value.Equals("natural", StringComparison.OrdinalIgnoreCase)) {
            mode = SimpleMovementMode.Natural;
            return true;
        }

        return false;
    }

    public static bool UsesLiveFormationTracking(SimpleMovementMode mode) =>
        mode == SimpleMovementMode.Natural;
}

/// <summary>How a formation move arrives. The numbers are saved in the configuration.</summary>
public enum SimpleMovementMode {
    /// <summary>Goes past the point without slowing down. Still accepted in macros, to be removed.</summary>
    [Obsolete("Use /moppath to go through several points without stopping, or Precise")]
    Continuous = 0,
    /// <summary>Goes to the exact point and stops.</summary>
    Precise = 1,
    /// <summary>Precise that stops as soon as it is within the precision. Still accepted in macros, to be removed.</summary>
    [Obsolete("Use Precise")]
    Forward = 2,
    /// <summary>Follows the anchor until stopped.</summary>
    Natural = 3,
}

public readonly record struct ContinuousMovementProgress(bool Complete, bool HasApproached);

public readonly record struct MovementControlState(uint MoveMode, uint PadMode);

public sealed class SimpleMovementProgressTracker {
    private Vector3 _lastSignificantPosition;
    private long _lastProgressMs;
    private bool _hasPosition;

    public void Reset() {
        _lastSignificantPosition = default;
        _lastProgressMs = 0;
        _hasPosition = false;
    }

    public bool Update(Vector3 position, long nowMs, float movementTolerance, int timeoutMs) {
        if (!_hasPosition) {
            _lastSignificantPosition = position;
            _lastProgressMs = nowMs;
            _hasPosition = true;
            return false;
        }

        if (Vector3.Distance(position, _lastSignificantPosition) > Math.Max(0, movementTolerance)) {
            _lastSignificantPosition = position;
            _lastProgressMs = nowMs;
            return false;
        }

        return nowMs - _lastProgressMs >= Math.Max(1, timeoutMs);
    }
}
