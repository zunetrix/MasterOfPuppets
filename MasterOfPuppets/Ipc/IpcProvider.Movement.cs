namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    /// <param name="stopInRange">Stop in interaction range of the target instead of at its position.</param>
    public void ExecuteMoveToMyTarget(bool stopInRange = false) {
        if (DalamudApi.ObjectTable.LocalPlayer == null) return;
        var targetObjectId = DalamudApi.ObjectTable.LocalPlayer.TargetObjectId;
        if (targetObjectId == 0) return;
        string[] options = stopInRange ? [InteractionRange.RangeOption] : [];
        BroadCast(IpcMessage.Create(IpcMessageType.ExecuteMoveToMyTarget, targetObjectId, options).Serialize(), includeSelf: false);
    }

    public void ExecuteStackOnMe() {
        if (DalamudApi.ObjectTable.LocalPlayer == null) return;
        var targetObjectId = DalamudApi.ObjectTable.LocalPlayer.GameObjectId;
        BroadCast(IpcMessage.Create(IpcMessageType.ExecuteStackOnMe, targetObjectId).Serialize(), includeSelf: false);
    }

    public void ExecuteToggleWalking() {
        BroadCast(IpcMessage.Create(IpcMessageType.ExecuteToggleWalking).Serialize(), includeSelf: true);
    }

    /// <summary>Tells the other clients to stop moving. Use <see cref="Movement.MovementControl.StopAll"/>.</summary>
    public void BroadcastStopMovement() {
        BroadCast(IpcMessage.Create(IpcMessageType.StopMovement).Serialize(), includeSelf: false);
    }
}
