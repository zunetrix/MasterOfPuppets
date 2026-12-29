using System;
using System.Collections.Concurrent;
using System.Numerics;

namespace MasterOfPuppets.Movement;

/// <summary>Moves for formations, through the <see cref="MovementEngine"/>.</summary>
[AutoConstruct]
internal sealed partial class FormationMovement {
    public const float ContinuousPassEpsilon = 0.01f;

    // macros run outside the framework thread
    private static readonly ConcurrentDictionary<MovementMode, byte> WarnedModes = new();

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
        MovementMode movementMode = MovementMode.Precise,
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

        if (movementMode == MovementMode.Natural && trackingKey != null && _engine.IsLiveMove(trackingKey)) {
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
            ForceRun = movementMode is MovementMode.Precise or MovementMode.Forward,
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
    public static bool IsObsolete(MovementMode mode) =>
        mode is not (MovementMode.Precise or MovementMode.Natural);

    /// <summary>Tells the user, once per mode, that a command uses a mode kept only for old macros.</summary>
    public static void WarnIfObsolete(string command, MovementMode mode) {
        if (!IsObsolete(mode) || !WarnedModes.TryAdd(mode, 0))
            return;
        DalamudApi.PluginLog.Warning(
            $"[{command}] the movement mode \"{FormatMode(mode)}\" is obsolete, kept for old macros: use \"precise\", or /moppath to go through several points without stopping");
    }

    public static string FormatMode(MovementMode mode) =>
        mode.ToString().ToLowerInvariant();

    public static MovementMode ParseModeOrDefault(string value, MovementMode fallback = MovementMode.Precise) {
        return TryParseMode(value, out var mode) ? mode : fallback;
    }

    public static bool TryParseMode(string value, out MovementMode mode) {
        mode = MovementMode.Precise;
        if (value.Equals("continuous", StringComparison.OrdinalIgnoreCase)) {
#pragma warning disable CS0618 // old macros still use it
            mode = MovementMode.Continuous;
#pragma warning restore CS0618
            return true;
        }

        if (value.Equals("precise", StringComparison.OrdinalIgnoreCase)) {
            mode = MovementMode.Precise;
            return true;
        }

        if (value.Equals("forward", StringComparison.OrdinalIgnoreCase)) {
#pragma warning disable CS0618 // old macros still use it
            mode = MovementMode.Forward;
#pragma warning restore CS0618
            return true;
        }

        if (value.Equals("natural", StringComparison.OrdinalIgnoreCase)) {
            mode = MovementMode.Natural;
            return true;
        }

        return false;
    }

    public static bool UsesLiveFormationTracking(MovementMode mode) =>
        mode == MovementMode.Natural;
}

public readonly record struct ContinuousMovementProgress(bool Complete, bool HasApproached);

public readonly record struct MovementControlState(uint MoveMode, uint PadMode);
