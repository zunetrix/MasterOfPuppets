using System;
using System.Numerics;

using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Event;

using MasterOfPuppets.Movement;

using CharacterStruct = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;

namespace MasterOfPuppets;

public static unsafe class GameFunctions {
    private static readonly AutoMoveRequest* _autoMoveRequest;

    static GameFunctions() {
        if (DalamudApi.SigScanner.TryGetStaticAddressFromSig(Signatures.AutoMoveRequest, out var address))
            _autoMoveRequest = (AutoMoveRequest*)address;
        else
            DalamudApi.PluginLog.Warning("[GameFunctions] AutoMoveRequest not found");
    }

    public static void AbandonDuty() => EventFramework.LeaveCurrentContent(false);

    /// <summary>
    /// Rotates the local player to face the given angle reliably.
    /// Works without a selected target - AutoFaceTargetPosition takes a world
    /// position, not a target object.
    /// </summary>
    public static void FaceDirection(Angle angle) {
        var player = DalamudApi.ObjectTable.LocalPlayer;
        if (player == null) return;

        // Build a point 1 unit ahead in the desired direction.
        // The distance is irrelevant; only the direction is used internally.
        var targetPos = player.Position + angle.ToDirectionXZ();

        var am = ActionManager.Instance();
        if (am == null) return;

        // /autofacetarget on
        // need auto face target on action execution setting enabled
        uint savedAutoFaceTargetOnAction = DalamudApi.GameConfig.UiControl.GetUInt("AutoFaceTargetOnAction");
        DalamudApi.GameConfig.UiControl.Set("AutoFaceTargetOnAction", 1u);
        am->AutoFaceTargetPosition(&targetPos);
        DalamudApi.GameConfig.UiControl.Set("AutoFaceTargetOnAction", savedAutoFaceTargetOnAction);

        // Reset DesiredRotation so the interpolator does not undo our
        // facing on the very next frame.
        var character = (CharacterStruct*)player.Address;
        ((MoveControllerEx*)&character->MoveController)->DesiredRotation = angle.Rad;
    }

    // TODO: find why this simply use wont work with move/formation
    public static void FaceDirectionCS(Angle angle) {
        var player = DalamudApi.ObjectTable.LocalPlayer;
        if (player == null) return;

        var csPlayer = (FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)player.Address;
        if (csPlayer == null) return;
        csPlayer->SetRotation(angle.Rad);
    }


    public static void FaceDirectionDeferred(Angle angle) {
        DalamudApi.Framework.RunOnTick(() => {
            if (DalamudApi.ObjectTable.LocalPlayer == null) return;
            if (!DalamudApi.ClientState.IsLoggedIn) return;
            FaceDirection(angle);
        });
    }

    /// <summary>Rotates the local player to face a world-space position.</summary>
    public static void FaceDirection(Vector3 target) {
        var player = DalamudApi.ObjectTable.LocalPlayer;
        if (player == null) return;
        FaceDirection(MathF.Atan2(
            target.X - player.Position.X,
            target.Z - player.Position.Z).Radians());
    }

    /// <summary>Activates the game's native follow mode targeting the given entity.</summary>
    public static void Follow(uint entityId) => RequestAutoMove(entityId, AutoMoveKind.Follow);

    /// <summary>Deactivates the game's native follow mode.</summary>
    public static void StopFollow() => RequestAutoMove(AutoMoveRequest.NoTarget, AutoMoveKind.Cancel);

    private static void RequestAutoMove(ulong targetId, AutoMoveKind kind) {
        if (_autoMoveRequest == null) return;
        _autoMoveRequest->TargetId = targetId;
        _autoMoveRequest->Kind = kind;
        _autoMoveRequest->Silent = false;
    }
}
