using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

using MasterOfPuppets.WindowLayouts;

namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    // Apply Layout

    /// <summary>
    /// Applies a saved layout to every running client, logged in or not.
    /// Discovers the instances, resolves which slot each one takes (CID match first, then free slots
    /// in launch order for clients without a character), and broadcasts the resulting placements.
    /// </summary>
    /// <param name="onlyCids">Moves only the windows of these characters (a group, a slot); null = every client.</param>
    public void ApplyWindowLayout(string layoutName, IReadOnlySet<ulong>? onlyCids = null) {
        var layout = _config.WindowLayouts
            .FirstOrDefault(l => string.Equals(l.Name, layoutName, StringComparison.OrdinalIgnoreCase));
        if (layout == null) {
            DalamudApi.PluginLog.Warning($"[WindowLayout] Layout '{layoutName}' not found.");
            return;
        }

        // a layout relative to its monitor follows a resolution change
        var effective = WindowLayoutTransforms.ForMonitors(layout, ScreenMonitors.Areas());
        DiscoverInstances(instances => {
            if (onlyCids != null)
                instances = instances.Where(i => i.ContentId != 0 && onlyCids.Contains(i.ContentId)).ToList();
            var placements = GameWindowManager.ResolveLayoutPlacements(effective, instances, _config.CidsGroups);
            BroadcastWindowPlacements(placements);
        });
    }

    /// <summary>
    /// Shows a big label over every client's window for a few seconds (<see cref="WindowIdentifyOverlay"/>).
    /// Clients without an entry show "-" (not in the layout).
    /// </summary>
    public void IdentifyWindows(IReadOnlyDictionary<ulong, string> labels, int durationMs = 3000) {
        var data = labels.Select(kv => $"{kv.Key.ToString(CultureInfo.InvariantCulture)};{kv.Value}")
            .Prepend(durationMs.ToString(CultureInfo.InvariantCulture))
            .ToArray();
        BroadCast(IpcMessage.Create(IpcMessageType.IdentifyWindows, data).Serialize(), includeSelf: true);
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


    // Request Window Info (Capture From Screen)

    /// <summary>
    /// Asks all connected clients (including self) to report their current window size/position.
    /// Responses arrive via <see cref="WindowLayoutIpcHandler"/>, which hands them to <see cref="RecordWindowInfo"/>.
    /// </summary>
    public void RequestWindowInfo() {
        DalamudApi.PluginLog.Debug("[WindowLayout] Requesting window infos...");
        BroadCast(IpcMessage.Create(IpcMessageType.RequestWindowInfo).Serialize(), includeSelf: true);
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

    /// <summary>Records a client's window info for the running capture; ignored when none is running.</summary>
    internal void RecordWindowInfo(WindowInfoPayload payload) {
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

    /// <summary>Characters that answered the running capture so far (0 for a client without a character).</summary>
    public IReadOnlyList<ulong> CapturedCids() {
        lock (_pendingWindowInfos)
            return _pendingWindowInfos.Select(p => p.Cid).ToList();
    }

    /// <summary>Returns all collected window info payloads and ends the session.</summary>
    public IReadOnlyList<WindowInfoPayload> EndCaptureWindowInfos() {
        lock (_pendingWindowInfos) {
            _collectingWindowInfos = false;
            return [.. _pendingWindowInfos];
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
