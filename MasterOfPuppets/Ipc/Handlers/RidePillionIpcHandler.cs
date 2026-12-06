namespace MasterOfPuppets.Ipc;

/// <summary>Applies the ride pillion message.</summary>
[AutoConstruct]
internal sealed partial class RidePillionIpcHandler : IIpcHandler {
    private readonly MacroHandler _macroHandler;

    [IpcHandle(IpcMessageType.RidePillion)]
    private void HandleExecuteRidePillion(IpcMessage message) {
        DalamudApi.Framework.RunOnTick(() => {
            _macroHandler.EnqueueMacroActions("#mop-inline-macro", actions: ["/mopwait 3", "/ridepillion <2>"], delayBetweenActions: 0);
        });
    }
}
