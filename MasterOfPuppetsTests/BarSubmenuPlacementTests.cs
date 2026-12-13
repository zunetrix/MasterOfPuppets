using System.Numerics;

using Xunit;

using ZuneCommon.Bars;

public class BarSubmenuPlacementTests {
    private static readonly Vector2 ScreenMin = Vector2.Zero;
    private static readonly Vector2 ScreenMax = new(1000, 1000);
    private static readonly Vector2 Size = new(200, 300);

    // a bar at the bottom of the screen and one of its buttons
    private static readonly Vector2 BottomBarMin = new(480, 890), BottomBarMax = new(900, 950);
    private static readonly Vector2 BottomButtonMin = new(500, 900), BottomButtonMax = new(540, 940);

    // a bar at the top
    private static readonly Vector2 TopBarMin = new(480, 0), TopBarMax = new(900, 60);
    private static readonly Vector2 TopButtonMin = new(500, 10), TopButtonMax = new(540, 50);

    private static BarSubmenuDirection Resolve(BarSubmenuDirection direction, Vector2 bMin, Vector2 bMax, Vector2 wMin, Vector2 wMax, Vector2? size) =>
        BarSubmenuPlacement.Resolve(direction, bMin, bMax, wMin, wMax, ScreenMin, ScreenMax, size);

    [Fact]
    public void Auto_Opens_Away_From_The_Screen_Edge() {
        Assert.Equal(BarSubmenuDirection.Above, Resolve(BarSubmenuDirection.Auto, BottomButtonMin, BottomButtonMax, BottomBarMin, BottomBarMax, null));
        Assert.Equal(BarSubmenuDirection.Below, Resolve(BarSubmenuDirection.Auto, TopButtonMin, TopButtonMax, TopBarMin, TopBarMax, null));
    }

    [Fact]
    public void A_Side_Without_Room_Flips() =>
        Assert.Equal(BarSubmenuDirection.Below, Resolve(BarSubmenuDirection.Above, TopButtonMin, TopButtonMax, TopBarMin, TopBarMax, Size));

    [Fact]
    public void Without_Size_Anchors_On_The_Bar_Edge_Centered_On_The_Button() {
        var (position, pivot) = BarSubmenuPlacement.Place(BarSubmenuDirection.Above, BottomButtonMin, BottomButtonMax,
            BottomBarMin, BottomBarMax, ScreenMin, ScreenMax, null);

        Assert.Equal(new Vector2(520, 890), position); // button center x, bar top
        Assert.Equal(new Vector2(0.5f, 1f), pivot);
    }

    [Fact]
    public void With_Size_That_Fits_Keeps_The_Anchor_And_Pivot() {
        // the pivot stays the side's one, so ImGui places it with its real size from the first frame (no jump)
        var (position, pivot) = BarSubmenuPlacement.Place(BarSubmenuDirection.Above, BottomButtonMin, BottomButtonMax,
            BottomBarMin, BottomBarMax, ScreenMin, ScreenMax, Size);

        Assert.Equal(new Vector2(520, 890), position);
        Assert.Equal(new Vector2(0.5f, 1f), pivot);
    }

    [Fact]
    public void Stays_On_The_Screen() {
        var (position, pivot) = BarSubmenuPlacement.Place(BarSubmenuDirection.Above, new Vector2(960, 900), new Vector2(1000, 940),
            BottomBarMin, new Vector2(1000, 950), ScreenMin, ScreenMax, Size);

        // anchor moved left so the 200 px wide submenu ends at the screen edge: top-left (800, 590)
        Assert.Equal(new Vector2(900, 890), position);
        Assert.Equal(new Vector2(800, 590), position - pivot * Size);
    }

    [Fact]
    public void Right_Opens_Past_The_Window_Edge() {
        var (position, pivot) = BarSubmenuPlacement.Place(BarSubmenuDirection.Right, new Vector2(10, 500), new Vector2(50, 540),
            new Vector2(0, 480), new Vector2(60, 900), ScreenMin, ScreenMax, Size);

        Assert.Equal(new Vector2(60, 520), position); // window right edge, button center
        Assert.Equal(new Vector2(60, 370), position - pivot * Size); // centered on the button
    }
}
