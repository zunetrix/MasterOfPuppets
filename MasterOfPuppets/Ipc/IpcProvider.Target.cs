namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    public void ExecuteTargetMyTarget() {
        if (DalamudApi.ObjectTable.LocalPlayer == null) return;
        var targetObjectId = DalamudApi.ObjectTable.LocalPlayer.TargetObjectId;
        if (targetObjectId == 0) return;
        BroadCast(IpcMessage.Create(IpcMessageType.ExecuteTargetMyTarget, targetObjectId).Serialize(), includeSelf: false);
    }

    public void ExecuteInteractWithMyTarget() {
        if (DalamudApi.ObjectTable.LocalPlayer == null) return;
        var targetObjectId = DalamudApi.ObjectTable.LocalPlayer.TargetObjectId;
        if (targetObjectId == 0) return;
        BroadCast(IpcMessage.Create(IpcMessageType.ExecuteInteractWithMyTarget, targetObjectId).Serialize(), includeSelf: true);
    }

    public void ExecuteInteractWithTarget() {
        BroadCast(IpcMessage.Create(IpcMessageType.ExecuteInteractWithTarget).Serialize(), includeSelf: true);
    }

    public void ExecuteTargetClear() {
        BroadCast(IpcMessage.Create(IpcMessageType.ExecuteTargetClear).Serialize(), includeSelf: true);
    }
}
