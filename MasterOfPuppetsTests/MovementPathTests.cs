using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using MasterOfPuppets;
using MasterOfPuppets.Formations;
using MasterOfPuppets.Movement;

using Xunit;

public class MovementPathTests {
    private static MovementPath Circle(int count, float radius, float speed, bool loop = true) =>
        new(Enumerable.Range(0, count)
            .Select(i => new MovementPathPoint(new Vector2(MathF.Sin(i * MathF.Tau / count), MathF.Cos(i * MathF.Tau / count)) * radius))
            .ToList(), speed, loop);

    [Fact]
    public void Parse_ReadsOptionsAndPoints_AndWritesThemBack() {
        const string args = "\"Some One@World\" speed=3 loop face \"0.00 2.00 180.00\" \"2.00 0.00 -90.00\"";
        Assert.True(PathCommand.TryParse(args, out var command, out _));
        Assert.Equal(("Some One@World", PathOriginKind.Named), (command!.Origin, command.OriginKind));
        var path = command.ToPath();
        Assert.Equal(3f, path.Speed);
        Assert.True(path.Loop);
        Assert.True(path.KeepFacing);
        Assert.Equal(new MovementPathPoint(new Vector2(2, 0), -90f), path.Points[1]);
        Assert.Equal("/moppath " + args, path.ToCommand(command.Origin));
    }

    [Theory]
    [InlineData("")]
    [InlineData("\"Name\" \"0 1\"")]
    [InlineData("\"Name\" \"0 1\" \"2\"")]
    [InlineData("\"Name\" speed=fast \"0 1\" \"2 3\"")]
    [InlineData("\"Name\" speed=0 \"0 1\" \"2 3\"")]
    [InlineData("\"Name\" face \"0 1 90\" \"2 3\"")]
    [InlineData("\"Name\" \"0 1\" \"NaN 3\"")]
    [InlineData("\"Name\" formation=\"\"")]
    [InlineData("\"Name\" formation=Circle \"0 1\" \"2 3\"")]
    [InlineData("\"Name\" formation=Circle stride=0")]
    [InlineData("\"Name\" backward \"0 1\" \"2 3\"")]
    public void Parse_RejectsInvalidArguments(string args) {
        Assert.False(PathCommand.TryParse(args, out var command, out var error));
        Assert.Null(command);
        Assert.NotEmpty(error);
    }

    [Fact]
    public void Parse_ReadsAFormation() {
        Assert.True(PathCommand.TryParse("ftarget speed=2 loop turn formation=\"My Circle\" stride=3 backward", out var command, out _));
        Assert.Equal((PathOriginKind.FocusTarget, "My Circle", 3, true, true), (command!.OriginKind, command.FormationName, command.Stride, command.Backward, command.Turn));
        Assert.True(PathCommand.TryParse("\"<t>\" formation=Circle", out command, out _));
        Assert.Equal((PathOriginKind.Target, "Circle"), (command!.OriginKind, command.FormationName));
    }

    // point 1 in the middle, the others 2y to the south, east and north of it
    private static Formation Triangle() => new() {
        Points = new Vector3[] { new(5, 0, 5), new(5, 0, 7), new(7, 0, 5), new(5, 0, 3) }
            .Select((offset, i) => new FormationPoint { Offset = offset, Angle = i * 10f }).ToList(),
    };

    [Theory]
    [InlineData(1, 1, false, 0f, new[] { 0f, 2f, 2f, 0f, 0f, -2f })]
    [InlineData(2, 1, true, 0f, new[] { 2f, 0f, 0f, 2f, 0f, -2f })]
    [InlineData(1, 2, false, 0f, new[] { 0f, 2f, 0f, -2f, 2f, 0f })]
    [InlineData(1, 1, false, MathF.PI / 2, new[] { 2f, 0f, 0f, -2f, -2f, 0f })] // the anchor faces east: south becomes east
    public void AFormation_IsAPathFromEachCharactersPoint(int start, int stride, bool backward, float rotation, float[] expected) {
        var points = FormationPath.BuildPathPoints(Triangle(), 0, start, stride, backward, rotation);
        Assert.Equal(expected.Length / 2, points.Count);
        for (var i = 0; i < points.Count; i++)
            Assert.True(Vector2.Distance(new Vector2(expected[i * 2], expected[i * 2 + 1]), points[i].Offset) < 0.001f, $"{i}: {points[i].Offset}");
        Assert.Equal(start * 10f + rotation * Angle.RadToDeg, points[0].FacingDegrees!.Value, 0.01f);
    }

