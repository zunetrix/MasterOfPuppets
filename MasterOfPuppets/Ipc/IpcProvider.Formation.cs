using System;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

using Dalamud.Interface.ImGuiNotification;

using MasterOfPuppets.Formations;
using MasterOfPuppets.Movement;

namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    /// <summary>
    /// Broadcasts a formation execution to all local clients.
    /// The anchor's world position, facing, and content ID are included so each
    /// client can place its assigned point relative to the anchor's saved point.
    /// </summary>
    public void ExecuteFormation(string name, bool useTargetAnchor = false, SimpleMovementMode movementMode = SimpleMovementMode.Precise) {
        ExecuteFormation(name, useTargetAnchor ? FormationAnchorReference.Target : FormationAnchorReference.Self, movementMode);
    }

    public void ExecuteFormation(
        string name,
        FormationAnchorReference anchor,
        SimpleMovementMode movementMode = SimpleMovementMode.Precise) {
        _ = DalamudApi.Framework.RunOnFrameworkThread(() => ExecuteFormationOnFrameworkThread(name, anchor, movementMode));
    }

    private void ExecuteFormationOnFrameworkThread(
        string name,
        FormationAnchorReference anchor,
        SimpleMovementMode movementMode = SimpleMovementMode.Precise) {
        var player = DalamudApi.ObjectTable.LocalPlayer;
        if (player == null) return;

        var formation = Plugin.Config.Formations.FirstOrDefault(f =>
            string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
        if (formation == null) {
            DalamudApi.ShowNotification($"Formation '{name}' not found.", NotificationType.Error, 5000);
            return;
        }

        var issuerCid = DalamudApi.PlayerState.ContentId;
        if (issuerCid == 0)
            return;

        if (FormationAnchorRules.ShouldRejectIssuer(formation, issuerCid, Plugin.Config.CidsGroups)) {
            DalamudApi.ShowNotification($"Current character is not assigned to formation '{name}'.", NotificationType.Error, 5000);
            return;
        }

        if (!TryGetFormationAnchor(formation, anchor, issuerCid, out var anchorPos, out var anchorRot, out var anchorCid, out var anchorGameObjectId, out var anchorName, out var normalizeAnchorRotation))
            return;

        BroadCast(IpcMessage.Create(IpcMessageType.ExecuteFormation,
            name,
            anchorPos.X.ToString("G", CultureInfo.InvariantCulture),
            anchorPos.Y.ToString("G", CultureInfo.InvariantCulture),
            anchorPos.Z.ToString("G", CultureInfo.InvariantCulture),
            anchorRot.ToString("G", CultureInfo.InvariantCulture),
            anchorCid.ToString(CultureInfo.InvariantCulture),
            SimpleInputMovement.FormatMode(movementMode),
            anchorGameObjectId.ToString(CultureInfo.InvariantCulture),
            anchorName,
            normalizeAnchorRotation ? "1" : "0").Serialize(), includeSelf: true);
    }

    public Task ExecuteFormationMove(
        string name,
        bool reverse = false,
        int step = 1,
        int sequenceIndex = 0,
        SimpleMovementMode movementMode = SimpleMovementMode.Precise,
        FormationMoveAnchorMode anchorMode = FormationMoveAnchorMode.Self) =>
        ExecuteFormationMove(
            name,
            reverse,
            step,
            sequenceIndex,
            movementMode,
            anchorMode == FormationMoveAnchorMode.Target ? FormationAnchorReference.Target : FormationAnchorReference.Self);

    public Task ExecuteFormationMove(
        string name,
        bool reverse = false,
        int step = 1,
        int sequenceIndex = 0,
        SimpleMovementMode movementMode = SimpleMovementMode.Precise,
        FormationAnchorReference? anchor = null) =>
        DalamudApi.Framework.RunOnFrameworkThread(() => ExecuteFormationMoveOnFrameworkThread(
            name,
            reverse,
            step,
            sequenceIndex,
            movementMode,
            anchor ?? FormationAnchorReference.Self));

    private void ExecuteFormationMoveOnFrameworkThread(
        string name,
        bool reverse = false,
        int step = 1,
        int sequenceIndex = 0,
        SimpleMovementMode movementMode = SimpleMovementMode.Precise,
        FormationAnchorReference? anchor = null) {
        var player = DalamudApi.ObjectTable.LocalPlayer;
        if (player == null) return;

        var formation = Plugin.Config.Formations.FirstOrDefault(f =>
            string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
        if (formation == null) {
            DalamudApi.ShowNotification($"Formation '{name}' not found.", NotificationType.Error, 5000);
            return;
        }

        var issuerCid = DalamudApi.PlayerState.ContentId;
        if (issuerCid == 0)
            return;

        if (FormationAnchorRules.ShouldRejectIssuer(formation, issuerCid, Plugin.Config.CidsGroups)) {
            DalamudApi.ShowNotification($"Current character is not assigned to formation '{name}'.", NotificationType.Error, 5000);
            return;
        }

        var effectiveAnchor = anchor ?? FormationAnchorReference.Self;
        if (!TryGetFormationAnchor(formation, effectiveAnchor, issuerCid, out var anchorPos, out var anchorRot, out var anchorCid, out var anchorGameObjectId, out var anchorName, out var normalizeAnchorRotation))
            return;

        BroadCast(IpcMessage.Create(IpcMessageType.ExecuteFormationMove,
            name,
            anchorPos.X.ToString("G", CultureInfo.InvariantCulture),
            anchorPos.Y.ToString("G", CultureInfo.InvariantCulture),
            anchorPos.Z.ToString("G", CultureInfo.InvariantCulture),
            anchorRot.ToString("G", CultureInfo.InvariantCulture),
            anchorCid.ToString(CultureInfo.InvariantCulture),
            reverse ? "1" : "0",
            Math.Max(1, step).ToString(CultureInfo.InvariantCulture),
            sequenceIndex.ToString(CultureInfo.InvariantCulture),
            SimpleInputMovement.FormatMode(movementMode),
            effectiveAnchor.Kind == FormationAnchorKind.FocusTarget ? "ftarget"
                : effectiveAnchor.Kind == FormationAnchorKind.Target ? "target"
                : "self",
            anchorGameObjectId.ToString(CultureInfo.InvariantCulture),
            anchorName,
            normalizeAnchorRotation ? "1" : "0").Serialize(), includeSelf: true);
    }

    private FormationPoint? GetAssignedPoint(Formation formation, ulong playerCid) =>
        FormationExecution.GetAssignedPoint(formation, playerCid, Plugin.Config.CidsGroups);

    private bool TryGetFormationAnchor(
        Formation formation,
        FormationAnchorReference anchor,
        ulong issuerCid,
        out Vector3 position,
        out float rotation,
        out ulong cid,
        out ulong gameObjectId,
        out string name,
        out bool normalizeAnchorRotation) {
        position = default;
        rotation = default;
        cid = default;
        gameObjectId = default;
        name = string.Empty;
        normalizeAnchorRotation = false;

        var player = DalamudApi.ObjectTable.LocalPlayer;
        if (player == null) return false;

        if (anchor.Kind == FormationAnchorKind.Default)
            anchor = FormationAnchorReference.Self;

        if (!FormationAnchorResolver.TryResolve(Plugin, formation, anchor, out var resolved, out var failureReason, out var failureKind)) {
            // Point-1-unassigned formations use point 1 as a wildcard origin: when no
            // target/focus target is selected, fall back to the issuer (self) as the leader.
            // When point 1 is assigned, missing target/focus target is a no-op (legacy behavior).
            if (FormationAnchorRules.ShouldUseLeaderFallbackOnTargetlessAnchor(formation, anchor.Kind)
                && FormationAnchorResolver.TryResolve(Plugin, formation, FormationAnchorReference.Self, out var selfResolved, out _, out _)) {
                resolved = selfResolved;
                anchor = FormationAnchorReference.Self;
            } else {
                if (FormationLocalMovementExecutor.IsTransientAnchorFailure(failureKind)) {
                    DalamudApi.PluginLog.Debug($"[FormationAnchor] {failureReason}");
                } else {
                    DalamudApi.ShowNotification(failureReason, NotificationType.Error, 5000);
                }
                return false;
            }
        }

        cid = FormationAnchorRules.SelectAnchorCid(formation, anchor.Kind, resolved.ContentId ?? 0, issuerCid, Plugin.Config.CidsGroups);
        gameObjectId = resolved.GameObjectId ?? 0;
        name = resolved.Name;
        position = resolved.Position;
        rotation = resolved.Rotation;

        normalizeAnchorRotation = ShouldNormalizeAssignedAnchorRotation(anchor) && cid != 0 && GetAssignedPoint(formation, cid) is { };
        if (normalizeAnchorRotation && GetAssignedPoint(formation, cid) is { } anchorPoint)
            rotation = FormationMath.GetFormationFrameRotation(anchorPoint, resolved.Rotation);

        return true;
    }

    private static bool ShouldNormalizeAssignedAnchorRotation(FormationAnchorReference anchor) =>
        anchor.Kind is FormationAnchorKind.Self
            or FormationAnchorKind.Sender
            or FormationAnchorKind.Named;
}
