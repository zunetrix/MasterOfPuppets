namespace MasterOfPuppets.Ipc;

/// <summary>Applies the target messages.</summary>
internal sealed class TargetIpcHandler : IIpcHandler {
    [IpcHandle(IpcMessageType.ExecuteTargetMyTarget)]
    private void HandleExecuteTargetMyTarget(IpcMessage message) {
        GameTargetManager.TargetObject(message.DataStruct<ulong>());
    }

    [IpcHandle(IpcMessageType.ExecuteInteractWithMyTarget)]
    private void HandleExecuteInteractWithMyTarget(IpcMessage message) {
        GameTargetManager.InteractWithMyTarget(message.DataStruct<ulong>());
    }

    [IpcHandle(IpcMessageType.ExecuteInteractWithTarget)]
    private void HandleExecuteInteractWithTarget(IpcMessage message) {
        GameTargetManager.InteractWithTarget();
    }

    [IpcHandle(IpcMessageType.ExecuteTargetClear)]
    private void HandleExecuteTargetClear(IpcMessage message) {
        GameTargetManager.TargetClear();
    }
}
