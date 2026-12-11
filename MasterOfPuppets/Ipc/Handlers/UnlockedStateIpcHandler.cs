namespace MasterOfPuppets.Ipc;

/// <summary>Applies the unlocked state messages: answers requests and records the peers' answers.</summary>
internal sealed class UnlockedStateIpcHandler : IIpcHandler {
    private readonly IpcProvider _ipc;

    public UnlockedStateIpcHandler(IpcProvider ipc) {
        _ipc = ipc;
    }

    /// <summary>Data: target content id (0 = everyone); StringData[0] "refresh": read the state again first.</summary>
    [IpcHandle(IpcMessageType.RequestUnlockedState)]
    private void HandleRequestUnlockedState(IpcMessage message) {
        var target = message.Data is { Length: >= sizeof(ulong) } ? message.DataStruct<ulong>() : 0UL;
        var refresh = message.StringData is { Length: > 0 } && message.StringData[0] == "refresh";
        // game data is read on the framework thread
        DalamudApi.Framework.RunOnFrameworkThread(() => _ipc.AnswerUnlockedStateRequest(target, refresh));
    }

    [IpcHandle(IpcMessageType.UnlockedState)]
    private void HandleUnlockedState(IpcMessage message) {
        if (message.Data is not { Length: > 0 }) return;
        var payload = message.Data.ProtoDeserialize<IpcProvider.UnlockedStatePayload>();
        DalamudApi.Framework.RunOnFrameworkThread(() => _ipc.RecordUnlockedState(payload));
    }
}
