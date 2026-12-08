using System;
using System.Collections.Generic;
using System.Linq;

using MasterOfPuppets;
using MasterOfPuppets.Bars;

using ZuneCommon.Bars;

using Xunit;

namespace MasterOfPuppetsTests;

public class BarConditionRowsTests {
    private static readonly IReadOnlyList<BarConditionKind> Kinds = CreateCatalog().Kinds;

    private static MopBarConditionCatalog CreateCatalog() {
        var characters = new List<Character> { new() { Cid = 1001, Name = "Alpha Tester@Twintania" } };
        var groups = new List<CidGroup> { new() { Name = "Tanks and Healers", Cids = [1001] } };
        return new MopBarConditionCatalog(() => characters, () => groups);
    }

    [Theory]
    [InlineData("cid == 1001")]
    [InlineData("ingroup \"Tanks and Healers\"")]
    [InlineData("job == \"WHM\"")]
    [InlineData("incombat")]
    [InlineData("not incombat")]
    [InlineData("cid == 1001 and incombat")]
    [InlineData("cid == 1001 or ingroup \"Tanks and Healers\" or not isleader")]
    [InlineData("target == \"Striking Dummy\"")]
    [InlineData("visible \"Y'shtola Rhul\"")]
    public void Builder_Reads_Back_What_It_Writes(string expression) {
        Assert.True(BarConditionRows.TryParse(expression, Kinds, out var rows));
        Assert.Equal(expression, rows.Format(Kinds));
    }

    [Theory]
    [InlineData("inbattle", "incombat")]
    [InlineData("!incombat && leader", "not incombat and isleader")]
    [InlineData("cid == \"1001\"", "cid == 1001")]
    [InlineData("job == WHM", "job == \"WHM\"")]
    public void Aliases_Are_Read_And_Written_In_Canonical_Form(string expression, string canonical) {
        Assert.True(BarConditionRows.TryParse(expression, Kinds, out var rows));
        Assert.Equal(canonical, rows.Format(Kinds));
    }

    [Theory]
    [InlineData("cid == 1001 and incombat or inparty")] // mixed and/or
    [InlineData("(incombat or inparty) and isleader")]  // parentheses
    [InlineData("me == \"Alpha\"")]                     // no kind reads it
    public void Expressions_The_Builder_Cannot_Show_Stay_Text(string expression) {
        Assert.False(BarConditionRows.TryParse(expression, Kinds, out _));
    }

    [Fact]
    public void Empty_Expression_Is_No_Rows() {
        Assert.True(BarConditionRows.TryParse("  ", Kinds, out var rows));
        Assert.Empty(rows.Rows);
        Assert.Equal(string.Empty, rows.Format(Kinds));
    }

    [Fact]
    public void Rows_Keep_Kind_Value_And_Not() {
        Assert.True(BarConditionRows.TryParse("not cid == 1001 or ingroup \"Tanks and Healers\"", Kinds, out var rows));
        Assert.Equal(BarConditionJoin.Any, rows.Join);
        Assert.Equal(("character", "1001", true), (rows.Rows[0].KindId, rows.Rows[0].Value, rows.Rows[0].Not));
        Assert.Equal(("group", "Tanks and Healers", false), (rows.Rows[1].KindId, rows.Rows[1].Value, rows.Rows[1].Not));
    }

    [Fact]
    public void Character_Values_Come_From_The_Configuration() {
        var character = Kinds.Single(k => k.Id == "character");
        var value = Assert.Single(character.Values!());
        Assert.Equal(("1001", "Alpha Tester@Twintania"), (value.Value, value.Label));
    }

    [Fact]
    public void Builder_Output_Evaluates_With_The_Mop_Evaluator() {
        var context = new ConditionContext(1001, "Alpha Tester", "Twintania", [new CidGroup { Name = "Tanks and Healers", Cids = [1001] }]);
        var rows = new BarConditionRows { Join = BarConditionJoin.All };
        rows.Rows.Add(new BarConditionRow { KindId = "character", Value = "1001" });
        rows.Rows.Add(new BarConditionRow { KindId = "group", Value = "Tanks and Healers" });

        Assert.True(MacroConditionEvaluator.Evaluate(rows.Format(Kinds), context));
        rows.Rows[0].Not = true;
        Assert.False(MacroConditionEvaluator.Evaluate(rows.Format(Kinds), context));
    }
}

