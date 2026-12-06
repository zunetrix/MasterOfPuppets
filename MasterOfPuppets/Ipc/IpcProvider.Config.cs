namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    /// <summary>Sends the whole configuration to the other clients. Use <see cref="ConfigSync.Save"/>, which also saves it.</summary>
    public void BroadcastConfiguration() {
        var message = IpcMessage.Create(IpcMessageType.SyncConfiguration, Plugin.Config.JsonSerialize(), Plugin.Config.SaveConfigAfterSync.ToString()).Serialize();
        BroadCast(message, includeSelf: false);
    }

    public void RefreshCommands() {
        BroadCast(IpcMessage.Create(IpcMessageType.RefreshCommands).Serialize(), includeSelf: true);
    }
}
