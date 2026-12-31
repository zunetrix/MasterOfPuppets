using System;
using System.Collections.Generic;
using System.Linq;

using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility;

using MasterOfPuppets.Ipc;
using MasterOfPuppets.WindowLayouts;

namespace MasterOfPuppets;

/// <summary>
/// Window layout editor. Same layout as the formation editor: [layout list] | [monitor canvas] | [details], side panels
/// collapsible (state in <see cref="Configuration.WindowLayoutEditorLayout"/>), assignments as in the macro editor,
/// undo / redo, and the layout's problems.
/// </summary>
internal partial class WindowLayoutWidget : Widget {
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly IpcProvider _ipcProvider;
    private readonly PeerNetwork _peers;

    // list
    private string _searchFilter = string.Empty;
    private int _selLayout = -1;
    private string _newLayoutName = string.Empty;
    private int _renamingIdx = -1;
    private string _renameBuffer = string.Empty;
    private bool _renamingFocusPending;

    // canvas
    private int _selSlot = -1;
    private int _dragStartX, _dragStartY, _dragStartW, _dragStartH;
    private int _selectedMonitorTab;
    private bool _showCurrentPositions = true;

    // per frame: monitors and online characters
    private List<ScreenMonitor> _monitors = [];
    private HashSet<ulong> _online = [];

    // capture
    private enum CaptureMode { Update, NewLayout, SelectedSlot }
    private bool _captureInProgress;
    private float _captureElapsed;
    private CaptureMode _captureMode;
    private HashSet<ulong> _captureExpected = [];
    private const float CaptureTimeoutSeconds = 3f;
    /// <summary>Minimum wait, for the clients that are running but not in the online list yet.</summary>
    private const float CaptureMinSeconds = 0.75f;
    /// <summary>Where each character's window was at the last capture (canvas outlines, assign by position).</summary>
    private readonly Dictionary<ulong, ScreenRect> _lastCapture = [];

    private readonly AssignmentEditor _slotAssignment = new();
    private readonly EditHistory<List<WindowLayoutSlot>> _history = new(
        slots => slots.ConvertAll(s => s.Clone()),
        SlotsFingerprint);

    private WindowLayout? SelectedLayout =>
        _selLayout >= 0 && _selLayout < _config.WindowLayouts.Count
            ? _config.WindowLayouts[_selLayout] : null;

    private WindowLayoutSlot? SelectedSlot =>
        SelectedLayout is { } layout && _selSlot >= 0 && _selSlot < layout.Slots.Count ? layout.Slots[_selSlot] : null;

    private EditorPanelLayout PanelLayout => _config.WindowLayoutEditorLayout ??= new EditorPanelLayout();

    private static float Scale => ImGuiHelpers.GlobalScale;

    public WindowLayoutWidget(Configuration config, ConfigSync configSync, IpcProvider ipcProvider, PeerNetwork peers) {
        _peers = peers;
        _config = config;
        _configSync = configSync;
        _ipcProvider = ipcProvider;
    }

    public override void OnShow() {
        _ipcProvider.PingPeers();
        base.OnShow();
    }

    public override void Draw() {
        _monitors = ScreenMonitors.Current();
        _online = _ipcProvider.GetOnlinePeers().Select(p => p.ContentId).ToHashSet();

        EditorPanels.Draw("WindowLayoutEditor", PanelLayout, _configSync.Save,
            DrawLeftPanel, DrawListStrip, DrawMiddlePanel, DrawRightPanel, DrawDetailsStrip);

        switch (EditHistory<List<WindowLayoutSlot>>.ShortcutPressed()) {
            case -1: Undo(); break;
            case 1: Redo(); break;
        }
        _history.Track(SelectedLayout, SelectedLayout?.Slots);

        TickCapture();
    }

    #region Helpers

    private void SelectLayout(int index) {
        if (_selLayout == index) return;
        _selLayout = index;
        _selSlot = -1;
    }

    private void AddLayout() {
        if (string.IsNullOrWhiteSpace(_newLayoutName)) return;
        var trimmed = _newLayoutName.Trim();
        if (_config.WindowLayouts.Any(l => l.Name.Equals(trimmed, StringComparison.OrdinalIgnoreCase))) return;
        _config.WindowLayouts.Add(new WindowLayout { Name = trimmed });
        SelectLayout(_config.WindowLayouts.Count - 1);
        _newLayoutName = string.Empty;
        _configSync.Save();
    }

    private string MakeUniqueName(string baseName) {
        if (!_config.WindowLayouts.Any(l => l.Name == baseName)) return baseName;
        var n = 2;
        while (_config.WindowLayouts.Any(l => l.Name == $"{baseName} ({n})")) n++;
        return $"{baseName} ({n})";
    }

    private string CharacterName(ulong cid) => _config.Characters.FirstOrDefault(c => c.Cid == cid)?.Name ?? cid.ToString();

    /// <summary>"Ana +1", or "empty".</summary>
    private string SlotWho(WindowLayoutSlot slot) => AssignmentEditor.Short(slot.Cids, slot.GroupIds, _config.Characters, "empty");

    /// <summary>"1 · Ana +1 · 960×540".</summary>
    private string SlotLabel(WindowLayout layout, int index) {
        var slot = layout.Slots[index];
        return $"{index + 1} · {SlotWho(slot)} · {slot.Width}×{slot.Height}";
    }

    /// <summary>True when one of the slot's characters has its client running.</summary>
    private bool SlotOnline(WindowLayoutSlot slot) => slot.GetEffectiveCids(_config.CidsGroups).Overlaps(_online);

    /// <summary>Index of the monitor holding the middle of the slot, -1 when none.</summary>
    private int MonitorOf(WindowLayoutSlot slot) =>
        _monitors.FindIndex(m => m.Area.Contains(slot.X + slot.Width / 2, slot.Y + slot.Height / 2));

