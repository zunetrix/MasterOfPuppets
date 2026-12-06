namespace MasterOfPuppets.Ipc;

/// <summary>Applies the text command message.</summary>
internal sealed class TextCommandIpcHandler : IIpcHandler {
    [IpcHandle(IpcMessageType.ExecuteTextCommand)]
    private void HandleExecuteTextCommand(IpcMessage message) {
        Chat.SendMessage(message.StringData[0]);
    }
}
