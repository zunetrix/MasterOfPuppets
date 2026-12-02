using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {

    // Apply Layout

    /// <summary>
    /// Applies a saved layout to every running client, logged in or not.
    /// Discovers the instances, resolves which slot each one takes (CID match first, then free slots
    /// in launch order for clients without a character), and broadcasts the resulting placements.
    /// </summary>
    public void ApplyWindowLayout(string layoutName) {
        var layout = Plugin.Config.WindowLayouts
            .FirstOrDefault(l => string.Equals(l.Name, layoutName, StringComparison.OrdinalIgnoreCase));
        if (layout == null) {
            DalamudApi.PluginLog.Warning($"[WindowLayout] Layout '{layoutName}' not found.");
            return;
        }

        DiscoverInstances(instances => {
            var placements = GameWindowManager.ResolveLayoutPlacements(layout, instances, Plugin.Config.CidsGroups);
            BroadcastWindowPlacements(placements);
        });
    }

    /// <summary>
    /// Tiles every running client (logged in or not) across the work area, in launch order.
    /// </summary>
    public void ApplyAutoTiledLayout(AutoTileMode mode) {
        DiscoverInstances(instances => {
            var placements = GameWindowManager.ComputeAutoTiledPlacements(instances, mode);
            BroadcastWindowPlacements(placements);
        });
    }

    private void BroadcastWindowPlacements(IReadOnlyList<WindowPlacement> placements) {
        if (placements.Count == 0) return;
        var data = placements.Select(p => p.Serialize()).ToArray();
        BroadCast(IpcMessage.Create(IpcMessageType.ApplyWindowPlacements, data).Serialize(), includeSelf: true);
    }

    [IpcHandle(IpcMessageType.ApplyWindowPlacements)]
    private void HandleApplyWindowPlacements(IpcMessage message) {
        if (message.StringData == null) return;
        foreach (var entry in message.StringData) {
            if (!WindowPlacement.TryParse(entry, out var p) || p.InstanceId != IpcMessage.LocalInstanceId) continue;
            Plugin.GameWindowManager.MoveAndResizeWindow(p.X, p.Y, p.Width, p.Height);
            DalamudApi.PluginLog.Debug($"[WindowLayout] Applied placement X={p.X} Y={p.Y} W={p.Width} H={p.Height}");
            return;
        }
    }


    // Request Window Info (Capture From Screen)

    /// <summary>
    /// Asks all connected clients (including self) to report their current window size/position.
    /// Responses arrive via <see cref="HandleWindowInfo"/>.
    /// </summary>
    public void RequestWindowInfo() {
        DalamudApi.PluginLog.Debug("[WindowLayout] Requesting window infos...");
        BroadCast(IpcMessage.Create(IpcMessageType.RequestWindowInfo).Serialize(), includeSelf: true);
    }

    [IpcHandle(IpcMessageType.RequestWindowInfo)]
    private void HandleRequestWindowInfo(IpcMessage _) {
        DalamudApi.PluginLog.Debug("[WindowLayout] Received RequestWindowInfo, querying HWND...");

        if (!Plugin.GameWindowManager.GetWindowVisualBounds(out var rect)) {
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
        BroadCast(IpcMessage.Create(IpcMessageType.WindowInfo, payload).Serialize(), includeSelf: true);
    }

    // Pending captures waiting to be collected by the UI
    private readonly List<WindowInfoPayload> _pendingWindowInfos = new();
    private bool _collectingWindowInfos;

    /// <summary>Starts a new capture session, clearing any previous results.</summary>
    public void BeginCaptureWindowInfos() {
        lock (_pendingWindowInfos) {
            _pendingWindowInfos.Clear();
            _collectingWindowInfos = true;
        }
        RequestWindowInfo();
    }

    /// <summary>Returns all collected window info payloads and ends the session.</summary>
    public IReadOnlyList<WindowInfoPayload> EndCaptureWindowInfos() {
        lock (_pendingWindowInfos) {
            _collectingWindowInfos = false;
            return [.. _pendingWindowInfos];
        }
    }

    [IpcHandle(IpcMessageType.WindowInfo)]
    private void HandleWindowInfo(IpcMessage message) {
        if (message.Data == null || message.Data.Length == 0) return;
        var payload = message.DataStruct<WindowInfoPayload>();
        DalamudApi.PluginLog.Debug($"[WindowLayout] Received WindowInfo for {payload.Cid}");
        lock (_pendingWindowInfos) {
            if (!_collectingWindowInfos) {
                DalamudApi.PluginLog.Debug("[WindowLayout] Ignored WindowInfo (not collecting)");
                return;
            }
            // deduplicate by CID
            _pendingWindowInfos.RemoveAll(p => p.Cid == payload.Cid);
            _pendingWindowInfos.Add(payload);
        }
    }
}

/// <summary>Target window rect for one client instance. Wire format: "instanceId;x;y;w;h".</summary>
public readonly record struct WindowPlacement(string InstanceId, int X, int Y, int Width, int Height) {
    public string Serialize() =>
        string.Join(';', InstanceId,
            X.ToString(CultureInfo.InvariantCulture), Y.ToString(CultureInfo.InvariantCulture),
            Width.ToString(CultureInfo.InvariantCulture), Height.ToString(CultureInfo.InvariantCulture));

    public static bool TryParse(string? s, out WindowPlacement placement) {
        placement = default;
        var parts = s?.Split(';');
        if (parts is not { Length: 5 }) return false;
        if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var x) ||
            !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var y) ||
            !int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var w) ||
            !int.TryParse(parts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out var h))
            return false;
        placement = new WindowPlacement(parts[0], x, y, w, h);
        return true;
    }
}

[StructLayout(LayoutKind.Sequential)]
public struct WindowInfoPayload {
    public ulong Cid;
    public int X;
    public int Y;
    public int Width;
    public int Height;
}
