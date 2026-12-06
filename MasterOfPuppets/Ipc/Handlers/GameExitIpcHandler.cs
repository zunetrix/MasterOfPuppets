namespace MasterOfPuppets.Ipc;

/// <summary>Applies the logout and shutdown messages.</summary>
internal sealed class GameExitIpcHandler : IIpcHandler {
    [IpcHandle(IpcMessageType.ExecuteLogout)]
    private void HandleExecuteLogout(IpcMessage message) {
        GameExitManager.Logout();
    }

    [IpcHandle(IpcMessageType.ExecuteShutdown)]
    private void HandleExecuteShutdown(IpcMessage message) {
        GameExitManager.Shutdown();
    }
}
