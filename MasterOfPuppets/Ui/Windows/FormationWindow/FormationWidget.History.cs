using System;
using System.Collections.Generic;

using Dalamud.Bindings.ImGui;

using MasterOfPuppets.Formations;

namespace MasterOfPuppets;

/// <summary>
/// Undo / redo for the selected formation's points. Snapshot based: when an edit has settled (no item active,
/// mouse released) and the points differ from the last snapshot, that snapshot goes on the undo stack. Every
/// edit is covered (plot drags, table fields, assignments, tools) without each one recording itself.
/// </summary>
internal partial class FormationWidget {
    private const int MaxHistory = 50;

    private readonly List<List<FormationPoint>> _undo = [];
    private readonly List<List<FormationPoint>> _redo = [];
    private List<FormationPoint>? _stable;
    private int _stableHash;
    private int _historyFormation = -1;

    private bool CanUndo => _undo.Count > 0;
    private bool CanRedo => _redo.Count > 0;

    private void ResetHistory() {
        _undo.Clear();
        _redo.Clear();
        _stable = null;
        _historyFormation = _selFormation;
    }

    private void TrackHistory() {
        var formation = SelectedFormation;
        if (formation == null) {
            _stable = null;
            return;
        }
        if (_historyFormation != _selFormation)
            ResetHistory();

        // wait until the edit settles (drag in the plot, slider, text field)
        if (ImGui.IsAnyItemActive() || ImGui.IsMouseDown(ImGuiMouseButton.Left))
            return;

        var hash = Fingerprint(formation.Points);
        if (_stable == null) {
            _stable = Copy(formation.Points);
            _stableHash = hash;
            return;
        }
        if (hash == _stableHash)
            return;

        Push(_undo, _stable);
        _redo.Clear();
        _stable = Copy(formation.Points);
        _stableHash = hash;
    }

    private void Undo() => Restore(_undo, _redo);

    private void Redo() => Restore(_redo, _undo);

    private void Restore(List<List<FormationPoint>> from, List<List<FormationPoint>> to) {
        var formation = SelectedFormation;
        if (formation == null || from.Count == 0)
            return;

        Push(to, Copy(formation.Points));
        var snapshot = from[^1];
        from.RemoveAt(from.Count - 1);
        formation.Points = Copy(snapshot);
        _stable = Copy(snapshot);
        _stableHash = Fingerprint(snapshot);
        if (_selPoint >= formation.Points.Count)
            _selPoint = formation.Points.Count - 1;
        _configSync.Save();
    }

    private void HandleHistoryShortcuts() {
        if (!ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) || ImGui.GetIO().WantTextInput)
            return;
        var io = ImGui.GetIO();
        if (!io.KeyCtrl)
            return;
        if (ImGui.IsKeyPressed(ImGuiKey.Z, false)) {
            if (io.KeyShift) Redo();
            else Undo();
        } else if (ImGui.IsKeyPressed(ImGuiKey.Y, false)) {
            Redo();
        }
    }

    private static void Push(List<List<FormationPoint>> stack, List<FormationPoint> snapshot) {
        stack.Add(snapshot);
        if (stack.Count > MaxHistory)
            stack.RemoveAt(0);
    }

    private static List<FormationPoint> Copy(List<FormationPoint> points) => points.ConvertAll(p => p.Clone());

    private static int Fingerprint(List<FormationPoint> points) {
        var hash = new HashCode();
        hash.Add(points.Count);
        foreach (var p in points) {
            hash.Add(p.Offset);
            hash.Add(p.Angle);
            foreach (var cid in p.Cids) hash.Add(cid);
            hash.Add(-1);
            foreach (var group in p.GroupIds) hash.Add(group);
            hash.Add(-2);
        }
        return hash.ToHashCode();
    }
}
