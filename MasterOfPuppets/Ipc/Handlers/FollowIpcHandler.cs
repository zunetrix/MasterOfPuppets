using MasterOfPuppets.Movement;

namespace MasterOfPuppets.Ipc;

/// <summary>Applies the follow messages.</summary>
internal sealed class FollowIpcHandler : IIpcHandler {
    [IpcHandle(IpcMessageType.StartFollow)]
    private void HandleFollow(IpcMessage message) {
        uint entityId = message.DataStruct<uint>();
        MovementManager.Follow(entityId);
    }

    [IpcHandle(IpcMessageType.StopFollow)]
    private void HandleStopFollow(IpcMessage message) {
        MovementManager.StopFollow();
    }
}
