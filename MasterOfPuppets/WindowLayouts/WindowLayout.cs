using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace MasterOfPuppets.WindowLayouts;

public class WindowLayout {
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("slots")]
    public List<WindowLayoutSlot> Slots { get; set; } = new();

    /// <summary>
    /// The slots follow a resolution change: when applied, they are moved and scaled from <see cref="ReferenceMonitor"/>
    /// to the same monitor now (see <see cref="WindowLayoutTransforms.ForMonitors"/>). Off: pixels as saved.
    /// </summary>
    [JsonPropertyName("relativeToMonitor")]
    public bool RelativeToMonitor { get; set; }

    /// <summary>Area of the monitor the slots were made on (set when <see cref="RelativeToMonitor"/> is turned on).</summary>
    [JsonPropertyName("referenceMonitor")]
    public ScreenRect? ReferenceMonitor { get; set; }

    /// <summary>Index of that monitor (primary first).</summary>
    [JsonPropertyName("referenceMonitorIndex")]
    public int ReferenceMonitorIndex { get; set; }

    /// <summary>
    /// The slot a character's window goes to, -1 for none: the first one it is on by itself, otherwise the first one it
    /// is on through a group (so a character can have its own slot although its group is on another).
    /// </summary>
    public int SlotIndexOf(ulong cid, IReadOnlyList<CidGroup>? groups) {
        if (cid == 0) return -1;
        var own = Slots.FindIndex(s => s.Cids.Contains(cid));
        return own >= 0 ? own : Slots.FindIndex(s => s.GetEffectiveCids(groups).Contains(cid));
    }

    /// <summary>The characters whose window goes to a slot (see <see cref="SlotIndexOf"/>).</summary>
    public HashSet<ulong> CidsGoingTo(int slotIndex, IReadOnlyList<CidGroup>? groups) =>
        Slots[slotIndex].GetEffectiveCids(groups).Where(cid => SlotIndexOf(cid, groups) == slotIndex).ToHashSet();

    public WindowLayout Clone() => new() {
        Name = Name,
        Slots = Slots.ConvertAll(s => s.Clone()),
        RelativeToMonitor = RelativeToMonitor,
        ReferenceMonitor = ReferenceMonitor?.Clone(),
        ReferenceMonitorIndex = ReferenceMonitorIndex,
    };
}
