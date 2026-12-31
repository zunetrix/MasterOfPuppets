using System.Collections.Generic;
using System.Linq;

using MasterOfPuppets;
using MasterOfPuppets.WindowLayouts;

using Xunit;

public class WindowLayoutEditingTests {
    private static readonly List<Character> Characters = [new() { Cid = 1, Name = "Ana" }, new() { Cid = 2, Name = "Bia" }, new() { Cid = 3, Name = "Cy" }];
    private static readonly List<CidGroup> Groups = [new() { Name = "AB", Cids = [1, 2] }];
    private static readonly List<ScreenRect> OneMonitor = [new(0, 0, 1920, 1080)];

    private static WindowLayoutSlot Slot(int x, int y, int w, int h, params ulong[] cids) =>
        new() { X = x, Y = y, Width = w, Height = h, Cids = [.. cids] };

    private static WindowLayout Layout(params WindowLayoutSlot[] slots) => new() { Name = "L", Slots = [.. slots] };

    [Fact]
    public void Validation_Reports_No_Slots() {
        var issue = Assert.Single(WindowLayoutValidation.Validate(new WindowLayout(), Characters, Groups, OneMonitor));
        Assert.Equal(WindowLayoutIssueKind.NoSlots, issue.Kind);
    }

    [Fact]
    public void Validation_Finds_Empty_OffScreen_And_Duplicates_Through_Groups() {
        var layout = Layout(
            Slot(0, 0, 960, 540, 1),
            Slot(960, 0, 960, 540),
            Slot(5000, 0, 960, 540),
            Slot(0, 540, 960, 540));
        layout.Slots[2].GroupIds.Add("AB");

        var kinds = WindowLayoutValidation.Validate(layout, Characters, Groups, OneMonitor).Select(i => (i.Kind, i.SlotIndex)).ToList();

        Assert.Contains((WindowLayoutIssueKind.EmptySlot, 1), kinds);
        Assert.Contains((WindowLayoutIssueKind.OffScreen, 2), kinds);
        Assert.Contains((WindowLayoutIssueKind.DuplicateCharacter, 2), kinds);
        Assert.Contains((WindowLayoutIssueKind.EmptySlot, 3), kinds);
    }

    [Fact]
    public void Validation_Overlap_And_Left_Out_Characters_Are_Notes() {
        var layout = Layout(Slot(0, 0, 1000, 600, 1), Slot(500, 300, 1000, 600, 2));

        var issues = WindowLayoutValidation.Validate(layout, Characters, Groups, OneMonitor);

        var overlap = Assert.Single(issues, i => i.Kind == WindowLayoutIssueKind.Overlap);
        Assert.False(overlap.IsWarning);
        var left = Assert.Single(issues, i => i.Kind == WindowLayoutIssueKind.NotInLayout);
        Assert.False(left.IsWarning);
        Assert.Contains("Cy", left.Message);
    }

    [Fact]
    public void Validation_Ignores_Touching_Edges() {
        var layout = Layout(Slot(0, 0, 960, 540, 1), Slot(955, 0, 960, 540, 2));

        Assert.DoesNotContain(WindowLayoutValidation.Validate(layout, Characters, Groups, OneMonitor), i => i.Kind == WindowLayoutIssueKind.Overlap);
    }

    [Fact]
    public void ShiftAssignments_Rotates_Characters_And_Groups() {
        var layout = Layout(Slot(0, 0, 10, 10, 1), Slot(0, 0, 10, 10, 2), Slot(0, 0, 10, 10));
        layout.Slots[2].GroupIds.Add("AB");

        WindowLayoutTransforms.ShiftAssignments(layout, forward: true);

        Assert.Equal(["AB"], layout.Slots[0].GroupIds);
        Assert.Equal([1ul], layout.Slots[1].Cids);
        Assert.Equal([2ul], layout.Slots[2].Cids);
    }

    [Fact]
    public void AssignInOrder_Replaces_Every_Assignment() {
        var layout = Layout(Slot(0, 0, 10, 10, 3), Slot(0, 0, 10, 10), Slot(0, 0, 10, 10));
        layout.Slots[1].GroupIds.Add("AB");

        WindowLayoutTransforms.AssignInOrder(layout, [2, 1]);

        Assert.Equal([2ul], layout.Slots[0].Cids);
        Assert.Equal([1ul], layout.Slots[1].Cids);
        Assert.Empty(layout.Slots[1].GroupIds);
        Assert.Empty(layout.Slots[2].Cids);
    }

    [Fact]
    public void AssignByPosition_Puts_Each_Window_On_The_Closest_Slot() {
        var layout = Layout(Slot(0, 0, 960, 540), Slot(960, 0, 960, 540));
        var current = new Dictionary<ulong, ScreenRect> {
            [1] = new(950, 10, 960, 540),
            [2] = new(20, 0, 960, 540),
        };

        var assigned = WindowLayoutTransforms.AssignByPosition(layout, current);

        Assert.Equal(2, assigned);
        Assert.Equal([2ul], layout.Slots[0].Cids);
        Assert.Equal([1ul], layout.Slots[1].Cids);
    }

    [Fact]
    public void MapRect_Scales_Proportionally_To_Another_Monitor() {
        var mapped = WindowLayoutTransforms.MapRect(new ScreenRect(960, 540, 960, 540), new ScreenRect(0, 0, 1920, 1080), new ScreenRect(1920, 0, 2560, 1440));

        Assert.True(mapped.SameAs(new ScreenRect(1920 + 1280, 720, 1280, 720)));
    }

