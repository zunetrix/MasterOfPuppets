using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;

using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;

using FFXIVClientStructs.FFXIV.Client.Game.Control;

// using GameObjectStruct = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace MasterOfPuppets.Movement;

/// <summary>
/// Moves to a position, an object or along a path, through the <see cref="MovementEngine"/>.
/// </summary>
[AutoConstruct]
internal partial class MovementManager {
    /// <summary>Accepted distance when something blocks the exact position.</summary>
    private const float BlockedPrecision = 0.3f;

    private readonly Configuration _config;
    private readonly MovementEngine _engine;
    private const int MaxStuckRetries = 3;

    private bool StartEngine(IReadOnlyList<Vector3> waypoints, Angle? facing = null, Func<bool>? isInReach = null) =>
        _engine.Start(new MovementRequest {
            Waypoints = waypoints,
            Precision = BlockedPrecision,
            IsInReach = isInReach,
            Facing = facing,
            CancelOnUserInput = _config.CancelMoveOnUserInput,
            AlignCamera = _config.AlignCameraToMovement,
            CameraHeight = _config.AlignCameraHeight,
            // a counter or a wall may be in the way of the object
            StopOnStuck = _config.StopOnStuck || isInReach != null,
            StuckTolerance = _config.StuckTolerance,
            StuckTimeoutMs = _config.StuckTimeoutMs,
            StuckRetries = MaxStuckRetries,
        });

    /// <summary>
    /// Moves to the position of <paramref name="target"/>, or only into its <see cref="InteractionRange"/>. An aetheryte
    /// or shard is always approached only into range, because its body blocks the way.
    /// </summary>
    private void MoveToObject(IGameObject target, bool stopInRange = false) {
        var position = target.Position;
        if (stopInRange || AethernetCatalog.IsAethernetObject(target))
            StartEngine([position], isInReach: () => InteractionRange.IsInReach(target));
        else
            StartEngine([position]);
    }

    /// <summary>Moves along an explicit multi-waypoint path. Framework thread only.</summary>
    public bool MoveToPath(IReadOnlyList<Vector3> path) => StartEngine([.. path]);

    // Public movement API

    /// <summary>Moves to an absolute world coordinate.</summary>
    public void MoveTo(Vector3 destination, Angle? facing = null) {
        DalamudApi.Framework.RunOnFrameworkThread(() => {
            StartEngine([destination], facing);
        });
    }

    /// <summary>Moves to <paramref name="origin"/> + <paramref name="offset"/>.</summary>
    public void MoveTo(Vector3 offset, Vector3 origin, Angle? facing = null) {
        DalamudApi.Framework.RunOnFrameworkThread(() => {
            StartEngine([origin + offset], facing);
        });
    }

    /// <summary>Moves to an offset relative to a named object's position.</summary>
    public void MoveTo(Vector3 offset, string objectName, Angle? facing = null) {
        DalamudApi.Framework.RunOnFrameworkThread(() => {
            var origin = GetObjectPosition(objectName);
            if (origin == null) {
                DalamudApi.PluginLog.Debug($"MoveTo: object not found \"{objectName}\"");
                return;
            }
            StartEngine([origin.Value + offset], facing);
        });
    }

    /// <summary>Moves to the object with the given ID (see <see cref="MoveToObject"/>).</summary>
    public void MoveTo(ulong objectId, bool stopInRange = false) {
        DalamudApi.Framework.RunOnFrameworkThread(() => {
            var target = FindObject(objectId);
            if (target == null) {
                DalamudApi.PluginLog.Debug($"MoveTo: object not found id={objectId}");
                return;
            }
            MoveToObject(target, stopInRange);
        });
    }

    /// <summary>Moves to the first matching object by name (see <see cref="MoveToObject"/>).</summary>
    public void MoveTo(string objectName) {
        DalamudApi.Framework.RunOnFrameworkThread(() => {
            var target = FindObject(objectName);
            if (target == null) {
                DalamudApi.PluginLog.Debug($"MoveTo: object not found \"{objectName}\"");
                return;
            }
            MoveToObject(target);
        });
    }

    /// <summary>Moves to the current target (see <see cref="MoveToObject"/>).</summary>
    public void MoveToTarget(bool stopInRange = false) {
        DalamudApi.Framework.RunOnFrameworkThread(() => {
            var targetId = GameTargetManager.GetTargetObjectId();
            if (targetId == null) return;
            MoveTo(targetId.Value, stopInRange);
        });
    }

    /// <summary>Stops all movement, the game's own follow included.</summary>
    public void StopMove() {
        DalamudApi.Framework.RunOnFrameworkThread(() => {
            GameFunctions.StopFollow();
            _engine.Stop();
        });
    }

    /// <summary>Rotates the character to face the given angle without moving.</summary>
    public void FaceDirection(Angle angle) {
        DalamudApi.Framework.RunOnFrameworkThread(() => _engine.Face(angle));
    }

    /// <summary>Activates the game's native follow mode to follow the given entity.</summary>
    public static void Follow(uint entityId) => GameFunctions.Follow(entityId);

    /// <summary>Stops the game's native follow mode.</summary>
    public static void StopFollow() => GameFunctions.StopFollow();

    // Walking control
    /// <summary>Enables or disables walk mode.</summary>
    public static unsafe void SetWalking(bool isWalking) {
        DalamudApi.Framework.RunOnFrameworkThread(() => {
            var control = Control.Instance();
            if (control == null) return;
            control->IsWalking = isWalking;
        });
    }

    /// <summary>Toggles walk/run mode.</summary>
    public static unsafe void ToggleWalking() {
        DalamudApi.Framework.RunOnFrameworkThread(() => {
            var control = Control.Instance();
            if (control == null) return;
            control->IsWalking = !control->IsWalking;
        });
    }

    /// <summary>Forces walk mode during auto-run as well as manual movement.</summary>
    public static unsafe void SetWalkingAutoRun(bool isWalking) {
        DalamudApi.Framework.RunOnFrameworkThread(() => {
            var control = Control.Instance();
            if (control == null) return;
            control->IsWalking = true;
            const int isWalkingWhileAutoRunOffset = 29976;
            Marshal.WriteByte((nint)control, isWalkingWhileAutoRunOffset, 0x1);
        });
    }

    // Object lookup
    public static Vector3? GetObjectPosition(string objectName) => FindObject(objectName)?.Position;

    private static IGameObject? FindObject(string objectName) {
        if (string.IsNullOrWhiteSpace(objectName)) return null;

        foreach (var actor in DalamudApi.ObjectTable) {
            if (actor == null) continue;
            if (!actor.IsTargetable) continue;

            var name = actor.Name.TextValue;
            if (name.Length == 0) continue;

            if (actor.ObjectKind == ObjectKind.Pc &&
                actor is IPlayerCharacter player &&
                player.HomeWorld.ValueNullable is { } world)
                name = $"{name}@{world.Name}";

            if (!name.Contains(objectName, StringComparison.InvariantCultureIgnoreCase)) continue;

            return actor;
        }

        return null;
    }

    private static IGameObject? FindObject(ulong objectId) =>
        DalamudApi.ObjectTable.FirstOrDefault(actor => actor != null && actor.GameObjectId == objectId);
}