    [Fact]
    public void Sample_RunsAtConstantSpeed_AndLoopsBackToTheStart() {
        var path = new MovementPath([new(Vector2.Zero, 170f), new(new Vector2(4, 0), -170f), new(new Vector2(4, 0)), new(new Vector2(4, 4))], 2f, loop: true);
        Assert.Equal(4 + 4 + MathF.Sqrt(32), path.Length, 3);
        Assert.Equal(new Vector2(2, 0), path.SampleAt(1).Offset);
        Assert.Equal(180f, path.SampleAt(1).FacingDegrees!.Value, 2); // the short way round
        Assert.Equal(new Vector2(4, 2), path.SampleAt(3).Offset);
        var lap = path.Length / 2d;
        Assert.True(Vector2.Distance(path.SampleAt(1).Offset, path.SampleAt(1 + lap).Offset) < 0.001f);
        Assert.False(path.IsFinished(1000));
    }

    [Fact]
    public void Sample_OpenPath_EndsAtTheLastPoint() {
        var path = new MovementPath([new(Vector2.Zero), new(new Vector2(4, 0))], 2f);
        Assert.False(path.IsFinished(1.9));
        Assert.True(path.IsFinished(2));
        Assert.Equal(new Vector2(4, 0), path.SampleAt(50).Offset);
    }

    /// <summary>Walks a point like the game would: the input applied one frame late.</summary>
    /// <param name="analog">False = the game moves at full walk or run speed whatever the input strength.</param>
    private static (float MaxError, float Stopped, float Speed) Simulate(
        MovementPath path, int fps, Func<float, Vector3> origin, bool analog = true, float settleSeconds = 1.5f, Func<float, bool>? walking = null,
        Func<float, float>? turn = null) {
        var follower = new PathFollower(path);
        var frame = 1f / fps;
        var position = origin(0) + new Vector3(0, 0, 4);
        var pending = Vector2.Zero;
        float maxError = 0, travelled = 0;
        int stopped = 0, counted = 0;
        for (var i = 0; i < fps * 12; i++) {
            var step = follower.Step(position, origin(i * frame), (long)(i * frame * 1000), frame, walking?.Invoke(i * frame) ?? false, turn?.Invoke(i * frame) ?? 0f);
            var before = position;
            position += new Vector3(pending.X, 0, pending.Y) * frame;
            var max = step.Walk ? MovementPlanner.WalkSpeed : MovementPlanner.RunSpeed;
            pending = step.Velocity == Vector2.Zero
                ? Vector2.Zero
                : Vector2.Normalize(step.Velocity) * max * (analog ? step.InputScale : 1f);
            if (i * frame < settleSeconds)
                continue;
            counted++;
            travelled += Vector3.Distance(before, position);
            if (before == position)
                stopped++;
            maxError = MathF.Max(maxError, Vector3.Distance(before, step.Position));
        }
        return (maxError, stopped / (float)counted, travelled / (counted * frame));
    }

    [Theory]
    [InlineData(20)]
    [InlineData(60)]
    [InlineData(144)]
    public void Follow_KeepsPaceWithoutStopping(int fps) {
        var (error, stopped, speed) = Simulate(Circle(7, 2f, 3f), fps, _ => Vector3.Zero);
        Assert.InRange(error, 0f, 0.35f);
        Assert.Equal(0f, stopped);
        Assert.InRange(speed, 2.6f, 3.2f);
    }

    [Fact]
    public void Follow_KeepsPace_EvenIfTheGameIgnoresTheInputStrength() {
        var (error, _, speed) = Simulate(Circle(7, 2f, 3f), 60, _ => Vector3.Zero, analog: false);
        Assert.InRange(error, 0f, 0.8f);
        Assert.InRange(speed, 2.5f, 3.6f);
    }

    [Fact]
    public void Follow_GoesAlongWithALeaderThatWalks() {
        var (error, _, _) = Simulate(Circle(16, 2f, 2f), 60, t => new Vector3(t * MovementPlanner.WalkSpeed, 0, 0));
        Assert.InRange(error, 0f, 0.5f);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(60)]
    public void Follow_TurnsWithTheLeader(int fps) {
        var (error, stopped, _) = Simulate(Circle(7, 3f, 2f), fps, _ => Vector3.Zero, turn: t => t * 0.8f);
        Assert.InRange(error, 0f, 0.35f);
        Assert.Equal(0f, stopped);
    }

