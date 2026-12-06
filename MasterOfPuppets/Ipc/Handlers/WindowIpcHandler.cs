namespace MasterOfPuppets.Ipc;

/// <summary>Applies the game window messages.</summary>
[AutoConstruct]
internal sealed partial class WindowIpcHandler : IIpcHandler {
    private readonly GameWindowManager _gameWindow;

    [IpcHandle(IpcMessageType.SetWindowTitle)]
    private void HandleSetWindowTitle(IpcMessage message) {
        var enabled = message.DataStruct<bool>();
        _gameWindow.SetCharacterNameWindowsTitle(enabled);
    }

    [IpcHandle(IpcMessageType.SetWindowResize)]
    private void HandleSetWindowResize(IpcMessage message) {
        var enabled = message.DataStruct<bool>();
        if (enabled) {
            _gameWindow.RemoveSizeRestrictions();
        } else {
            _gameWindow.RestoreSizeRestrictions();
        }
    }
}
