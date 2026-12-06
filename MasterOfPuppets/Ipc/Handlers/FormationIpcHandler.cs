using System;
using System.Globalization;
using System.Linq;
using System.Numerics;

using MasterOfPuppets.Formations;
using MasterOfPuppets.Movement;

namespace MasterOfPuppets.Ipc;

/// <summary>Applies the formation messages: each client moves to its point relative to the anchor.</summary>
internal sealed class FormationIpcHandler : IIpcHandler {
    private readonly Plugin _plugin;

    public FormationIpcHandler(Plugin plugin) {
        _plugin = plugin;
    }

    [IpcHandle(IpcMessageType.ExecuteFormation)]
    private void HandleExecuteFormation(IpcMessage message) {
        _ = DalamudApi.Framework.RunOnFrameworkThread(() => HandleExecuteFormationOnFrameworkThread(message));
    }

    private void HandleExecuteFormationOnFrameworkThread(IpcMessage message) {
        if (message.StringData == null || message.StringData.Length < 6) return;
        var name = message.StringData[0];
        if (!float.TryParse(message.StringData[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float lx)) return;
        if (!float.TryParse(message.StringData[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float ly)) return;
        if (!float.TryParse(message.StringData[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float lz)) return;
        if (!float.TryParse(message.StringData[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float anchorRot)) return;
        if (!ulong.TryParse(message.StringData[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong anchorCid)) return;
        var movementMode = message.StringData.Length >= 7
            ? SimpleInputMovement.ParseModeOrDefault(message.StringData[6], SimpleMovementMode.Precise)
            : SimpleMovementMode.Precise;
        var anchorGameObjectId = message.StringData.Length >= 8
            && ulong.TryParse(message.StringData[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedObjectId)
                ? parsedObjectId
                : 0;
        var anchorName = message.StringData.Length >= 9
            ? message.StringData[8]
            : _plugin.Config.Characters.FirstOrDefault(character => character.Cid == anchorCid)?.Name ?? string.Empty;
        var normalizeAnchorRotation = message.StringData.Length < 10 || message.StringData[9] == "1";

        var formation = _plugin.Config.Formations.FirstOrDefault(f =>
            string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
        if (formation == null) {
            DalamudApi.PluginLog.Warning($"[ExecuteFormation] Formation '{name}' not found.");
            return;
        }

        var playerCid = DalamudApi.PlayerState.ContentId;
        if (anchorCid != 0 && playerCid == anchorCid) return;

        var point = GetAssignedPoint(formation, playerCid);
        if (point == null) return;

        var anchorPoint = anchorCid != 0
            ? GetAssignedPoint(formation, anchorCid)
            : formation.Points.ElementAtOrDefault(0);
        if (anchorPoint == null) return;

        var anchorPos = new Vector3(lx, ly, lz);
        var (worldPos, facingRad) = FormationMath.GetMopRelativeWorld(anchorPoint, point, anchorPos, anchorRot);
        // DalamudApi.PluginLog.Warning($"[ExecuteFormation] anchorPos: {anchorPos} worldPos: {worldPos} faceDirection: {facingRad}");

        // _plugin.MovementManager.MoveTo(worldPos, facingRad.Radians());
        var trackingKey = $"ExecuteFormation:{name}:{anchorCid}:{playerCid}";
        if (SimpleInputMovement.UsesLiveFormationTracking(movementMode)) {
            var anchorPointIndex = anchorCid != 0
                ? FormationExecution.GetAssignedPointIndex(formation, anchorCid, _plugin.Config.CidsGroups)
                : FormationPointMovement.AnchorPointIndex;
            var destinationPointIndex = FormationExecution.GetAssignedPointIndex(formation, playerCid, _plugin.Config.CidsGroups);
            _plugin.FormationTrackingSession.Start(
                formation,
                destinationPointIndex,
                anchorPointIndex,
                anchorCid,
                anchorGameObjectId,
                anchorName,
                anchorPos,
                anchorRot,
                anchorRot,
                normalizeAnchorRotation,
                trackingKey);
        } else {
            _plugin.FormationTrackingSession.Stop();
            FormationLocalMovementExecutor.MoveToComputed(_plugin.SimpleInputMovement, _plugin.Config, worldPos, facingRad, movementMode, trackingKey);
        }

        // Member faces the same direction as the anchor (north offset = 0)
        // _plugin.MovementManager.MoveTo(worldPos, anchorRot.Radians());
    }

    [IpcHandle(IpcMessageType.ExecuteFormationMove)]
    private void HandleExecuteFormationMove(IpcMessage message) {
        _ = DalamudApi.Framework.RunOnFrameworkThread(() => HandleExecuteFormationMoveOnFrameworkThread(message));
    }

    private void HandleExecuteFormationMoveOnFrameworkThread(IpcMessage message) {
        if (message.StringData == null || message.StringData.Length < 9) return;
        var name = message.StringData[0];
        if (!float.TryParse(message.StringData[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float lx)) return;
        if (!float.TryParse(message.StringData[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float ly)) return;
        if (!float.TryParse(message.StringData[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float lz)) return;
        if (!float.TryParse(message.StringData[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float anchorRot)) return;
        if (!ulong.TryParse(message.StringData[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong anchorCid)) return;
        var reverse = message.StringData[6] == "1";
        if (!int.TryParse(message.StringData[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out var step)) return;
        if (!int.TryParse(message.StringData[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out var sequenceIndex)) return;
        var movementMode = message.StringData.Length >= 10
            ? SimpleInputMovement.ParseModeOrDefault(message.StringData[9], SimpleMovementMode.Precise)
            : SimpleMovementMode.Precise;
        var anchorGameObjectId = message.StringData.Length >= 12
            && ulong.TryParse(message.StringData[11], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedObjectId)
                ? parsedObjectId
                : 0;
        var anchorName = message.StringData.Length >= 13
            ? message.StringData[12]
            : _plugin.Config.Characters.FirstOrDefault(character => character.Cid == anchorCid)?.Name ?? string.Empty;
        var normalizeAnchorRotation = message.StringData.Length >= 14
            ? message.StringData[13] == "1"
            : message.StringData.Length < 11 || message.StringData[10] == "self";
        var formation = _plugin.Config.Formations.FirstOrDefault(f =>
            string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
        if (formation == null) {
            DalamudApi.PluginLog.Warning($"[ExecuteFormationMove] Formation '{name}' not found.");
            return;
        }

        var playerCid = DalamudApi.PlayerState.ContentId;
        if (anchorCid != 0 && playerCid == anchorCid)
            return;

        var playerPointIndex = FormationExecution.GetAssignedPointIndex(formation, playerCid, _plugin.Config.CidsGroups);
        if (playerPointIndex < 0)
            return;

        var anchorPointIndex = anchorCid != 0
            ? FormationExecution.GetAssignedPointIndex(formation, anchorCid, _plugin.Config.CidsGroups)
            : FormationPointMovement.AnchorPointIndex;
        if (anchorPointIndex < 0)
            return;

        var sequence = FormationPath.BuildDestinationSequence(formation, anchorPointIndex, playerPointIndex, step, reverse);
        var destinationPointIndex = FormationAnchorRules.ResolveMoveDestinationPointIndex(
            anchorCid, playerPointIndex, anchorPointIndex, sequence, sequenceIndex);
        if (destinationPointIndex < 0)
            return;
        var move = FormationPointMovement.BuildAnchoredWorldMove(
            formation,
            destinationPointIndex,
            anchorPointIndex,
            new Vector3(lx, ly, lz),
            anchorRot);
        if (move == null) return;

        var trackingKey = $"ExecuteFormationMove:{name}:{anchorCid}:{playerCid}:{reverse}:{step}:{sequenceIndex}";
        if (SimpleInputMovement.UsesLiveFormationTracking(movementMode)) {
            _plugin.FormationTrackingSession.Start(
                formation,
                destinationPointIndex,
                anchorPointIndex,
                anchorCid,
                anchorGameObjectId,
                anchorName,
                new Vector3(lx, ly, lz),
                anchorRot,
                anchorRot,
                normalizeAnchorRotation,
                trackingKey);
        } else {
            _plugin.FormationTrackingSession.Stop();
            FormationLocalMovementExecutor.MoveToComputed(_plugin.SimpleInputMovement, _plugin.Config, move.Value.Position, move.Value.Rotation, movementMode, trackingKey);
        }
    }

    private FormationPoint? GetAssignedPoint(Formation formation, ulong playerCid) =>
        FormationExecution.GetAssignedPoint(formation, playerCid, _plugin.Config.CidsGroups);
}