public class BarTreeTests {
    private static (List<BarConfig> Bars, BarItem A, BarItem B, BarItem Sub, BarItem C) Sample() {
        var a = new BarItem { Label = "A" };
        var b = new BarItem { Label = "B" };
        var c = new BarItem { Label = "C" };
        var sub = new BarItem { Kind = BarItemKind.Submenu, Label = "Sub", Submenu = new BarSubmenu { Items = [c] } };
        var bars = new List<BarConfig> {
            new() { Name = "One", Items = [a, b, sub] },
            new() { Name = "Two" },
        };
        return (bars, a, b, sub, c);
    }

    private static string Labels(IEnumerable<BarItem> items) => string.Join(",", items.Select(i => i.Label));

    [Fact]
    public void Finds_Items_In_Submenus() {
        var (bars, _, _, sub, c) = Sample();
        var location = BarTree.Find(bars, c.Id)!.Value;
        Assert.Same(sub, location.Parent);
        Assert.Same(bars[0], location.Bar);
        Assert.Equal(0, location.Index);
    }

    [Fact]
    public void Moves_Before_And_After() {
        var (bars, a, b, _, _) = Sample();
        Assert.True(BarTree.MoveItem(bars, a.Id, bars[0].Id, b.Id, BarDropPlace.After));
        Assert.Equal("B,A,Sub", Labels(bars[0].Items));
        Assert.True(BarTree.MoveItem(bars, a.Id, bars[0].Id, b.Id, BarDropPlace.Before));
        Assert.Equal("A,B,Sub", Labels(bars[0].Items));
    }

    [Fact]
    public void Moves_Into_A_Submenu_And_Out_Of_It() {
        var (bars, a, b, sub, c) = Sample();
        Assert.True(BarTree.MoveItem(bars, a.Id, bars[0].Id, sub.Id, BarDropPlace.Into));
        Assert.Equal("C,A", Labels(sub.Submenu!.Items));
        Assert.True(BarTree.MoveItem(bars, c.Id, bars[0].Id, b.Id, BarDropPlace.Before));
        Assert.Equal("C,B,Sub", Labels(bars[0].Items));
    }

    [Fact]
    public void Moving_Into_A_Button_Makes_It_A_Submenu() {
        var (bars, a, b, _, _) = Sample();
        Assert.True(BarTree.MoveItem(bars, b.Id, bars[0].Id, a.Id, BarDropPlace.Into));
        Assert.Equal(BarItemKind.Submenu, a.Kind);
        Assert.Equal("B", Labels(a.Submenu!.Items));
    }

    [Fact]
    public void Moves_To_Another_Bar() {
        var (bars, a, _, _, _) = Sample();
        Assert.True(BarTree.MoveItem(bars, a.Id, bars[1].Id, null, BarDropPlace.Into));
        Assert.Equal("A", Labels(bars[1].Items));
        Assert.Equal("B,Sub", Labels(bars[0].Items));
    }

    [Fact]
    public void Refuses_To_Move_A_Submenu_Into_Itself() {
        var (bars, _, _, sub, c) = Sample();
        Assert.False(BarTree.MoveItem(bars, sub.Id, bars[0].Id, c.Id, BarDropPlace.Into));
        Assert.False(BarTree.MoveItem(bars, sub.Id, bars[0].Id, sub.Id, BarDropPlace.Into));
        Assert.Equal("A,B,Sub", Labels(bars[0].Items));
        Assert.Equal("C", Labels(sub.Submenu!.Items));
    }

    [Fact]
    public void Moves_Bars() {
        var (bars, _, _, _, _) = Sample();
        Assert.True(BarTree.MoveBar(bars, bars[0].Id, bars[1].Id, BarDropPlace.After));
        Assert.Equal("Two,One", string.Join(",", bars.Select(b => b.Name)));
    }

    [Fact]
    public void Clone_Copies_Deeply_With_New_Ids() {
        var (_, _, _, sub, c) = Sample();
        var copy = BarTree.Clone(sub);
        Assert.NotEqual(sub.Id, copy.Id);
        var copiedChild = Assert.Single(copy.Submenu!.Items);
        Assert.NotEqual(c.Id, copiedChild.Id);
        Assert.Equal("C", copiedChild.Label);
        copiedChild.Label = "changed";
        Assert.Equal("C", c.Label);
    }
}
