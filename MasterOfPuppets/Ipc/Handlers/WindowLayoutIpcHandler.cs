namespace MasterOfPuppets.Ipc;

/// <summary>Applies the window layout messages.</summary>
[AutoConstruct]
internal sealed partial class WindowLayoutIpcHandler : IIpcHandler {
    private readonly GameWindowManager _gameWindow;
    private readonly IpcProvider _ipc;

    [IpcHandle(IpcMessageType.ApplyWindowPlacements)]
    private void HandleApplyWindowPlacements(IpcMessage message) {
        if (message.StringData == null) return;
        foreach (var entry in message.StringData) {
            if (!WindowPlacement.TryParse(entry, out var p) || p.InstanceId != IpcMessage.LocalInstanceId) continue;
            _gameWindow.MoveAndResizeWindow(p.X, p.Y, p.Width, p.Height);
            DalamudApi.PluginLog.Debug($"[WindowLayout] Applied placement X={p.X} Y={p.Y} W={p.Width} H={p.Height}");
            return;
        }
    }

    [IpcHandle(IpcMessageType.RequestWindowInfo)]
    private void HandleRequestWindowInfo(IpcMessage _) {
        DalamudApi.PluginLog.Debug("[WindowLayout] Received RequestWindowInfo, querying HWND...");

        if (!_gameWindow.GetWindowVisualBounds(out var rect)) {
            DalamudApi.PluginLog.Error("[WindowLayout] GetWindowRect failed.");
            return;
        }

        var cid = DalamudApi.PlayerState.ContentId;
        var payload = new WindowInfoPayload {
            Cid = cid,
            X = rect.Left,
            Y = rect.Top,
            Width = rect.Width,
            Height = rect.Height,
        };
        DalamudApi.PluginLog.Debug($"[WindowLayout] Sending WindowInfo for {cid}: X={payload.X} Y={payload.Y} W={payload.Width} H={payload.Height}");
        _ipc.BroadCast(IpcMessage.Create(IpcMessageType.WindowInfo, payload).Serialize(), includeSelf: true);
    }

    [IpcHandle(IpcMessageType.WindowInfo)]
    private void HandleWindowInfo(IpcMessage message) {
        if (message.Data == null || message.Data.Length == 0) return;
        var payload = message.DataStruct<WindowInfoPayload>();
        DalamudApi.PluginLog.Debug($"[WindowLayout] Received WindowInfo for {payload.Cid}");
        _ipc.RecordWindowInfo(payload);
    }
}
