namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    public void ExecuteActionCommand(uint actionId) {
        BroadCast(IpcMessage.Create(IpcMessageType.ExecuteActionCommand, actionId).Serialize(), includeSelf: true);
    }

    public void ExecuteGeneralActionCommand(uint actionId) {
        BroadCast(IpcMessage.Create(IpcMessageType.ExecuteGeneralActionCommand, actionId).Serialize(), includeSelf: true);
    }

    public void ExecuteItemCommand(uint itemId) {
        BroadCast(IpcMessage.Create(IpcMessageType.ExecuteItemCommand, itemId).Serialize(), includeSelf: true);
    }

    public void ExecuteUnequipGlasses() {
        BroadCast(IpcMessage.Create(IpcMessageType.ExecuteUnequipGlasses).Serialize(), includeSelf: true);
    }
}
