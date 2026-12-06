namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    public void SetGameSettingsObjectQuantity(SettingsDisplayObjectLimitType displayObjectLimitType) {
        BroadCast(IpcMessage.Create(IpcMessageType.SetGameSettingsObjectQuantity, displayObjectLimitType).Serialize(), includeSelf: true);
    }

    public void SetGameSettingsAlwaysInput(uint enabled) {
        BroadCast(IpcMessage.Create(IpcMessageType.SetGameSettingsAlwaysInput, enabled).Serialize(), includeSelf: true);
    }

    public void BroadcastApplyGameSettingsProfile(string profileName) {
        BroadCast(IpcMessage.Create(IpcMessageType.ApplyGameSettingsProfile, profileName).Serialize(), includeSelf: true);
    }
}
