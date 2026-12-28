using MasterOfPuppets.Movement;

namespace MasterOfPuppets.Ipc;

/// <summary>Applies the movement messages.</summary>
[AutoConstruct]
internal sealed partial class MovementIpcHandler : IIpcHandler {
    private readonly MovementManager _movementManager;
    private readonly MovementControl _movementControl;

    [IpcHandle(IpcMessageType.ExecuteMoveToMyTarget)]
    private void HandleExecuteMoveToMyTarget(IpcMessage message) {
        var stopInRange = message.StringData is [var option, ..] && InteractionRange.IsRangeOption(option);
        _movementManager.MoveTo(message.DataStruct<ulong>(), stopInRange);
    }

    [IpcHandle(IpcMessageType.ExecuteStackOnMe)]
    private void HandleExecuteStackOnMe(IpcMessage message) {
        _movementManager.MoveTo(message.DataStruct<ulong>());
    }

    [IpcHandle(IpcMessageType.ExecuteToggleWalking)]
    private void HandleExecuteToggleWalking(IpcMessage message) {
        MovementManager.ToggleWalking();
    }

    [IpcHandle(IpcMessageType.StopMovement)]
    private void HandleStopMovement(IpcMessage message) {
        _movementControl.StopAllLocal();
    }
}
