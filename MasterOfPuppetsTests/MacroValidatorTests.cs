using System.Collections.Generic;
using System.Linq;

using MasterOfPuppets;

using Xunit;

namespace MasterOfPuppetsTests;

public class MacroValidatorTests {
    private const string Loop = "/moppath \"$leader\" speed=$speed loop \"0 1\" \"1 0\"";
    private const string Once = "/moppath \"$leader\" \"0 1\" \"1 0\"";

    private static List<string> Validate(params string[] lines) {
        var macro = new Macro { Commands = [new Command(), new Command { Actions = string.Join("\n", lines) }] };
        return MacroValidator.Validate(macro, name => name is "mop" or "moppath" or "mopwait" or "moploop" or "mopformationmove" or "mopformationgoto")
            .Select(problem => $"{(problem.IsError ? "Error" : "Warning")} {problem.Text}").ToList();
    }

    [Fact]
    public void AcceptsAGoodMacro() =>
        Assert.Empty(Validate("$speed = 3", "/mopif target", "/clap", "/mopelse", "/mopwait 1", "/mopendif",
            "/moploopstart 2", "/mopif target /clap", "/moploopend", Once, Loop));

    [Theory]
    [InlineData("/mopelse", "Warning Command 2: /mopelse without /mopif")]
    [InlineData("/mopfi", "Warning Command 2: /mopfi without /mopif")]
    [InlineData("/mopif target", "Warning Command 2: 1 /mopif without /mopendif")]
    [InlineData("/moploopend", "Warning Command 2: /moploopend without /moploopstart")]
    [InlineData("/moploopstart", "Warning Command 2: /moploopstart without /moploopend")]
    [InlineData("/MopWiat 1", "Warning Command 2: unknown command /mopwiat (it would be sent to the chat as text)")]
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

        Assert.StartsWith($"Warning Command 2: \"{after}\"", problem);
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

    [Theory]
    [InlineData("/moploop", "/clap", "/moploop")]
    [InlineData("/moploopstart 2", "/moploopstart 3", "/moploopend", "/moploopend")]
    [InlineData("/clap", "/mop run \"Other\"")]
    public void StopsTheSave(params string[] lines) => Assert.StartsWith("Error Command 2: ", Assert.Single(Validate(lines)));

    [Fact]
    public void ReportsWhatComesAfterMopLoop() =>
        Assert.Equal(["Warning Command 2: \"/clap\" never runs, because it comes after /moploop"], Validate("/moploop 3", "/clap"));

    [Fact]
    public void AcceptsTheLoopsThatWork() {
        Assert.Empty(Validate("/moploopstart 2", "/clap", "/moploopend", "/moploopstart 3", "/clap", "/moploopend", "/moploop"));
        Assert.Empty(Validate("/mopif target", "/moploop 2", "/mopelse", "/moploop", "/mopendif"));
        Assert.Empty(Validate("/mop runqueue"));
    }

    [Fact]
    public void AllowsRun_WhenAsked() =>
        Assert.Empty(MacroValidator.Validate(new Macro { Commands = [new Command { Actions = "/mop run 1" }] }, allowRun: true));

    [Fact]
    public void ReportsVariables() {
        var macro = new Macro { Variables = "# comment\n$a = 1\n/* $b = 2\n old */\n$c = \"\"\nd = 4\n$e =" };

        var problems = MacroValidator.Validate(macro);

        Assert.Equal(2, problems.Count);
        Assert.All(problems, problem => Assert.True(problem.IsError));
        Assert.StartsWith("Variables: \"d = 4\"", problems[0].Text);
        Assert.StartsWith("Variables: \"$e =\"", problems[1].Text);
    }

    [Theory]
    [InlineData("/mopformationmove \"My F\" forward 1 0 continuous target", "continuous")]
    [InlineData("/mopformationmove \"My F\" backward 1 0 forward", "forward")]
    [InlineData("/mopformationgoto \"My F\" 2 continuous", "continuous")]
    [InlineData("/mop formation \"My F\" target continuous", "continuous")]
    public void SuggestsSomethingBetterThanAnOldMode_Once(string line, string mode) =>
        Assert.StartsWith($"Warning Command 2: the movement mode \"{mode}\"", Assert.Single(Validate(line, line)));

    [Theory]
    [InlineData("/mopformationmove \"My F\" forward 1 0 precise")]
    [InlineData("/mopformationmove \"My F\" forward")]
    [InlineData("/mopformationgoto \"continuous\" 2 natural")]
    [InlineData("/mop formation \"continuous\"")]
    public void AcceptsTheOtherModes(string line) => Assert.Empty(Validate(line));
}
