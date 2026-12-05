namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    public void ExecuteLogout(bool includeSelf = false) {
        BroadCast(IpcMessage.Create(IpcMessageType.ExecuteLogout).Serialize(), includeSelf);
    }

    public void ExecuteShutdown(bool includeSelf = false) {
        BroadCast(IpcMessage.Create(IpcMessageType.ExecuteShutdown).Serialize(), includeSelf);
    }
}
