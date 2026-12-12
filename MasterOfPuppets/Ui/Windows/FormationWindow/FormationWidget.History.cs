using System;
using System.Collections.Generic;

using MasterOfPuppets.Formations;

namespace MasterOfPuppets;

/// <summary>Undo / redo of the selected formation's points (see <see cref="EditHistory{T}"/>).</summary>
internal partial class FormationWidget {
    private readonly EditHistory<List<FormationPoint>> _history = new(Copy, Fingerprint);

    private bool CanUndo => _history.UndoCount > 0;
    private bool CanRedo => _history.RedoCount > 0;

    private void ResetHistory() => _history.Reset();

    private void TrackHistory() => _history.Track(SelectedFormation, SelectedFormation?.Points);

    private void Undo() => Apply(SelectedFormation is { } f ? _history.Undo(f.Points) : null);

    private void Redo() => Apply(SelectedFormation is { } f ? _history.Redo(f.Points) : null);

    private void Apply(List<FormationPoint>? points) {
        if (points == null || SelectedFormation is not { } formation)
            return;
        formation.Points = points;
        if (_selPoint >= formation.Points.Count)
            _selPoint = formation.Points.Count - 1;
        _configSync.Save();
    }

    private void HandleHistoryShortcuts() {
        switch (EditHistory<List<FormationPoint>>.ShortcutPressed()) {
            case -1: Undo(); break;
            case 1: Redo(); break;
        }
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
