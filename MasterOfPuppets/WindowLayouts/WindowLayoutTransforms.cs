using System;
using System.Collections.Generic;
using System.Linq;

using MasterOfPuppets.Formations;

namespace MasterOfPuppets.WindowLayouts;

/// <summary>Edits of a whole window layout, snapping, and the monitor mapping used when a layout is applied.</summary>
public static class WindowLayoutTransforms {
    /// <summary>Moves every slot's characters and groups to the next (or previous) slot.</summary>
    public static void ShiftAssignments(WindowLayout layout, bool forward) {
        var n = layout.Slots.Count;
        if (n < 2) return;
        var cids = layout.Slots.Select(s => s.Cids).ToList();
        var groups = layout.Slots.Select(s => s.GroupIds).ToList();
        for (var i = 0; i < n; i++) {
            var from = forward ? (i - 1 + n) % n : (i + 1) % n;
            layout.Slots[i].Cids = cids[from];
            layout.Slots[i].GroupIds = groups[from];
        }
    }

    /// <summary>Slot i gets <paramref name="cids"/>[i]; every previous assignment is cleared.</summary>
    public static void AssignInOrder(WindowLayout layout, IReadOnlyList<ulong> cids) {
        for (var i = 0; i < layout.Slots.Count; i++) {
            layout.Slots[i].Cids = i < cids.Count ? [cids[i]] : [];
            layout.Slots[i].GroupIds = [];
        }
    }

    /// <summary>
    /// Each window goes to the slot closest to where it is now (centers, then sizes), so the fewest windows move far.
    /// Every previous assignment is cleared. Returns how many characters got a slot.
    /// </summary>
    public static int AssignByPosition(WindowLayout layout, IReadOnlyDictionary<ulong, ScreenRect> current) {
        var cids = current.Keys.Where(cid => cid != 0).ToList();
        foreach (var slot in layout.Slots) {
            slot.Cids = [];
            slot.GroupIds = [];
        }
        if (cids.Count == 0 || layout.Slots.Count == 0)
            return 0;

        var cost = new float[cids.Count, layout.Slots.Count];
        for (var r = 0; r < cids.Count; r++) {
            var w = current[cids[r]];
            for (var c = 0; c < layout.Slots.Count; c++) {
                var s = layout.Slots[c];
                var dx = (w.X + w.Width / 2f) - (s.X + s.Width / 2f);
                var dy = (w.Y + w.Height / 2f) - (s.Y + s.Height / 2f);
                cost[r, c] = MathF.Sqrt(dx * dx + dy * dy) + Math.Abs(w.Width - s.Width) + Math.Abs(w.Height - s.Height);
            }
        }

        var result = AutoFormationAssignment.Solve(cost);
        var assigned = 0;
        for (var r = 0; r < cids.Count; r++) {
            if (result[r] < 0) continue;
            layout.Slots[result[r]].Cids.Add(cids[r]);
            assigned++;
        }
        return assigned;
    }

    /// <summary>
    /// Every window updates the slot of its character. A slot takes one window: when several characters share it (e.g. a
    /// group with more than one of them running), the first keeps it and the others get a slot of their own, like the
    /// characters without a slot. Characters on a slot by themselves come before those on it through a group; the rest
    /// is the order of <paramref name="windows"/>. Returns how many slots were added.
    /// </summary>
    public static int UpdateFromWindows(WindowLayout layout, IReadOnlyList<(ulong Cid, ScreenRect Rect)> windows, IReadOnlyList<CidGroup>? groups) {
        var taken = new HashSet<WindowLayoutSlot>();
        var added = 0;
        foreach (var (cid, rect) in windows.OrderBy(w => layout.Slots.Any(s => s.Cids.Contains(w.Cid)) ? 0 : 1).ToList()) {
            var index = layout.SlotIndexOf(cid, groups);
            var slot = index >= 0 ? layout.Slots[index] : null;
            if (slot == null || !taken.Add(slot)) {
                foreach (var other in layout.Slots)
                    other.Cids.Remove(cid);
                slot = new WindowLayoutSlot { Cids = [cid] };
                layout.Slots.Add(slot);
                taken.Add(slot);
                added++;
            }
            SetRect(slot, rect);
        }
        return added;
    }

