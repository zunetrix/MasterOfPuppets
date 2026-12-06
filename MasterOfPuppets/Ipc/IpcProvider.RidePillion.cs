namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    public void ExecuteRidePillion() {
        if (_config.PreferredMultiRiderMountId == 0) return;
        var action = MountHelper.GetExecutableAction(_config.PreferredMultiRiderMountId);
        Chat.SendMessage(action.TextCommand);

        BroadCast(IpcMessage.Create(IpcMessageType.RidePillion).Serialize(), includeSelf: false);
    }
}





