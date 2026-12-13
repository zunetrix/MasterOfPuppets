using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

using ZuneCommon.Bars;
using ZuneCommon.Extensions;

using Xunit;

namespace MasterOfPuppetsTests;

public class BarsModuleTests {
    private sealed class Store : IBarStore {
        public IList<BarConfig> Bars { get; } = new List<BarConfig>();
        public void Save() { }
    }

    private sealed class RecordingRunner : IBarCommandRunner {
        public List<string> Runs { get; } = [];
        public void Run(string text, BarItem source) => Runs.Add(text);
    }

    private sealed class CountingEvaluator : IBarConditionEvaluator {
        public int Calls;
        public bool Result = true;
        public bool Evaluate(string condition) { Calls++; return Result; }
    }

    // Run never touches textures, so the service is built without one
    private static (BarsService Service, RecordingRunner Runner) CreateService(IBarConditionEvaluator? evaluator = null) {
        var runner = new RecordingRunner();
        return (new BarsService(new Store(), null!, runner, evaluator), runner);
    }

    [Fact]
    public void Lines_Skip_Blank_Lines_And_Comments() {
        var lines = BarCommandText.Lines("/echo a\r\n\n   \n// comment\n  // indented comment\n    /echo b");
        Assert.Equal(["/echo a", "    /echo b"], lines);
    }

    [Fact]
    public void Mode_All_Runs_Every_Line_At_Once() {
        var (service, runner) = CreateService();
        var item = new BarItem { Command = "/echo a\n// skip\n/echo b" };
        service.Run(new BarConfig(), item);
        Assert.Equal(["/echo a\n/echo b"], runner.Runs);
    }

    [Fact]
    public void Mode_Cycle_Runs_One_Line_Per_Click_And_Wraps() {
        var (service, runner) = CreateService();
        var item = new BarItem { Mode = BarCommandMode.Cycle, Command = "/echo 1\n/echo 2\n/echo 3" };
        for (var i = 0; i < 4; i++)
            service.Run(new BarConfig(), item);
        Assert.Equal(["/echo 1", "/echo 2", "/echo 3", "/echo 1"], runner.Runs);
    }

    [Fact]
    public void Mode_Random_Runs_One_Of_The_Lines() {
        var (service, runner) = CreateService();
        var item = new BarItem { Mode = BarCommandMode.Random, Command = "/echo a\n/echo b" };
        for (var i = 0; i < 20; i++)
            service.Run(new BarConfig(), item);
        Assert.All(runner.Runs, run => Assert.Contains(run, new[] { "/echo a", "/echo b" }));
    }

    [Fact]
    public void Empty_Command_Does_Not_Run() {
        var (service, runner) = CreateService();
        service.Run(new BarConfig(), new BarItem { Command = "// only a comment\n" });
        Assert.Empty(runner.Runs);
    }

    [Fact]
    public void Without_Evaluator_Everything_Is_Shown_Except_Disabled_Bars() {
        var (service, _) = CreateService();
        Assert.True(service.IsShown(new BarConfig { Condition = "anything" }));
        Assert.True(service.IsShown(new BarItem { Condition = "anything" }));
        Assert.False(service.IsShown(new BarConfig { Enabled = false }));
    }

    [Fact]
    public void Condition_Cache_Reuses_Results_And_Skips_Empty_Conditions() {
        var evaluator = new CountingEvaluator();
        var cache = new ConditionCache(evaluator) { MaxAge = System.TimeSpan.FromMinutes(1) };

        Assert.True(cache.Evaluate(""));
        Assert.Equal(0, evaluator.Calls);

        cache.Evaluate("incombat");
        cache.Evaluate("incombat");
        Assert.Equal(1, evaluator.Calls);

        evaluator.Result = false;
        cache.Clear();
        Assert.False(cache.Evaluate("incombat"));
        Assert.Equal(2, evaluator.Calls);
    }

