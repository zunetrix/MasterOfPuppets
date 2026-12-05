namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    public void ExecuteMoveToMyTarget() {
        if (DalamudApi.ObjectTable.LocalPlayer == null) return;
        var targetObjectId = DalamudApi.ObjectTable.LocalPlayer.TargetObjectId;
        if (targetObjectId == 0) return;
        BroadCast(IpcMessage.Create(IpcMessageType.ExecuteMoveToMyTarget, targetObjectId).Serialize(), includeSelf: false);
    }

    public void ExecuteStackOnMe() {
        if (DalamudApi.ObjectTable.LocalPlayer == null) return;
        var targetObjectId = DalamudApi.ObjectTable.LocalPlayer.GameObjectId;
        BroadCast(IpcMessage.Create(IpcMessageType.ExecuteStackOnMe, targetObjectId).Serialize(), includeSelf: false);
    }

    public void ExecuteToggleWalking() {
        BroadCast(IpcMessage.Create(IpcMessageType.ExecuteToggleWalking).Serialize(), includeSelf: true);
    }

    public void StopMovement() {
        Plugin.StopAllMovementLocal();
        BroadCast(IpcMessage.Create(IpcMessageType.StopMovement).Serialize(), includeSelf: false);
    }
}
