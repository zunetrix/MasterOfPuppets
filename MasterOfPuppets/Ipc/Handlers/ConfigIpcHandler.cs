namespace MasterOfPuppets.Ipc;

/// <summary>Applies the configuration messages: the synced config and the custom commands.</summary>
[AutoConstruct]
internal sealed partial class ConfigIpcHandler : IIpcHandler {
    private readonly Configuration _config;
    private readonly GameVfxManager _vfx;
    private readonly AutoLoginManager _autoLogin;
    private readonly PluginCommandManager _commands;

    [IpcHandle(IpcMessageType.SyncConfiguration)]
    private void HandleSyncConfiguration(IpcMessage message) {
        var configString = message.StringData[0];
        bool saveConfigAfterSync = bool.TryParse(message.StringData[1], out var parsed) && parsed;
        _config.UpdateFromJson(configString);
        _vfx.RefreshBlockList();
        if (!AutoLoginPlanner.HasEnabledCandidates(_config.Characters))
            _autoLogin.Stop();

        if (saveConfigAfterSync)
            _config.Save();
    }

    [IpcHandle(IpcMessageType.RefreshCommands)]
    private void HandleRefreshCommands(IpcMessage message) {
        _commands.RefreshCustomCommands();
    }
}
