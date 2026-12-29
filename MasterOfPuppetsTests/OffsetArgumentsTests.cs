using System.Linq;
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

    // through the chat, or from one client to another: what follows the first slash arrives as it was written
    [Theory]
    [InlineData("mopbr /mop move 1 1 1", 1)]
    [InlineData("mopbr /mop move \"1 1 1\"", 1)]
    [InlineData("mopbrn /mop move 1 1 1 90", 1)]
    [InlineData("mopbrc \"Character Name\" /mop move 1 1 1", 2)]
    [InlineData("mopbrg Group /mop move \"1 1 1\" 90", 2)]
    public void ReadsTheOffset_OfAForwardedCommand(string message, int commandIndex) {
        var forwarded = string.Join(" ", ArgumentParser.ParseChatArgs(message).Skip(commandIndex));
        Assert.StartsWith("/mop ", forwarded);

        Assert.True(OffsetArguments.TryParse(ArgumentParser.ParseCommandArgs(forwarded["/mop ".Length..]), out var offset, out var angle));

        Assert.Equal(Vector3.One, offset);
        Assert.Equal(message.EndsWith("90") ? 90f : null, angle);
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