    private List<WindowLayoutIssue> Validate(WindowLayout layout) =>
        WindowLayoutValidation.Validate(layout, _config.Characters, _config.CidsGroups, _monitors.Select(m => m.Area).ToList());

    /// <summary>Slot number for each character, to identify the windows.</summary>
    private Dictionary<ulong, string> IdentifyLabels(WindowLayout layout) {
        var labels = new Dictionary<ulong, string>();
        for (var i = 0; i < layout.Slots.Count; i++) {
            foreach (var cid in layout.CidsGoingTo(i, _config.CidsGroups))
                labels.TryAdd(cid, (i + 1).ToString());
        }
        return labels;
    }

    private void Identify(WindowLayout layout) => _ipcProvider.IdentifyWindows(IdentifyLabels(layout));

    #endregion

    #region Undo / redo

    private void Undo() => ApplyHistory(SelectedLayout is { } l ? _history.Undo(l.Slots) : null);

    private void Redo() => ApplyHistory(SelectedLayout is { } l ? _history.Redo(l.Slots) : null);

    private void ApplyHistory(List<WindowLayoutSlot>? slots) {
        if (slots == null || SelectedLayout is not { } layout) return;
        layout.Slots = slots;
        if (_selSlot >= layout.Slots.Count) _selSlot = layout.Slots.Count - 1;
        _configSync.Save();
    }

    private static int SlotsFingerprint(List<WindowLayoutSlot> slots) {
        var hash = new HashCode();
        hash.Add(slots.Count);
        foreach (var s in slots) {
            hash.Add(s.X);
            hash.Add(s.Y);
            hash.Add(s.Width);
            hash.Add(s.Height);
            foreach (var cid in s.Cids) hash.Add(cid);
            hash.Add(-1);
            foreach (var group in s.GroupIds) hash.Add(group);
            hash.Add(-2);
        }
        return hash.ToHashCode();
    }

    #endregion

    #region Capture

    /// <summary>Asks every client for its window; finishes as soon as every online character answered (or after a timeout).</summary>
    private void BeginCapture(CaptureMode mode) {
        if (_captureInProgress) return;
        _captureMode = mode;
        _captureInProgress = true;
        _captureElapsed = 0f;
        _captureExpected = [.. _online];
        _ipcProvider.BeginCaptureWindowInfos();
    }

    private void TickCapture() {
        if (!_captureInProgress) return;
        _captureElapsed += Dalamud.Bindings.ImGui.ImGui.GetIO().DeltaTime;
        var answered = _ipcProvider.CapturedCids().ToHashSet();
        var everyone = _captureElapsed >= CaptureMinSeconds && _captureExpected.Count > 0 && _captureExpected.IsSubsetOf(answered);
        if (!everyone && _captureElapsed < CaptureTimeoutSeconds) return;

        _captureInProgress = false;
        var infos = _ipcProvider.EndCaptureWindowInfos().Where(i => i.Cid != 0).ToList();
        foreach (var info in infos)
            _lastCapture[info.Cid] = new ScreenRect(info.X, info.Y, info.Width, info.Height);

        var missing = _captureExpected.Where(cid => !answered.Contains(cid)).Select(CharacterName).ToList();
        if (missing.Count > 0)
            DalamudApi.ShowNotification($"No answer from: {string.Join(", ", missing)}", NotificationType.Warning, 5000);

        ApplyCaptureResults(infos);
    }

    private void ApplyCaptureResults(List<WindowInfoPayload> infos) {
        if (infos.Count == 0) {
            DalamudApi.ShowNotification("No window was captured.", NotificationType.Warning, 4000);
            return;
        }

        // this client's party first (it keeps the slots shared through a group), then in character list order, so slot numbers are stable
        var party = _peers.Local?.Presence;
        infos = infos
            .OrderBy(i => _captureMode != CaptureMode.NewLayout && party?.IsInPartyWith(i.Cid) != true)
            .ThenBy(i => _config.Characters.FindIndex(c => c.Cid == i.Cid) is var n && n >= 0 ? n : int.MaxValue)
            .ToList();

        switch (_captureMode) {
            case CaptureMode.NewLayout: {
                var layout = new WindowLayout { Name = MakeUniqueName("Captured") };
                foreach (var info in infos)
                    layout.Slots.Add(new WindowLayoutSlot { X = info.X, Y = info.Y, Width = info.Width, Height = info.Height, Cids = [info.Cid] });
                _config.WindowLayouts.Add(layout);
                SelectLayout(_config.WindowLayouts.Count - 1);
                break;
            }
            case CaptureMode.SelectedSlot: {
                if (SelectedLayout is not { } layout || SelectedSlot is not { } slot) return;
                var cids = layout.CidsGoingTo(_selSlot, _config.CidsGroups);
                var info = infos.FirstOrDefault(i => cids.Contains(i.Cid));
                if (info.Cid == 0) {
                    DalamudApi.ShowNotification($"Slot {_selSlot + 1}: none of its characters answered.", NotificationType.Warning, 4000);
                    return;
                }
                WindowLayoutTransforms.SetRect(slot, new ScreenRect(info.X, info.Y, info.Width, info.Height));
                break;
            }
            default: {
                if (SelectedLayout is not { } layout) return;
                var added = WindowLayoutTransforms.UpdateFromWindows(layout,
                    infos.ConvertAll(i => (i.Cid, new ScreenRect(i.X, i.Y, i.Width, i.Height))), _config.CidsGroups);
                if (added > 0)
                    DalamudApi.ShowNotification($"{added} new slot(s) added.", NotificationType.Success, 3000);
                break;
            }
        }
        _configSync.Save();
    }

    #endregion
}
