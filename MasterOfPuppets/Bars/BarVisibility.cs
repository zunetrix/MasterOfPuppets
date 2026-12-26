using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterOfPuppets.Bars;

/// <summary>
/// The bars hidden on this client by /mop bars off &lt;name&gt;. Not saved and not sent to the other clients:
/// <see cref="BarConfig.Enabled"/> is the shared setting. Kept by id, since a config sync replaces the bars.
/// </summary>
internal sealed class BarVisibility {
    private readonly HashSet<Guid> _hidden = [];

    public bool IsHidden(BarConfig bar) => _hidden.Contains(bar.Id);

    public void Set(IEnumerable<BarConfig> bars, bool visible) {
        foreach (var bar in bars) {
            if (visible) _hidden.Remove(bar.Id);
            else _hidden.Add(bar.Id);
        }
    }

    public void Clear() => _hidden.Clear();

    /// <summary>The bars to draw: <paramref name="bars"/> itself when none is hidden.</summary>
    public IList<BarConfig> Filter(IList<BarConfig> bars) =>
        _hidden.Count == 0 ? bars : bars.Where(b => !IsHidden(b)).ToList();

    /// <summary>Every bar with this name (names are not unique). The match is exact, case included.</summary>
    public static List<BarConfig> FindByName(IEnumerable<BarConfig> bars, string name) =>
        bars.Where(b => b.Name == name).ToList();
}