    /// <summary>The same place and size proportionally on another monitor.</summary>
    public static ScreenRect MapRect(ScreenRect rect, ScreenRect from, ScreenRect to) {
        if (from.Width <= 0 || from.Height <= 0)
            return rect.Clone();
        var sx = (double)to.Width / from.Width;
        var sy = (double)to.Height / from.Height;
        var left = to.X + (int)Math.Round((rect.X - from.X) * sx);
        var top = to.Y + (int)Math.Round((rect.Y - from.Y) * sy);
        var right = to.X + (int)Math.Round((rect.Right - from.X) * sx);
        var bottom = to.Y + (int)Math.Round((rect.Bottom - from.Y) * sy);
        return new ScreenRect(left, top, right - left, bottom - top);
    }

    /// <summary>Moves and scales every slot from monitor <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static void MapToMonitor(WindowLayout layout, ScreenRect from, ScreenRect to) {
        foreach (var slot in layout.Slots)
            SetRect(slot, MapRect(ScreenRect.Of(slot), from, to));
        if (layout.ReferenceMonitor != null)
            layout.ReferenceMonitor = to.Clone();
    }

    public static void SetRect(WindowLayoutSlot slot, ScreenRect rect) {
        slot.X = rect.X;
        slot.Y = rect.Y;
        slot.Width = rect.Width;
        slot.Height = rect.Height;
    }

    /// <summary>
    /// The layout as it is applied on these monitors. A layout <see cref="WindowLayout.RelativeToMonitor"/> is moved and
    /// scaled from the monitor it was made on to the same monitor now (by index; the primary when it is gone), so it
    /// follows a resolution change. Otherwise, or when nothing changed, the layout itself.
    /// </summary>
    /// <param name="monitors">Monitor areas, primary first (as <c>WindowsApi.EnumerateMonitors</c> orders them).</param>
    public static WindowLayout ForMonitors(WindowLayout layout, IReadOnlyList<ScreenRect> monitors) {
        if (!layout.RelativeToMonitor || layout.ReferenceMonitor is not { } reference || monitors.Count == 0)
            return layout;
        var target = layout.ReferenceMonitorIndex >= 0 && layout.ReferenceMonitorIndex < monitors.Count
            ? monitors[layout.ReferenceMonitorIndex]
            : monitors[0];
        if (target.SameAs(reference))
            return layout;

        var mapped = layout.Clone();
        foreach (var slot in mapped.Slots)
            SetRect(slot, MapRect(ScreenRect.Of(slot), reference, target));
        return mapped;
    }

    /// <summary>
    /// Snaps a moved span (start, start + length) so its start or end lands on the closest edge within
    /// <paramref name="threshold"/>; the start unchanged when no edge is close.
    /// </summary>
    public static int SnapSpan(int start, int length, IEnumerable<int> edges, int threshold) {
        var best = start;
        var bestDistance = threshold + 1;
        foreach (var edge in edges) {
            var d = Math.Abs(edge - start);
            if (d < bestDistance) { bestDistance = d; best = edge; }
            d = Math.Abs(edge - (start + length));
            if (d < bestDistance) { bestDistance = d; best = edge - length; }
        }
        return best;
    }

    /// <summary>Snaps one edge (a resized side) to the closest edge within <paramref name="threshold"/>.</summary>
    public static int SnapEdge(int value, IEnumerable<int> edges, int threshold) {
        var best = value;
        var bestDistance = threshold + 1;
        foreach (var edge in edges) {
            var d = Math.Abs(edge - value);
            if (d < bestDistance) { bestDistance = d; best = edge; }
        }
        return best;
    }
}
