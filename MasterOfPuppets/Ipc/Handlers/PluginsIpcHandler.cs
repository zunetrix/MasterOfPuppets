using System;
using System.Linq;

namespace MasterOfPuppets.Ipc;

/// <summary>Applies the plugin command messages.</summary>
internal sealed class PluginsIpcHandler : IIpcHandler {
    [IpcHandle(IpcMessageType.ExecutePluginCommandStaggered)]
    private void HandleExecutePluginCommandStaggered(IpcMessage message) {
        var command = message.StringData[0];
        var order = message.StringData.Skip(1).ToList();
        var delayMs = message.DataStruct<int>();

        // clients not in the order (e.g. not logged in yet) run after every known client
        var slot = order.IndexOf(DalamudApi.PlayerState.ContentId.ToString());
        if (slot < 0) slot = order.Count;

        DalamudApi.Framework.RunOnTick(
            () => DalamudApi.CommandManager.ProcessCommand(command),
            TimeSpan.FromMilliseconds((long)slot * delayMs));
    }
}
