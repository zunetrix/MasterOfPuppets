using System;

using Dalamud.Interface.ImGuiNotification;

using MasterOfPuppets.Ipc;

namespace MasterOfPuppets;

/// <summary>
/// Saves the configuration and sends it to the other clients. A change made to <see cref="Configuration"/>
/// that the other clients must see goes through <see cref="Save"/>; a local-only change calls
/// <see cref="Configuration.Save"/>.
/// </summary>
[AutoConstruct]
internal sealed partial class ConfigSync {
    private readonly Configuration _config;
    private readonly IpcProvider _ipcProvider;

    /// <summary>
    /// Saves in the background and broadcasts the configuration. Both are coalesced: a slider can call this
    /// every frame, and the last values are what gets written and sent.
    /// </summary>
    public void Save() {
        _config.Save();
        _ipcProvider.BroadcastConfiguration();
    }

    /// <summary>Saves and sends the configuration to the other clients right away, even with Sync Clients off.</summary>
    public void SyncNow() {
        _config.Save();
        _ipcProvider.SyncConfigurationNow();
        DalamudApi.ShowNotification("Configuration synced to the other clients", NotificationType.Info, 5000);
    }

    /// <summary>Replaces the configuration with the file on disk and sends it to the other clients.</summary>
    public void ReloadFromDisk() {
        try {
            var configFile = DalamudApi.PluginInterface.ConfigFile;
            if (!configFile.Exists) return;

            var json = JsonFile.ReadAllTextShared(configFile.FullName);
            _config.UpdateFromJson(json);
            Save();
            DalamudApi.ShowNotification("Configuration reloaded from disk and synced", NotificationType.Success, 5000);
        } catch (Exception ex) {
            DalamudApi.PluginLog.Error(ex, "Failed to reload configuration from disk");
            DalamudApi.ShowNotification($"Failed to reload configuration: {ex.Message}", NotificationType.Error, 5000);
        }
    }
}
