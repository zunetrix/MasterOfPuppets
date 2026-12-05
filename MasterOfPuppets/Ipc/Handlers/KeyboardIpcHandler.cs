using System;
using System.Linq;

namespace MasterOfPuppets.Ipc;

/// <summary>Applies the keyboard broadcast messages.</summary>
internal sealed class KeyboardIpcHandler : IIpcHandler {
    private readonly Plugin _plugin;

    public KeyboardIpcHandler(Plugin plugin) {
        _plugin = plugin;
    }

    [IpcHandle(IpcMessageType.KeyboardBroadcastToggle)]
    private void HandleKeyboardBroadcastToggle(IpcMessage message) {
        bool enable = message.Data.Length > 0 && message.Data[0] != 0;

        // If this client is currently broadcasting (master), never switch to receiving mode.
        if (_plugin.KeyboardBroadcastManager.IsCapturing) return;

        if (enable) {
            if (!_plugin.Config.KeyboardBroadcastEnabled) {
                DalamudApi.PluginLog.Information("[KeyboardBroadcast] ignored (disabled in settings)");
                return;
            }
            var playerCid = DalamudApi.PlayerState.ContentId;
            var character = _plugin.Config.Characters.FirstOrDefault(c => c.Cid == playerCid);
            if (character != null && !character.KeyboardBroadcastEnabled) {
                DalamudApi.PluginLog.Information("[KeyboardBroadcast] ignored (disabled for current character)");
                return;
            }
        }

        _plugin.KeyboardBroadcastManager.IsReceiving = enable;
        DalamudApi.PluginLog.Information($"[KeyboardBroadcast] {(enable ? "enabled" : "disabled")} (peer request)");
    }

    [IpcHandle(IpcMessageType.KeyboardInput)]
    private void HandleKeyboardInput(IpcMessage message) {
        // Master should never receive its own broadcasts (defence-in-depth).
        if (_plugin.KeyboardBroadcastManager.IsCapturing) return;
        if (message.Data.Length < 16) return;
        uint msg_ = BitConverter.ToUInt32(message.Data, 0);
        uint vkCode = BitConverter.ToUInt32(message.Data, 4);
        uint scanCode = BitConverter.ToUInt32(message.Data, 8);
        uint flags = BitConverter.ToUInt32(message.Data, 12);
        _plugin.KeyboardBroadcastManager.ForwardKey(msg_, vkCode, scanCode, flags);
    }
}
