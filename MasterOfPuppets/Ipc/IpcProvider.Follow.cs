namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    public void Follow(uint entityId) {
        BroadCast(IpcMessage.Create(IpcMessageType.StartFollow, entityId).Serialize(), includeSelf: false);
    }

    public void StopFollow() {
        BroadCast(IpcMessage.Create(IpcMessageType.StopFollow).Serialize(), includeSelf: false);
    }
}