    [Fact]
    public void ATurnedPath_EndsWhereTheLeaderFaces() {
        var follower = new PathFollower(new MovementPath([new(new Vector2(0, 1), 0f), new(new Vector2(0, 3), 180f)], 4f));
        PathStep step = default;
        for (var i = 0; i <= 180; i++) // the leader turns from south to east at once, half a second later
            step = follower.Step(Vector3.Zero, new Vector3(10, 0, 0), i * 1000 / 60, 1f / 60, turn: i < 30 ? 0f : MathF.PI / 2);
        Assert.True(step.Finished);
        Assert.True(Vector3.Distance(new Vector3(13, 0, 0), step.Position) < 0.01f, $"{step.Position}");
        Assert.Equal(270f, step.FacingDegrees!.Value, 0.1f);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(4f)] // turned on midway
    public void Follow_GoesAtWalkingPace_WhenTheUserWalks(float fromSeconds) {
        var (error, stopped, speed) = Simulate(
            Circle(7, 2f, 5f), 60, _ => Vector3.Zero, settleSeconds: fromSeconds + 3f, walking: t => t >= fromSeconds);
        Assert.InRange(error, 0f, 0.35f);
        Assert.Equal(0f, stopped);
        Assert.InRange(speed, 1.8f, MovementPlanner.WalkSpeed);
    }

    [Fact]
    public void WalkOverride_KeepsTheUsersChoice() {
        var game = false;
        var walk = new WalkOverride(() => game, value => game = value);

        walk.Apply(false);
        game = !game; // the walk key, midway
        Assert.True(walk.UserWalking);
        walk.Apply(false);
        Assert.False(game);
        walk.Release();
        Assert.True(game);

        walk.Apply(true);
        walk.UserWalking = false; // the command, midway
        walk.Apply(true);
        walk.Release();
        Assert.False(game);

        walk.Apply(true); // walks by itself on a slow stretch: the key still turns the user's setting on
        game = !game;
        Assert.True(walk.UserWalking);
        walk.Release();
        Assert.True(game);
    }

    [Fact]
    public void Convert_KeepsThePaceOfTheWaits() {
        const string macro = """
            $character="Some One"
            /mopmoverelativeto 0 0 0 "$character"
            /mopwait 0.10
            /mopmoverelativeto 3 0 0 "$character" 90
            /mopwait 0.10
            /moploop
            """;
        Assert.True(MacroPathConverter.TryConvert(macro, 0.5, out var converted));
        // 6y there and back in 2 x 0.6s
        Assert.Equal("$character=\"Some One\"\n/moppath \"$character\" speed=5 loop \"0.00 0.00\" \"3.00 0.00 90.00\"", converted);
    }

    [Theory]
    [InlineData("/mopmoverelativeto 0 0 0 \"A\"\n/ac Sprint\n/mopmoverelativeto 3 0 0 \"A\"")]
    [InlineData("/mopmoverelativeto 0 0 0 \"A\"\n/mopmoverelativeto 3 0 0 \"B\"")]
    [InlineData("/mopmoverelativeto $x 0 0 \"A\"\n/mopmoverelativeto 3 0 0 \"A\"")]
    [InlineData("/mopmoverelativeto 0 0 0 \"A\"\n/mopmoverelativeto 3 0 0 \"A\"\n/moploop 3")]
    [InlineData("/mopmoverelativeto 0 0 0 \"A\"\n/mopwait 1\n/moploop")]
    [InlineData("")]
    public void Convert_LeavesOtherCommandsAlone(string macro) =>
        Assert.False(MacroPathConverter.TryConvert(macro, 0.5, out _));

    [Fact]
    public void Generator_WritesOnePathPerCharacter() {
        var formation = new Formation {
            Points = [
                new FormationPoint { Offset = Vector3.Zero, Cids = [1] },
                new FormationPoint { Offset = new Vector3(2, 0, 0), Cids = [2] },
                new FormationPoint { Offset = new Vector3(0, 0, 2), Cids = [3] },
            ],
        };
        var macro = FormationMacroGenerator.GenerateLoopMacro(formation, new FormationMacroGeneratorOptions {
            OriginReference = "Leader", UsePathCommand = true, TravelSecondsPerUnit = 0.25f,
        });
        Assert.Equal(2, macro.Commands.Count);
        Assert.Equal("/moppath \"Leader\" speed=4 loop \"2.00 0.00\" \"0.00 2.00\"", macro.Commands[0].Actions);
        Assert.Equal("/moppath \"Leader\" speed=4 loop \"0.00 2.00\" \"2.00 0.00\"", macro.Commands[1].Actions);
    }
}
