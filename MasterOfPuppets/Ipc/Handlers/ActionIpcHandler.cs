namespace MasterOfPuppets.Ipc;

/// <summary>Applies the action messages: actions, general actions, items and unequipping glasses.</summary>
internal sealed class ActionIpcHandler : IIpcHandler {
    [IpcHandle(IpcMessageType.ExecuteActionCommand)]
    private void HandleExecuteActionCommand(IpcMessage message) {
        GameActionManager.UseAction(message.DataStruct<uint>());
    }

    [IpcHandle(IpcMessageType.ExecuteGeneralActionCommand)]
    private void HandleExecuteGeneralActionCommand(IpcMessage message) {
        GameActionManager.UseGeneralAction(message.DataStruct<uint>());
    }

    [IpcHandle(IpcMessageType.ExecuteItemCommand)]
    private void HandleExecuteItemCommand(IpcMessage message) {
        GameActionManager.UseItem(message.DataStruct<uint>());
    }

    [IpcHandle(IpcMessageType.ExecuteUnequipGlasses)]
    private void HandleExecuteUnequipGlasses(IpcMessage message) {
        GameActionManager.UnequipGlasses();
    }
}
