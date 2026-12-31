using System.Collections.Generic;
using System.Linq;

namespace MasterOfPuppets.WindowLayouts;

public enum WindowLayoutIssueKind {
    NoSlots,
    /// <summary>A slot nobody is assigned to.</summary>
    EmptySlot,
    /// <summary>A character on more than one slot: see <see cref="WindowLayout.SlotIndexOf"/>. Only a note when its own slot replaces its group's.</summary>
    DuplicateCharacter,
    UnknownCharacter,
    UnknownGroup,
    /// <summary>The middle of the slot is on no monitor.</summary>
    OffScreen,
    /// <summary>Two slots overlap (on purpose in a cascade, so only a note).</summary>
    Overlap,
    /// <summary>Configured characters that are on no slot (only a note).</summary>
    NotInLayout,
}

/// <param name="SlotIndex">0-based slot, -1 for the whole layout.</param>
/// <param name="IsWarning">False for notes (overlaps, characters left out), which may be on purpose.</param>
public sealed record WindowLayoutIssue(WindowLayoutIssueKind Kind, int SlotIndex, string Message, bool IsWarning = true);

/// <summary>Problems in a window layout, for the editor.</summary>
public static class WindowLayoutValidation {
    /// <summary>Overlaps smaller than this on either side are ignored (window borders, rounding).</summary>
    public const int OverlapTolerance = 8;

    /// <param name="monitors">Monitor areas; empty skips the off-screen check.</param>
    public static List<WindowLayoutIssue> Validate(WindowLayout layout, IReadOnlyList<Character> characters, IReadOnlyList<CidGroup> groups,
        IReadOnlyList<ScreenRect> monitors) {
        var issues = new List<WindowLayoutIssue>();
        if (layout.Slots.Count == 0) {
            issues.Add(new WindowLayoutIssue(WindowLayoutIssueKind.NoSlots, -1, "No slots yet"));
            return issues;
        }

        string Name(ulong cid) => characters.FirstOrDefault(c => c.Cid == cid)?.Name ?? cid.ToString();
        var firstSlotOf = new Dictionary<ulong, int>();

        for (var i = 0; i < layout.Slots.Count; i++) {
            var slot = layout.Slots[i];
            if (slot.Cids.Count == 0 && slot.GroupIds.Count == 0)
                issues.Add(new WindowLayoutIssue(WindowLayoutIssueKind.EmptySlot, i, $"Slot {i + 1}: nobody assigned"));

            foreach (var cid in slot.Cids.Where(cid => characters.All(c => c.Cid != cid)))
                issues.Add(new WindowLayoutIssue(WindowLayoutIssueKind.UnknownCharacter, i, $"Slot {i + 1}: character {cid} is not in the character list"));
            foreach (var name in slot.GroupIds.Where(name => groups.All(g => g.Name != name)))
                issues.Add(new WindowLayoutIssue(WindowLayoutIssueKind.UnknownGroup, i, $"Slot {i + 1}: group \"{name}\" does not exist"));

            foreach (var cid in slot.GetEffectiveCids(groups)) {
                if (!firstSlotOf.TryGetValue(cid, out var first)) {
                    firstSlotOf[cid] = i;
                    continue;
                }
                var takes = layout.SlotIndexOf(cid, groups);
                // its own slot instead of its group's is on purpose
                var ownSlot = layout.Slots[takes].Cids.Contains(cid) && layout.Slots.Count(s => s.Cids.Contains(cid)) == 1;
                issues.Add(new WindowLayoutIssue(WindowLayoutIssueKind.DuplicateCharacter, i,
                    $"Slot {i + 1}: {Name(cid)} is also on slot {first + 1} (takes slot {takes + 1})", IsWarning: !ownSlot));
            }

            if (monitors.Count > 0) {
                var centerX = slot.X + slot.Width / 2;
                var centerY = slot.Y + slot.Height / 2;
                if (!monitors.Any(m => m.Contains(centerX, centerY)))
                    issues.Add(new WindowLayoutIssue(WindowLayoutIssueKind.OffScreen, i, $"Slot {i + 1}: outside every monitor"));
            }
        }

        for (var i = 0; i < layout.Slots.Count; i++) {
            var a = ScreenRect.Of(layout.Slots[i]);
            for (var j = i + 1; j < layout.Slots.Count; j++) {
                var b = ScreenRect.Of(layout.Slots[j]);
                var w = System.Math.Min(a.Right, b.Right) - System.Math.Max(a.X, b.X);
                var h = System.Math.Min(a.Bottom, b.Bottom) - System.Math.Max(a.Y, b.Y);
                if (w > OverlapTolerance && h > OverlapTolerance)
                    issues.Add(new WindowLayoutIssue(WindowLayoutIssueKind.Overlap, j, $"Slot {j + 1} overlaps slot {i + 1}", IsWarning: false));
            }
        }

        var left = characters.Where(c => !firstSlotOf.ContainsKey(c.Cid)).Select(c => c.Name).ToList();
        if (left.Count > 0) {
            var names = left.Count <= 4 ? string.Join(", ", left) : $"{string.Join(", ", left.Take(4))} +{left.Count - 4}";
            issues.Add(new WindowLayoutIssue(WindowLayoutIssueKind.NotInLayout, -1, $"Not in any slot: {names}", IsWarning: false));
        }
        return issues;
    }
}
