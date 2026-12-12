using System.Collections.Generic;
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

    public WindowLayout Clone() => new() {
        Name = Name,
        Slots = Slots.ConvertAll(s => s.Clone()),
        RelativeToMonitor = RelativeToMonitor,
        ReferenceMonitor = ReferenceMonitor?.Clone(),
        ReferenceMonitorIndex = ReferenceMonitorIndex,
    };
}
