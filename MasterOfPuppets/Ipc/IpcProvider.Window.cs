namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    public void SetWindowTitle(bool enabled) {
        BroadCast(IpcMessage.Create(IpcMessageType.SetWindowTitle, enabled).Serialize(), includeSelf: true);
    }

    public void SetWindowResize(bool enabled) {
        BroadCast(IpcMessage.Create(IpcMessageType.SetWindowResize, enabled).Serialize(), includeSelf: true);
    }
}
