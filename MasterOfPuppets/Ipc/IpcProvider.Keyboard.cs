using System;
namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    /// <summary>Tells the peers to start or stop receiving keys. Use <see cref="KeyboardBroadcastManager.ToggleBroadcast"/>.</summary>
    public void BroadcastKeyboardToggle(bool enable) {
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
