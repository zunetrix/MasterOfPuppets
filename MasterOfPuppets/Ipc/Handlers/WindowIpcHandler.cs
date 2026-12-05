namespace MasterOfPuppets.Ipc;

/// <summary>Applies the game window messages.</summary>
internal sealed class WindowIpcHandler : IIpcHandler {
    private readonly Plugin _plugin;

    public WindowIpcHandler(Plugin plugin) {
        _plugin = plugin;
    }

    [IpcHandle(IpcMessageType.SetWindowTitle)]
    private void HandleSetWindowTitle(IpcMessage message) {
        var enabled = message.DataStruct<bool>();
        _plugin.GameWindowManager.SetCharacterNameWindowsTitle(enabled);
    }

    [IpcHandle(IpcMessageType.SetWindowResize)]
    private void HandleSetWindowResize(IpcMessage message) {
        var enabled = message.DataStruct<bool>();
        if (enabled) {
            _plugin.GameWindowManager.RemoveSizeRestrictions();
        } else {
            _plugin.GameWindowManager.RestoreSizeRestrictions();
        }
    }
}
