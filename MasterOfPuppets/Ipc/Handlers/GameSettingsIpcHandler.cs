using System;
using System.Linq;

namespace MasterOfPuppets.Ipc;

/// <summary>Applies the game settings messages.</summary>
[AutoConstruct]
internal sealed partial class GameSettingsIpcHandler : IIpcHandler {
    private readonly Configuration _config;

    [IpcHandle(IpcMessageType.SetGameSettingsObjectQuantity)]
    private void HandleSetGameSettingsObjectQuantity(IpcMessage message) {
        var displayObjectLimitType = message.DataStruct<SettingsDisplayObjectLimitType>();
        if (!Enum.IsDefined(typeof(SettingsDisplayObjectLimitType), displayObjectLimitType)) {
            DalamudApi.PluginLog.Warning($"Invalid object quantity value: {displayObjectLimitType}");
            return;
        }
        GameSettingsManager.SetDisplayObjectLimit(displayObjectLimitType);
    }

    [IpcHandle(IpcMessageType.SetGameSettingsAlwaysInput)]
    private void HandleSetGameSettingsAlwaysInput(IpcMessage message) {
        var enabled = message.DataStruct<uint>();
        GameSettingsManager.SetAlwaysInput(enabled);
    }

    [IpcHandle(IpcMessageType.ApplyGameSettingsProfile)]
    private void HandleApplyGameSettingsProfile(IpcMessage message) {
        var profileName = message.StringData?.FirstOrDefault() ?? string.Empty;
        var profile = _config.GameSettingsProfiles.FirstOrDefault(p => string.Equals(p.Name, profileName, StringComparison.OrdinalIgnoreCase));
        if (profile != null) {
            GameSettingsManager.ApplyProfile(profile, _config.GameSettingsProfileKeys);
        } else {
            DalamudApi.PluginLog.Warning($"Could not find Game Settings Profile to apply: {profileName}");
        }
    }
}
