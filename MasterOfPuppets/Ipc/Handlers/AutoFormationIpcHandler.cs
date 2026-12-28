using System.Collections.Generic;
using System.Numerics;

using Dalamud.Game.ClientState.Conditions;

using MasterOfPuppets.Formations;
using MasterOfPuppets.Movement;

namespace MasterOfPuppets.Ipc;

/// <summary>Applies <see cref="IpcMessageType.ExecuteAutoFormation"/>: each client moves to the slot with its CID.</summary>
[AutoConstruct]
internal sealed partial class AutoFormationIpcHandler : IIpcHandler {
    private readonly Configuration _config;
    private readonly FormationTrackingSession _formationTracking;
    private readonly SimpleInputMovement _simpleInputMovement;

    // last sequence applied per sender process: an older message arriving late is dropped
    private readonly Dictionary<string, long> _lastSequence = [];

    [IpcHandle(IpcMessageType.ExecuteAutoFormation)]
    private void HandleExecuteAutoFormation(IpcMessage message) {
        if (message.Data == null || message.Data.Length == 0)
            return;

        AutoFormationPayload payload;
        try {
            payload = message.Data.ProtoDeserialize<AutoFormationPayload>();
        } catch (System.Exception e) {
            DalamudApi.PluginLog.Warning(e, "[AutoFormation] invalid payload");
            return;
        }

        var sender = message.InstanceId ?? message.BroadcasterId.ToString();
        _ = DalamudApi.Framework.RunOnFrameworkThread(() => Apply(sender, payload));
    }

    private void Apply(string sender, AutoFormationPayload payload) {
        if (_lastSequence.TryGetValue(sender, out var last) && payload.Sequence < last)
            return;
        _lastSequence[sender] = payload.Sequence;

        var player = DalamudApi.ObjectTable.LocalPlayer;
        var localCid = DalamudApi.PlayerState.ContentId;
        if (player == null || localCid == 0)
            return;

        var slot = payload.Slots.Find(s => s.Cid == localCid);
        if (slot == null)
            return;

        if (payload.TerritoryId != DalamudApi.ClientState.TerritoryType) {
            DalamudApi.PluginLog.Debug("[AutoFormation] ignored: different zone");
            return;
        }

        if (DalamudApi.Condition[ConditionFlag.BetweenAreas]
            || DalamudApi.Condition[ConditionFlag.BetweenAreas51]
            || DalamudApi.Condition[ConditionFlag.OccupiedInCutSceneEvent]
            || DalamudApi.Condition[ConditionFlag.WatchingCutscene]
            || DalamudApi.Condition[ConditionFlag.WatchingCutscene78]) {
            DalamudApi.PluginLog.Debug("[AutoFormation] ignored: between areas or in a cutscene");
            return;
        }

        var movementMode = SimpleInputMovement.ParseModeOrDefault(payload.MovementMode, SimpleMovementMode.Precise);
        var followAnchor = SimpleInputMovement.UsesLiveFormationTracking(movementMode);
        if (followAnchor && payload.AnchorGameObjectId == 0) {
            // a fixed position has nothing to follow, and a Natural move would hold the character on it
            movementMode = SimpleMovementMode.Precise;
            followAnchor = false;
        }

        if (followAnchor && (payload.AnchorContentId == localCid || payload.AnchorGameObjectId == player.GameObjectId)) {
            // the others follow this character: it stays free to move, and lets go of any move it still had
            _formationTracking.Stop();
            if (_simpleInputMovement.IsMoving)
                _simpleInputMovement.StopMove();
            return;
        }

        var anchorPosition = new Vector3(payload.AnchorX, payload.AnchorY, payload.AnchorZ);
        var offset = new Vector3(slot.OffsetX, 0f, slot.OffsetZ);
        var (position, rotation) = FormationMath.ToMopWorld(offset, slot.AngleDegrees, anchorPosition, payload.AnchorRotation);

        if (payload.MaxDistance > 0f) {
            var distance = Vector2.Distance(new Vector2(player.Position.X, player.Position.Z), new Vector2(position.X, position.Z));
            if (distance > payload.MaxDistance) {
                DalamudApi.PluginLog.Debug($"[AutoFormation] ignored: slot is {distance:F1}y away (limit {payload.MaxDistance:F0}y)");
                return;
            }
        }

        var trackingKey = $"AutoFormation:{payload.Sequence}:{localCid}";

        if (followAnchor) {
            // point 1 = the anchor, point 2 = this client's slot
            var formation = new Formation {
                Name = "Auto Formation",
                Points = [
                    new FormationPoint { Offset = Vector3.Zero },
                    new FormationPoint { Offset = offset, Angle = slot.AngleDegrees },
                ],
            };
            _formationTracking.Start(
                formation,
                destinationPointIndex: 1,
                anchorPointIndex: 0,
                anchorContentId: payload.AnchorContentId == 0 ? null : payload.AnchorContentId,
                anchorGameObjectId: payload.AnchorGameObjectId,
                anchorName: payload.AnchorName,
                fallbackAnchorPosition: anchorPosition,
                fallbackAnchorRotation: payload.AnchorRotation,
                fallbackAnchorActorRotation: payload.AnchorRotation,
                normalizeAnchorRotation: false,
                trackingKey: trackingKey);
            return;
        }

        _formationTracking.Stop();
        FormationLocalMovementExecutor.MoveToComputed(_simpleInputMovement, _config, position, rotation, movementMode, trackingKey);
    }
}
