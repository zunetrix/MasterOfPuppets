using System.Numerics;

using MasterOfPuppets;
using MasterOfPuppets.Util;

using Xunit;

namespace MasterOfPuppetsTests;

public class OffsetArgumentsTests {
    [Theory]
    [InlineData("move 1 0 -4.5", null)]
    [InlineData("move \"1 0 -4.5\"", null)]
    [InlineData("move 1 0 -4.5 90", 90f)]
    [InlineData("move \"1 0 -4.5\" 90", 90f)]
    [InlineData("move \"1 0 -4.5\" other", null)]
    public void ReadsTheOffset_WithOrWithoutQuotes(string input, float? expectedAngle) {
        Assert.True(OffsetArguments.TryParse(ArgumentParser.ParseCommandArgs(input), out var offset, out var angle));

        Assert.Equal(new Vector3(1f, 0f, -4.5f), offset);
        Assert.Equal(expectedAngle, angle);
    }

    [Theory]
    [InlineData("move")]
    [InlineData("move 1")]
    [InlineData("move 1 0")]
    [InlineData("move \"1 0\" 4")]
    [InlineData("move 1 a 4")]
    [InlineData("move 1 0 4 east")]
    [InlineData("move 1 0 4 90 5")]
    [InlineData("move NaN 0 4")]
    public void RefusesAnythingElse(string input) =>
        Assert.False(OffsetArguments.TryParse(ArgumentParser.ParseCommandArgs(input), out _, out _));
}
