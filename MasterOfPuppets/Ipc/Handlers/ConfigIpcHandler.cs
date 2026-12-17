namespace MasterOfPuppets.Ipc;

/// <summary>Applies the configuration messages: the synced config, the custom commands and the changelog seen.</summary>
[AutoConstruct]
internal sealed partial class ConfigIpcHandler : IIpcHandler {
    private readonly Configuration _config;
    private readonly GameVfxManager _vfx;
    private readonly GameWeatherManager _weather;
    private readonly AutoLoginManager _autoLogin;
    private readonly PluginCommandManager _commands;
    private readonly IUiNavigator _ui;

    [IpcHandle(IpcMessageType.SyncConfiguration)]
    private void HandleSyncConfiguration(IpcMessage message) {
        var configString = message.StringData[0];
        bool saveConfigAfterSync = bool.TryParse(message.StringData[1], out var parsed) && parsed;
        _config.UpdateFromJson(configString);
        _vfx.RefreshBlockList();
        _weather.RefreshSettings();
        if (!AutoLoginPlanner.HasEnabledCandidates(_config.Characters))
            _autoLogin.Stop();

        if (saveConfigAfterSync)
            _config.Save();
    }

    [IpcHandle(IpcMessageType.ChangelogSeen)]
    private void HandleChangelogSeen(IpcMessage message) {
        // the sender saved the file; keep the value in memory so this client does not write the old one back
        _config.LastSeenChangelogVersion = message.StringData[0];
        if (!Changelog.HasUnseen(_config))
            _ui.CloseChangelog();
    }

    [IpcHandle(IpcMessageType.RefreshCommands)]
    private void HandleRefreshCommands(IpcMessage message) {
        _commands.RefreshCustomCommands();
    }
}
