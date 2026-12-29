using System;
using System.Collections.Generic;
using System.Numerics;

namespace MasterOfPuppets.Movement;

/// <param name="Turn">How far the path is turned around it, in radians.</param>
internal readonly record struct PathOrigin(Vector3 Position, float Turn = 0f);

/// <summary>One move for the <see cref="MovementEngine"/>.</summary>
internal sealed record MovementRequest {
    /// <summary>World positions to visit in order; the last one is the destination.</summary>
    public required IReadOnlyList<Vector3> Waypoints { get; init; }

    /// <summary>
    /// A path to follow at a constant speed, around <see cref="PathOrigin"/>. Once it ends, the move goes on to the
    /// destination like any other.
    /// </summary>
    public MovementPath? Path { get; init; }

    /// <summary>Where the origin of <see cref="Path"/> is now; null while it is not found.</summary>
    public Func<PathOrigin?>? PathOrigin { get; init; }

    public MovementMode Mode { get; init; } = MovementMode.Precise;

    /// <summary>Distance from the destination accepted when the character cannot get closer.</summary>
    public float Precision { get; init; } = 0.1f;

    /// <summary>
    /// Ends the move as soon as it is true, for an object to interact with: its center may be inside a solid body, such
    /// as an aetheryte's. Null = go to the exact position.
    /// </summary>
    public Func<bool>? IsInReach { get; init; }

    /// <summary>Raw game rotation to face on arrival.</summary>
    public Angle? Facing { get; init; }

    /// <summary>Identifies a live formation move, whose destination is updated while it runs.</summary>
    public string? TrackingKey { get; init; }

    /// <summary>Keep <see cref="Facing"/> while moving, strafing and backpedalling as needed.</summary>
    public bool RelativeToFacing { get; init; }

    /// <summary>Run until the final approach even when the character is set to walk.</summary>
    public bool ForceRun { get; init; }

    /// <summary>The movement keys do not take the character off its way.</summary>
    public bool IgnoreUserInput { get; init; }

    public bool CancelOnUserInput { get; init; }
    public bool AlignCamera { get; init; }
    public float CameraHeight { get; init; }

    public bool StopOnStuck { get; init; }
    public float StuckTolerance { get; init; } = 0.05f;
    public int StuckTimeoutMs { get; init; } = 500;

    /// <summary>How many times being stuck is tolerated before giving up.</summary>
    public int StuckRetries { get; init; }
}
