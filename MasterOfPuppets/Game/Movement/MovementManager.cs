using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;

using FFXIVClientStructs.FFXIV.Client.Game.Control;

// using GameObjectStruct = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

using MasterOfPuppets.Formations;

namespace MasterOfPuppets.Movement;

/// <summary>
/// Moves to a position, an object or along a path, through the <see cref="MovementEngine"/>.
/// </summary>
[AutoConstruct]
internal partial class MovementManager {
    /// <summary>Accepted distance when something blocks the exact position.</summary>
    private const float BlockedPrecision = 0.3f;

    private const int MaxStuckRetries = 3;
    private const int PathOriginSearchIntervalMs = 250;

    private readonly Configuration _config;
    private readonly MovementEngine _engine;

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

    /// <summary>
    /// Follows <paramref name="path"/> around the named character, wherever it goes, until the path ends (never, when it
    /// loops), another move takes over or <paramref name="token"/> is cancelled.
    /// </summary>
    public async Task FollowPathAsync(PathCommand command, CancellationToken token) {
        var request = await DalamudApi.Framework.RunOnFrameworkThread(() => StartPath(command));
        if (request == null)
            return;

        try {
            while (_engine.Request == request)
                await Task.Delay(50, token);
        } finally {
            if (token.IsCancellationRequested)
                await DalamudApi.Framework.RunOnFrameworkThread(() => {
                    if (_engine.Request == request)
                        _engine.Stop();
                });
        }
    }

    private MovementRequest? StartPath(PathCommand command) {
        if (!PathCommandResolver.TryResolve(_config, command, DalamudApi.PlayerState.ContentId, out var resolved, out var error)) {
            DalamudApi.PluginLog.Warning($"[moppath] {error}");
            return null;
        }
        if (resolved!.OriginId == DalamudApi.ObjectTable.LocalPlayer?.GameObjectId) {
            DalamudApi.PluginLog.Debug("[moppath] local character is the origin; remaining stationary");
            return null;
        }

        var path = resolved.Path;
        DalamudApi.PluginLog.Debug($"[moppath] origin=\"{command.Origin}\" formation=\"{command.FormationName}\" points={path.Points.Count} length={path.Length:F1} speed={path.Speed} loop={path.Loop} turn={command.Turn}");
        var originId = resolved.OriginId;
        var lastSearchMs = 0L;
        PathOrigin At(IGameObject origin) =>
            new(origin.Position, command.Turn ? origin.Rotation - resolved.OriginRotation : 0f);

        PathOrigin? CurrentOrigin() {
            if (DalamudApi.ObjectTable.SearchById(originId) is { } found)
                return At(found);

            // it may come back with another id; a target is only the one it was at the start
            var now = Environment.TickCount64;
            if (command.OriginKind != PathOriginKind.Named || now - lastSearchMs < PathOriginSearchIntervalMs)
                return null;
            lastSearchMs = now;
            if (FindObject(command.Origin) is not { } again)
                return null;
            originId = again.GameObjectId;
            return At(again);
        }

        var end = path.Points[^1].Offset;
        var request = new MovementRequest {
            Waypoints = [resolved.OriginPosition + new Vector3(end.X, 0f, end.Y)],
            Path = path,
            PathOrigin = CurrentOrigin,
            Precision = BlockedPrecision,
            ForceRun = true,
            CancelOnUserInput = _config.CancelMoveOnUserInput,
            AlignCamera = _config.AlignCameraToMovement,
            CameraHeight = _config.AlignCameraHeight,
        };
        return _engine.Start(request) ? request : null;
    }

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
    public static void SetWalking(bool isWalking) =>
        DalamudApi.Framework.RunOnFrameworkThread(() => WalkState.Override.UserWalking = isWalking);

    /// <summary>Toggles walk/run mode.</summary>
    public static void ToggleWalking() =>
        DalamudApi.Framework.RunOnFrameworkThread(() => WalkState.Override.UserWalking = !WalkState.Override.UserWalking);

    /// <summary>Enables or disables walk mode, during auto-run too.</summary>
    public static unsafe void SetWalkingAutoRun(bool isWalking) {
        DalamudApi.Framework.RunOnFrameworkThread(() => {
            var control = Control.Instance();
            if (control == null) return;
            WalkState.Override.UserWalking = isWalking;
            control->IsWalkingDuringAutorun = isWalking;
        });
    }

    // Object lookup
    public static Vector3? GetObjectPosition(string objectName) => FindObject(objectName)?.Position;

    /// <summary>
    /// The first object that can be targeted and has <paramref name="objectName"/> in its name. When there is none, the
    /// player with exactly that name: players hidden on this client (by a plugin, or the game's limit) cannot be targeted,
    /// but they are there, and their position is known.
    /// </summary>
    internal static IGameObject? FindObject(string objectName) {
        if (string.IsNullOrWhiteSpace(objectName)) return null;

        IGameObject? hidden = null;

        foreach (var actor in DalamudApi.ObjectTable) {
            if (actor == null) continue;
            var isTargetable = actor.IsTargetable;
            if (!isTargetable && (hidden != null || actor.ObjectKind != ObjectKind.Pc)) continue;

            var name = actor.Name.TextValue;
            if (name.Length == 0) continue;

            if (actor.ObjectKind == ObjectKind.Pc &&
                actor is IPlayerCharacter player &&
                player.HomeWorld.ValueNullable is { } world)
                name = $"{name}@{world.Name}";

            if (!isTargetable) {
                if (FormationCharacterName.IsSamePlayer(name, objectName))
                    hidden = actor;
                continue;
            }

            if (!name.Contains(objectName, StringComparison.InvariantCultureIgnoreCase)) continue;

            return actor;
        }

        return hidden;
    }

    private static IGameObject? FindObject(ulong objectId) =>
        DalamudApi.ObjectTable.FirstOrDefault(actor => actor != null && actor.GameObjectId == objectId);
}
