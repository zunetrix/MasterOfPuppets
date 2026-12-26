using System.Collections.Generic;
using System.Linq;

using MasterOfPuppets.Bars;

using Xunit;

using ZuneCommon.Bars;

namespace MasterOfPuppetsTests;

public class BarVisibilityTests {
    private static List<BarConfig> Bars(params string[] names) => names.Select(n => new BarConfig { Name = n }).ToList();

    [Fact]
    public void FindByName_IsExactAndReturnsEveryMatch() {
        var bars = Bars("My Bar", "my bar", "My Bar");

        Assert.Equal([bars[0], bars[2]], BarVisibility.FindByName(bars, "My Bar"));
        Assert.Empty(BarVisibility.FindByName(bars, "My"));
    }

    [Fact]
    public void Filter_LeavesOutHiddenBarsWithoutChangingThem() {
        var bars = Bars("A", "B");
        var visibility = new BarVisibility();
        Assert.Same(bars, visibility.Filter(bars));

        visibility.Set([bars[0]], visible: false);
        Assert.Equal([bars[1]], visibility.Filter(bars));
        Assert.True(bars[0].Enabled);
        Assert.Equal(2, bars.Count);

        visibility.Set([bars[0]], visible: true);
        Assert.Same(bars, visibility.Filter(bars));
    }

    [Fact]
    public void Hidden_SurvivesAConfigSyncThatReplacesTheBars() {
        var bar = new BarConfig { Name = "A" };
        var visibility = new BarVisibility();
        visibility.Set([bar], visible: false);

        Assert.True(visibility.IsHidden(new BarConfig { Id = bar.Id, Name = "Renamed" }));
    }
}
