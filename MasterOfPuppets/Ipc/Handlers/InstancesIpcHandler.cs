namespace MasterOfPuppets.Ipc;

/// <summary>Applies the instance discovery messages.</summary>
internal sealed class InstancesIpcHandler : IIpcHandler {
    private readonly IpcProvider _ipc;

    public InstancesIpcHandler(IpcProvider ipc) {
        _ipc = ipc;
    }

    [IpcHandle(IpcMessageType.RequestInstanceInfo)]
    private void HandleRequestInstanceInfo(IpcMessage _) {
        DalamudApi.Framework.RunOnFrameworkThread(_ipc.SendInstanceInfo);
    }

    [IpcHandle(IpcMessageType.InstanceInfo)]
    private void HandleInstanceInfo(IpcMessage message) {
        if (string.IsNullOrEmpty(message.InstanceId) || message.Data == null || message.Data.Length == 0) return;
        var payload = message.DataStruct<IpcProvider.InstanceInfoPayload>();
        _ipc.RecordInstanceInfo(new ClientInstanceInfo(message.InstanceId, payload.ContentId, payload.ProcessStartTicks));
    }
}
