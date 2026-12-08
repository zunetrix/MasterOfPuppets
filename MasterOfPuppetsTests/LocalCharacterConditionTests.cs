using System.Collections.Generic;

using MasterOfPuppets;

using Xunit;

namespace MasterOfPuppetsTests;

public class LocalCharacterConditionTests {
    private const ulong AlphaCid = 1001;
    private const ulong BetaCid = 1002;

    private static readonly List<CidGroup> Groups = [
        new CidGroup { Name = "Healers", Cids = [AlphaCid] },
        new CidGroup { Name = "Tanks and Healers", Cids = [AlphaCid, BetaCid] },
        new CidGroup { Name = "Tanks", Cids = [BetaCid] },
    ];

    private static readonly ConditionContext Alpha = new(AlphaCid, "Alpha Tester", "Twintania", Groups);
    private static readonly ConditionContext Miqote = new(BetaCid, "Y'shtola Rhul", "Lich", Groups);

    [Theory]
    [InlineData("char == \"Alpha Tester@Twintania\"", true)]
    [InlineData("char == \"alpha tester@twintania\"", true)]
    [InlineData("char == \"Alpha Tester\"", true)]
    [InlineData("character == \"Alpha Tester\"", true)]
    [InlineData("\"Alpha Tester@Twintania\" == char", true)]
    [InlineData("char == \"Alpha Tester@Lich\"", false)]
    [InlineData("char == \"Alpha\"", false)]
    [InlineData("char == \"Alpha Tester Two\"", false)]
    [InlineData("char != \"Alpha Tester@Twintania\"", false)]
    [InlineData("char != \"Beta Tester\"", true)]
    [InlineData("char == \"\"", false)]
    public void Char_Comparison_Is_Exact(string condition, bool expected) {
        Assert.Equal(expected, MacroConditionEvaluator.Evaluate(condition, Alpha));
    }

    [Theory]
    [InlineData("cid == 1001", true)]
    [InlineData("cid == \"1001\"", true)]
    [InlineData("CID == 1001", true)]
    [InlineData("1001 == cid", true)]
    [InlineData("cid == 1002", false)]
    [InlineData("cid == 100", false)]
    [InlineData("cid == 10010", false)]
    [InlineData("cid != 1002", true)]
    [InlineData("cid == abc", false)]
    [InlineData("cid == 1001 and ingroup \"Healers\"", true)]
    public void Cid_Comparison_Is_Exact(string condition, bool expected) {
        Assert.Equal(expected, MacroConditionEvaluator.Evaluate(condition, Alpha));
    }

    [Fact]
    public void Cid_Is_False_Without_Character() {
        Assert.False(MacroConditionEvaluator.Evaluate("cid == 0", ConditionContext.Empty));
    }

    [Theory]
    [InlineData("ingroup \"Healers\"", true)]
    [InlineData("ingroup healers", true)]
    [InlineData("ingroup \"Tanks\"", false)]
    [InlineData("ingroup \"Missing\"", false)]
    [InlineData("!ingroup \"Tanks\"", true)]
    [InlineData("not ingroup \"Healers\"", false)]
    [InlineData("ingroup \"Tanks and Healers\"", true)]
    [InlineData("ingroup \"Tanks\" or ingroup \"Healers\"", true)]
    [InlineData("ingroup \"Healers\" and char == \"Alpha Tester\"", true)]
    [InlineData("(ingroup \"Tanks\" || char == \"Alpha Tester\") && \"a\" != \"b\"", true)]
    public void InGroup_Checks_The_Local_Cid(string condition, bool expected) {
        Assert.Equal(expected, MacroConditionEvaluator.Evaluate(condition, Alpha));
    }

    [Fact]
    public void InGroup_Is_False_Without_Groups_Or_Character() {
        var noGroups = Alpha with { Groups = [] };
        Assert.False(MacroConditionEvaluator.Evaluate("ingroup \"Healers\"", noGroups));
        Assert.False(MacroConditionEvaluator.Evaluate("ingroup \"Healers\"", ConditionContext.Empty));
        Assert.False(MacroConditionEvaluator.Evaluate("char == \"Alpha Tester\"", ConditionContext.Empty));
    }

    [Theory]
    [InlineData("char == \"Y'shtola Rhul@Lich\"", true)]
    [InlineData("char == Y'shtola Rhul and ingroup \"Tanks\"", true)]
    [InlineData("char == Y'shtola Rhul and ingroup \"Healers\"", false)]
    public void Apostrophes_In_Names_Do_Not_Break_Splitting(string condition, bool expected) {
        Assert.Equal(expected, MacroConditionEvaluator.Evaluate(condition, Miqote));
    }
}

public class ConditionKeywordAliasTests {
    // Without the game loaded there is no player, target, party or combat. Before the aliases were
    // implemented these keywords fell through to "non-empty text is true" and were always true.
    [Theory]
    [InlineData("target")]
    [InlineData("has_target")]
    [InlineData("hast")]
    [InlineData("targetispc")]
    [InlineData("focustarget")]
    [InlineData("has_focustarget")]
    [InlineData("inbattle")]
    [InlineData("performing")]
    [InlineData("alive")]
    [InlineData("leader")]
    public void Positive_Aliases_Are_False_Without_Game_State(string keyword) {
        Assert.False(MacroConditionEvaluator.Evaluate(keyword, ConditionContext.Empty));
    }

    [Theory]
    [InlineData("no_target")]
    [InlineData("no_focustarget")]
    [InlineData("notperforming")]
    [InlineData("dead")]
    public void Negative_Aliases_Are_True_Without_Game_State(string keyword) {
        Assert.True(MacroConditionEvaluator.Evaluate(keyword, ConditionContext.Empty));
    }

    [Theory]
    [InlineData("target", "hastarget")]
    [InlineData("no_target", "notarget")]
    [InlineData("targetispc", "targetisplayer")]
    [InlineData("focustarget", "hasfocustarget")]
    [InlineData("inbattle", "incombat")]
    [InlineData("notincombat", "outcombat")]
    [InlineData("outofcombat", "outcombat")]
    [InlineData("performing", "isperforming")]
    [InlineData("alive", "isalive")]
    [InlineData("dead", "isdead")]
    [InlineData("leader", "isleader")]
    public void Alias_Matches_Its_Keyword(string alias, string keyword) {
        Assert.Equal(
            MacroConditionEvaluator.Evaluate(keyword, ConditionContext.Empty),
            MacroConditionEvaluator.Evaluate(alias, ConditionContext.Empty));
    }
}
