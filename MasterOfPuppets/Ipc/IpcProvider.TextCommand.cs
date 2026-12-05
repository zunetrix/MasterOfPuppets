namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    public void ExecuteTextCommand(string text, bool includeSelf = true) {
        BroadCast(IpcMessage.Create(IpcMessageType.ExecuteTextCommand, text).Serialize(), includeSelf);
    }
}
