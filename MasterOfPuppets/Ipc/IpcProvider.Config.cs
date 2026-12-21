using System;

namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    // The configuration is sent once the changes stop for ConfigDebounceMs (a slider sends every frame while it
    // is dragged), or at most ConfigMaxDelayMs after the first change. It is serialized when it is sent, so the
    // peers always get the latest values.
    private const int ConfigDebounceMs = 250;
    private const int ConfigMaxDelayMs = 1000;

    private readonly object _configBroadcastLock = new();
    // Environment.TickCount64 of the first and the last change not sent yet; 0 = nothing pending
    private long _configPendingSince;
    private long _configLastChange;

    /// <summary>
    /// Sends the whole configuration to the other clients, debounced (see <see cref="ConfigDebounceMs"/>).
    /// Any other message sent before then sends the configuration first, so the peers see the messages in
    /// the order they were sent. Use <see cref="ConfigSync.Save"/>, which also saves it.
    /// </summary>
    public void BroadcastConfiguration() {
        var now = Environment.TickCount64;
        lock (_configBroadcastLock) {
            if (_configPendingSince == 0) _configPendingSince = now;
            _configLastChange = now;
        }
    }

    /// <summary>
    /// Sends the whole configuration to the other clients now, with or without Sync Clients: the sync button of
    /// Settings > General is an explicit request. A pending debounced broadcast is replaced by this one.
    /// </summary>
    public void SyncConfigurationNow() {
        lock (_configBroadcastLock) {
            _configPendingSince = 0;
        }

        var message = IpcMessage.Create(IpcMessageType.SyncConfiguration, _config.JsonSerialize(), _config.SaveConfigAfterSync.ToString()).Serialize();
        _bus.Broadcast(message, includeSelf: false);
    }

    /// <summary>
    /// The "don't show the changelog again" choice. Every client on this PC shares the config file, so all of them take it,
    /// with or without Sync Clients: a client that kept the old value would write it back on its next save.
    /// </summary>
    public void SyncChangelogSeen(string version) {
        FlushConfigurationBroadcast();
        _bus.Broadcast(IpcMessage.Create(IpcMessageType.ChangelogSeen, version).Serialize(), includeSelf: false);
    }

    public void RefreshCommands() {
        BroadCast(IpcMessage.Create(IpcMessageType.RefreshCommands).Serialize(), includeSelf: true);
    }

    /// <summary>Called every frame: sends the configuration once the debounce delay has passed.</summary>
    private void TickConfigurationBroadcast() {
        var now = Environment.TickCount64;
        lock (_configBroadcastLock) {
            if (_configPendingSince == 0) return;
            if (now - _configLastChange < ConfigDebounceMs && now - _configPendingSince < ConfigMaxDelayMs) return;
        }

        FlushConfigurationBroadcast();
    }

    /// <summary>Sends the configuration now if a change is pending.</summary>
    /// <param name="immediate">Publishes synchronously, for the unload (the queue worker is about to stop).</param>
    private void FlushConfigurationBroadcast(bool immediate = false) {
        lock (_configBroadcastLock) {
            if (_configPendingSince == 0) return;
            _configPendingSince = 0;
        }

        if (!_config.SyncClients) return;
        var message = IpcMessage.Create(IpcMessageType.SyncConfiguration, _config.JsonSerialize(), _config.SaveConfigAfterSync.ToString()).Serialize();
        if (immediate)
            _bus.PublishNow(message, TimeSpan.FromMilliseconds(500));
        else
            _bus.Broadcast(message, includeSelf: false);
    }
}
