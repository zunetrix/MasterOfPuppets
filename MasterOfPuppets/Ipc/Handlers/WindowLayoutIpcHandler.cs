using System.Globalization;

using MasterOfPuppets.WindowLayouts;

namespace MasterOfPuppets.Ipc;

/// <summary>Applies the window layout messages.</summary>
[AutoConstruct]
internal sealed partial class WindowLayoutIpcHandler : IIpcHandler {
    private readonly GameWindowManager _gameWindow;
    private readonly IpcProvider _ipc;
    private readonly WindowIdentifyOverlay _identify;

    [IpcHandle(IpcMessageType.IdentifyWindows)]
    private void HandleIdentifyWindows(IpcMessage message) {
        var data = message.StringData;
        if (data == null || data.Length == 0) return;
        var duration = int.TryParse(data[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var ms) ? ms : 3000;
        var cid = DalamudApi.PlayerState.ContentId;
        var label = "-";
        for (var i = 1; i < data.Length; i++) {
            var sep = data[i].IndexOf(';');
            if (sep <= 0 || !ulong.TryParse(data[i][..sep], NumberStyles.Integer, CultureInfo.InvariantCulture, out var entryCid) || entryCid != cid)
                continue;
            label = data[i][(sep + 1)..];
            break;
        }
        var name = cid != 0 ? DalamudApi.PlayerState.CharacterName.ToString() : "Not logged in";
        _identify.Show(label, label == "-" ? $"{name} (not in this layout)" : name, duration);
    }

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
