using System;
namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    public void EnableKeyboardBroadcast() => SetKeyboardBroadcast(true);
    public void DisableKeyboardBroadcast() => SetKeyboardBroadcast(false);

    /// <summary>
    /// Toggles keyboard capture on this client and notifies peers to start/stop receiving.
    /// When capturing: master polls keys and broadcasts each transition via <see cref="KeyboardInput"/>.
    /// When peers receive <see cref="IpcMessageType.KeyboardBroadcastToggle"/>, they enable/disable
    /// forwarding keys to their own FFXIV window.
    /// </summary>
    public void ToggleKeyboardBroadcast() => SetKeyboardBroadcast(!Plugin.KeyboardBroadcastManager.IsCapturing);

    private void SetKeyboardBroadcast(bool enable) {
        if (enable) {
            Plugin.KeyboardBroadcastManager.StartCapture();
            DalamudApi.ChatGui.Print("", "MOP: Key Broadcast ON", Style.Colors.SeGreen);
        } else {
            Plugin.KeyboardBroadcastManager.StopCapture();
            DalamudApi.ChatGui.Print("", "MOP: Key Broadcast OFF", Style.Colors.SeRed);
        }

        Plugin.ServerBarProvider.Update();

        var payload = new byte[] { enable ? (byte)1 : (byte)0 };
        BroadCast(IpcMessage.Create(IpcMessageType.KeyboardBroadcastToggle, payload).Serialize());
    }

    /// <summary>Sends a single key-down or key-up event to all peers.</summary>
    public void BroadcastKeyInput(uint msg, uint vkCode, uint scanCode, uint flags) {
        var bytes = new byte[16];
        BitConverter.TryWriteBytes(bytes.AsSpan(0), msg);
        BitConverter.TryWriteBytes(bytes.AsSpan(4), vkCode);
        BitConverter.TryWriteBytes(bytes.AsSpan(8), scanCode);
        BitConverter.TryWriteBytes(bytes.AsSpan(12), flags);
        BroadCast(IpcMessage.Create(IpcMessageType.KeyboardInput, bytes).Serialize());
    }
}
