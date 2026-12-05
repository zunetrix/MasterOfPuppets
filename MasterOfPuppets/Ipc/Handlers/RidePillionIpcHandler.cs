namespace MasterOfPuppets.Ipc;

/// <summary>Applies the ride pillion message.</summary>
internal sealed class RidePillionIpcHandler : IIpcHandler {
    private readonly Plugin _plugin;

    public RidePillionIpcHandler(Plugin plugin) {
        _plugin = plugin;
    }

    [IpcHandle(IpcMessageType.RidePillion)]
    private void HandleExecuteRidePillion(IpcMessage message) {
        DalamudApi.Framework.RunOnTick(() => {
            _plugin.MacroHandler.EnqueueMacroActions("#mop-inline-macro", actions: ["/mopwait 3", "/ridepillion <2>"], delayBetweenActions: 0);
        });
    }
}