    [Fact]
    public void Model_Round_Trips_Through_System_Text_Json() {
        var bar = new BarConfig {
            Name = "Test",
            Condition = "cid == 1001",
            Placement = new BarPlacement { Position = new BarPoint(12.5f, 40) },
            Layout = new BarLayout { Columns = 3, Spacing = new BarPoint(2, 6) },
            Items = [
                new BarItem { Label = "A", Mode = BarCommandMode.Cycle, Icon = new BarIcon { IconId = 60042, Zoom = 1.5f, Offset = new BarPoint(0.1f, 0) } },
                new BarItem { Kind = BarItemKind.Submenu, Submenu = new BarSubmenu { StayOpen = true, Items = [new BarItem { Label = "B" }] } },
            ],
        };

        var json = JsonSerializer.Serialize(bar);
        var copy = JsonSerializer.Deserialize<BarConfig>(json)!;

        Assert.Contains("\"mode\":\"Cycle\"", json);
        Assert.Equal(bar.Id, copy.Id);
        Assert.Equal("cid == 1001", copy.Condition);
        Assert.Equal(new BarPoint(12.5f, 40), copy.Placement.Position);
        Assert.Equal(new BarPoint(2, 6), copy.Layout.Spacing);
        Assert.Equal(3, copy.Layout.Columns);
        Assert.Equal(BarCommandMode.Cycle, copy.Items[0].Mode);
        Assert.Equal(1.5f, copy.Items[0].Icon!.Zoom);
        Assert.Equal(new BarPoint(0.1f, 0), copy.Items[0].Icon!.Offset);
        Assert.Equal(BarItemKind.Submenu, copy.Items[1].Kind);
        Assert.True(copy.Items[1].Submenu!.StayOpen);
        Assert.Equal("B", copy.Items[1].Submenu!.Items.Single().Label);
    }

    [Fact]
    public void Placement_Follows_The_Game_Window_Size() {
        var placement = new BarPlacement();
        placement.SetScreenPosition(new System.Numerics.Vector2(960, 270), System.Numerics.Vector2.Zero, new System.Numerics.Vector2(1920, 1080));

        Assert.Equal(new BarPoint(0.5f, 0.25f), placement.Relative);
        Assert.Equal(new BarPoint(960, 270), placement.Position);
        // the window resized: same place of the window
        Assert.Equal(new System.Numerics.Vector2(640, 180),
            placement.ScreenPosition(System.Numerics.Vector2.Zero, new System.Numerics.Vector2(1280, 720)));
        // a window not at the screen origin
        Assert.Equal(new System.Numerics.Vector2(1100, 280),
            placement.ScreenPosition(new System.Numerics.Vector2(100, 100), new System.Numerics.Vector2(2000, 720)));
    }

    [Fact]
    public void Placement_Without_Relative_Uses_Pixels() {
        var placement = new BarPlacement { Position = new BarPoint(300, 400) };
        Assert.Equal(new System.Numerics.Vector2(300, 400),
            placement.ScreenPosition(System.Numerics.Vector2.Zero, new System.Numerics.Vector2(1280, 720)));
    }

    // Configuration.Bars is saved and synced with Newtonsoft (the plugin config), not System.Text.Json
    [Fact]
    public void Model_Round_Trips_Through_The_Config_Serializer() {
        var bar = new BarConfig {
            Name = "Bar",
            Condition = "cid == 42",
            Placement = new BarPlacement { Position = new BarPoint(10, 20), Relative = new BarPoint(0.25f, 0.5f) },
            Layout = new BarLayout { Columns = 2, Spacing = new BarPoint(3, 5) },
            SubmenuDirection = BarSubmenuDirection.Left,
            Items = [
                new BarItem { Label = "A", Icon = new BarIcon { IconId = 7, Offset = new BarPoint(0.1f, 0.2f) }, Mode = BarCommandMode.Cycle },
                new BarItem { Kind = BarItemKind.Spacer, SpacerSize = new BarPoint(30, 0) },
                new BarItem { Kind = BarItemKind.Submenu, Submenu = new BarSubmenu { Direction = BarSubmenuDirection.Right, Items = [new BarItem { Label = "B" }] } },
            ],
        };

        var copy = new List<BarConfig> { bar }.JsonClone()!.Single();

        Assert.Equal(bar.Id, copy.Id);
        Assert.Equal("cid == 42", copy.Condition);
        Assert.Equal(new BarPoint(10, 20), copy.Placement.Position);
        Assert.Equal(new BarPoint(0.25f, 0.5f), copy.Placement.Relative);
        Assert.Equal(new BarPoint(3, 5), copy.Layout.Spacing);
        Assert.Equal(BarSubmenuDirection.Left, copy.SubmenuDirection);
        Assert.Equal(new BarPoint(0.1f, 0.2f), copy.Items[0].Icon!.Offset);
        Assert.Equal(BarCommandMode.Cycle, copy.Items[0].Mode);
        Assert.Equal(new BarPoint(30, 0), copy.Items[1].SpacerSize);
        Assert.Equal(BarSubmenuDirection.Right, copy.Items[2].Submenu!.Direction);
        Assert.Equal("B", copy.Items[2].Submenu!.Items.Single().Label);
    }
}
