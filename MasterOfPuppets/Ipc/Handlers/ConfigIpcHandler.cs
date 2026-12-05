namespace MasterOfPuppets.Ipc;

/// <summary>Applies the configuration messages: the synced config and the custom commands.</summary>
internal sealed class ConfigIpcHandler : IIpcHandler {
    private readonly Plugin _plugin;

    public ConfigIpcHandler(Plugin plugin) {
        _plugin = plugin;
    }

    [IpcHandle(IpcMessageType.SyncConfiguration)]
    private void HandleSyncConfiguration(IpcMessage message) {
        var configString = message.StringData[0];
        bool saveConfigAfterSync = bool.TryParse(message.StringData[1], out var parsed) && parsed;
        _plugin.Config.UpdateFromJson(configString);
        _plugin.GameVfxManager?.RefreshBlockList(); // may arrive before the manager is created
        if (!AutoLoginPlanner.HasEnabledCandidates(_plugin.Config.Characters))
            _plugin.AutoLoginManager.Stop();

        if (saveConfigAfterSync)
            _plugin.Config.Save();
    }

    [IpcHandle(IpcMessageType.RefreshCommands)]
    private void HandleRefreshCommands(IpcMessage message) {
        _plugin.PluginCommandManager.RefreshCustomCommands();
    }
}
