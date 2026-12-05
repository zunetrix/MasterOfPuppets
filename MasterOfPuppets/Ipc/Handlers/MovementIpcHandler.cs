using MasterOfPuppets.Movement;

namespace MasterOfPuppets.Ipc;

/// <summary>Applies the movement messages.</summary>
internal sealed class MovementIpcHandler : IIpcHandler {
    private readonly Plugin _plugin;

    public MovementIpcHandler(Plugin plugin) {
        _plugin = plugin;
    }

    [IpcHandle(IpcMessageType.ExecuteMoveToMyTarget)]
    private void HandleExecuteMoveToMyTarget(IpcMessage message) {
        _plugin.MovementManager.MoveTo(message.DataStruct<ulong>());
    }

    [IpcHandle(IpcMessageType.ExecuteStackOnMe)]
    private void HandleExecuteStackOnMe(IpcMessage message) {
        _plugin.MovementManager.MoveTo(message.DataStruct<ulong>());
    }

    [IpcHandle(IpcMessageType.ExecuteToggleWalking)]
    private void HandleExecuteToggleWalking(IpcMessage message) {
        MovementManager.ToggleWalking();
    }

    [IpcHandle(IpcMessageType.StopMovement)]
    private void HandleStopMovement(IpcMessage message) {
        _plugin.StopAllMovementLocal();
    }
}