    [Fact]
    public void ForMonitors_Follows_A_Resolution_Change_Only_When_Relative() {
        var layout = Layout(Slot(0, 0, 960, 540, 1));
        List<ScreenRect> now = [new(0, 0, 2560, 1440)];

        Assert.Same(layout, WindowLayoutTransforms.ForMonitors(layout, now));

        layout.RelativeToMonitor = true;
        layout.ReferenceMonitor = new ScreenRect(0, 0, 1920, 1080);
        var applied = WindowLayoutTransforms.ForMonitors(layout, now);

        Assert.NotSame(layout, applied);
        Assert.Equal(1280, applied.Slots[0].Width);
        Assert.Equal(720, applied.Slots[0].Height);
        Assert.Equal(960, layout.Slots[0].Width); // the saved layout is not changed
    }

    [Fact]
    public void Snap_Moves_The_Closest_Edge_Within_The_Threshold() {
        // the end (100 + 50 = 150) is 3 px from the edge 153
        Assert.Equal(103, WindowLayoutTransforms.SnapSpan(100, 50, [0, 153, 400], 5));
        // nothing close enough
        Assert.Equal(100, WindowLayoutTransforms.SnapSpan(100, 50, [0, 400], 5));
        Assert.Equal(960, WindowLayoutTransforms.SnapEdge(957, [0, 960, 1920], 5));
    }

    [Fact]
    public void Generator_Grid_With_Margin_And_Gap() {
        var spec = new WindowLayoutGenSpec { Pattern = WindowLayoutPattern.Grid, Columns = 2, Margin = 10, Gap = 20 };

        var rects = WindowLayoutGenerator.Generate(spec, new ScreenRect(0, 0, 1920, 1080), 4);

        Assert.Equal(4, rects.Count);
        // inner width 1900, two columns with a 20 px gap: 940 each
        Assert.True(rects[0].SameAs(new ScreenRect(10, 10, 940, 520)));
        Assert.True(rects[3].SameAs(new ScreenRect(970, 550, 940, 520)));
    }

    [Fact]
    public void Generator_Grid_Defaults_Match_The_Old_Tiling() {
        var rects = WindowLayoutGenerator.Generate(new WindowLayoutGenSpec(), new ScreenRect(0, 0, 1920, 1080), 8);

        // 8 windows: 3 columns, 3 rows
        Assert.True(rects[0].SameAs(new ScreenRect(0, 0, 640, 360)));
        Assert.True(rects[7].SameAs(new ScreenRect(640, 720, 640, 360)));
    }

    [Fact]
    public void Capture_Gives_A_New_Slot_To_The_Second_Window_Of_A_Shared_Slot() {
        var layout = Layout(Slot(0, 0, 100, 100));
        layout.Slots[0].GroupIds.Add("AB");
        ScreenRect a = new(10, 0, 200, 200), b = new(300, 0, 200, 200), c = new(600, 0, 200, 200);

        Assert.Equal(2, WindowLayoutTransforms.UpdateFromWindows(layout, [(2, b), (1, a), (3, c)], Groups));

        // Bia came first and keeps the group's slot; Ana's own slot wins over the group's
        Assert.Equal(3, layout.Slots.Count);
        Assert.Equal(0, layout.SlotIndexOf(2, Groups));
        Assert.Equal(1, layout.SlotIndexOf(1, Groups));
        Assert.Equal(2, layout.SlotIndexOf(3, Groups));
        Assert.True(ScreenRect.Of(layout.Slots[0]).SameAs(b));
        Assert.True(ScreenRect.Of(layout.Slots[1]).SameAs(a));
        Assert.Equal([2ul], layout.CidsGoingTo(0, Groups));
        Assert.DoesNotContain(WindowLayoutValidation.Validate(layout, Characters, Groups, []), i => i.IsWarning);

        // a second capture adds nothing, whatever the order
        Assert.Equal(0, WindowLayoutTransforms.UpdateFromWindows(layout, [(1, a), (2, b), (3, c)], Groups));
        Assert.True(ScreenRect.Of(layout.Slots[0]).SameAs(b));
    }

    [Fact]
    public void Capture_Splits_Characters_Sharing_A_Slot_Directly() {
        var layout = Layout(Slot(0, 0, 100, 100, 1, 2));

        Assert.Equal(1, WindowLayoutTransforms.UpdateFromWindows(layout,
            [(1, new ScreenRect(0, 0, 50, 50)), (2, new ScreenRect(50, 0, 50, 50))], Groups));

        Assert.Equal([1ul], layout.Slots[0].Cids);
        Assert.Equal([2ul], layout.Slots[1].Cids);
    }

    [Fact]
    public void Generator_Titlebar_Stacks_Bars_Under_The_Main_Window() {
        var spec = new WindowLayoutGenSpec { Pattern = WindowLayoutPattern.Titlebar };

        var rects = WindowLayoutGenerator.Generate(spec, new ScreenRect(0, 0, 1920, 1080), 3);

        Assert.True(rects[0].SameAs(new ScreenRect(0, 0, 1280, 720)));
        Assert.True(rects[2].SameAs(new ScreenRect(0, 728, 640, 8)));
    }
}
