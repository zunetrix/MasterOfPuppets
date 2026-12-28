using Dalamud.Game.ClientState.Objects.Enums;

using MasterOfPuppets;

using Xunit;

public class InteractionRangeTests {
    [Theory]
    [InlineData(ObjectKind.EventNpc, 6.5f)]
    [InlineData(ObjectKind.EventObj, 4.1f)]
    [InlineData(ObjectKind.GatheringPoint, 3.5f)]
    public void GetReach_AddsTheBodies_AndKeepsAMargin(ObjectKind kind, float expected) {
        Assert.Equal(expected, InteractionRange.GetReach(kind, combinedRadius: 1f)!.Value, 3);
    }

    [Theory]
    [InlineData(ObjectKind.Pc)]
    [InlineData(ObjectKind.BattleNpc)]
    public void GetReach_IsNull_ForCharacters(ObjectKind kind) {
        Assert.Null(InteractionRange.GetReach(kind, combinedRadius: 1f));
    }

    [Theory]
    [InlineData("range", true)]
    [InlineData(" Range ", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("exact", false)]
    public void IsRangeOption_IsOffUnlessAsked(string? text, bool expected) {
        Assert.Equal(expected, InteractionRange.IsRangeOption(text));
    }
}
