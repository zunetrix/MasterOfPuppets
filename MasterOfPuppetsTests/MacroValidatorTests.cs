using System.Collections.Generic;

using MasterOfPuppets;

using Xunit;

namespace MasterOfPuppetsTests;

public class MacroValidatorTests {
    private const string Loop = "/moppath \"$leader\" speed=$speed loop \"0 1\" \"1 0\"";
    private const string Once = "/moppath \"$leader\" \"0 1\" \"1 0\"";

    private static List<string> Validate(params string[] lines) {
        var macro = new Macro { Commands = [new Command(), new Command { Actions = string.Join("\n", lines) }] };
        return MacroValidator.Validate(macro, name => name is "moppath" or "mopwait" or "moploop");
    }

    [Fact]
    public void AcceptsAGoodMacro() =>
        Assert.Empty(Validate("$speed = 3", "/mopif target", "/clap", "/mopelse", "/mopwait 1", "/mopendif",
            "/moploopstart 2", "/mopif target /clap", "/moploopend", Once, Loop));

    [Theory]
    [InlineData("/mopelse", "Command 2: /mopelse without /mopif")]
    [InlineData("/mopfi", "Command 2: /mopfi without /mopif")]
    [InlineData("/mopif target", "Command 2: 1 /mopif without /mopendif")]
    [InlineData("/moploopend", "Command 2: /moploopend without /moploopstart")]
    [InlineData("/moploopstart", "Command 2: /moploopstart without /moploopend")]
    [InlineData("/MopWiat 1", "Command 2: unknown command /mopwiat (it would be sent to the chat as text)")]
    public void ReportsBlocksAndUnknownCommands(string line, string expected) =>
        Assert.Equal([expected], Validate(line));

    [Fact]
    public void ReportsAnUnknownCommandOnce() => Assert.Single(Validate("/mopwiat 1", "/mopwiat 2"));

    [Theory]
    [InlineData("/clap")]
    [InlineData("/moploop")]
    [InlineData(Once)]
    [InlineData(Loop)]
    public void ReportsWhatComesAfterALoopingPath(string after) {
        var problem = Assert.Single(Validate(Once, Loop, after, "/mopwait 1"));

        Assert.StartsWith($"Command 2: \"{after}\"", problem);
    }

    [Fact]
    public void ALoopingPathCanBeFollowedByComments() =>
        Assert.Empty(Validate(Loop, "# comment", "/* more", "/clap", "*/"));

    [Fact]
    public void ALoopingPathInOneBranch_LeavesTheOthers() =>
        Assert.Empty(Validate("/mopif target", Loop, "/mopelse", Loop, "/mopendif", "/clap"));

    [Fact]
    public void ALoopingPathInOneBranch_StopsTheRestOfIt() =>
        Assert.Single(Validate("/mopif target", Loop, "/mopif target", "/clap", "/mopendif", "/mopendif", "/clap"));

    [Fact]
    public void ALoopingPathWithACondition_LeavesTheRest() =>
        Assert.Empty(Validate("/mopif target " + Loop, "/clap"));

    [Fact]
    public void LoopInAName_IsNotTheOption() =>
        Assert.Empty(Validate("/moppath loop formation=\"my loop\"", "/clap"));
}
