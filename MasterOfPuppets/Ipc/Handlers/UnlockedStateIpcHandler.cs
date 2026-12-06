using System;

namespace MasterOfPuppets.Ipc;

/// <summary>Applies the unlocked state messages: answers requests and merges the peers' answers.</summary>
internal sealed class UnlockedStateIpcHandler : IIpcHandler {
    private readonly IpcProvider _ipc;

    public UnlockedStateIpcHandler(IpcProvider ipc) {
        _ipc = ipc;
    }

    [IpcHandle(IpcMessageType.RequestEmoteList)]
    private void HandleRequestEmoteList(IpcMessage message) {
        // Must access game data on the framework thread
        DalamudApi.Framework.RunOnFrameworkThread(_ipc.BroadcastMyEmoteList);
    }

    [IpcHandle(IpcMessageType.EmoteList)]
    private void HandleEmoteList(IpcMessage message) {
        var ids = new uint[message.Data.Length / sizeof(uint)];
        Buffer.BlockCopy(message.Data, 0, ids, 0, message.Data.Length);
        _ipc.PeerEmoteLists[message.BroadcasterId] = [.. ids];
    }

    [IpcHandle(IpcMessageType.RequestUnlockedState)]
    private void HandleRequestUnlockedState(IpcMessage message) {
        DalamudApi.Framework.RunOnFrameworkThread(_ipc.BroadcastMyUnlockedState);
    }

    [IpcHandle(IpcMessageType.UnlockedState)]
    private void HandleUnlockedState(IpcMessage message) {
        if (message.StringData == null || message.StringData.Length == 0 || string.IsNullOrWhiteSpace(message.StringData[0]))
            return;

        var incoming = message.StringData[0].JsonDeserialize<IpcProvider.UnlockedStatePayload>();
        if (incoming == null)
            return;

        _ipc.MergeUnlockedState(incoming);
    }
}
