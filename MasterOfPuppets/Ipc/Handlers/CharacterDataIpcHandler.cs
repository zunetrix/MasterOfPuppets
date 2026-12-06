using System;

namespace MasterOfPuppets.Ipc;

/// <summary>Applies the character data messages: answers requests and records the peers' heartbeats.</summary>
internal sealed class CharacterDataIpcHandler : IIpcHandler {
    private readonly IpcProvider _ipc;

    public CharacterDataIpcHandler(IpcProvider ipc) {
        _ipc = ipc;
    }

    [IpcHandle(IpcMessageType.RequestCharacterData)]
    private void HandleRequestCharacterData(IpcMessage message) {
        DalamudApi.Framework.RunOnFrameworkThread(() => _ipc.BroadcastCharacterData(IpcMessageType.CharacterData));
    }

    [IpcHandle(IpcMessageType.CharacterData)]
    private void HandleCharacterData(IpcMessage message) {
        _ipc.PeerCharacterData[message.BroadcasterId] = IpcProvider.ParseCharacterInfo(message) with { LastSeen = DateTime.UtcNow };
    }

    [IpcHandle(IpcMessageType.PeerDisconnected)]
    private void HandlePeerDisconnected(IpcMessage message) {
        _ipc.PeerCharacterData.TryRemove((long)message.DataStruct<ulong>(), out _);
    }
}
