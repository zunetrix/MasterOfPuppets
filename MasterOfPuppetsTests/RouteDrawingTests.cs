using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using MasterOfPuppets;
using MasterOfPuppets.Formations;
using MasterOfPuppets.Movement;

using Xunit;

public class RouteDrawingTests {
    private static void Stroke(RouteDrawing drawing, params Vector3[] positions) {
        drawing.BeginStroke(positions[0]);
        foreach (var position in positions.Skip(1))
            drawing.ContinueStroke(position);
        drawing.EndStroke();
    }

    private static IEnumerable<Vector3> Line(float length) =>
        Enumerable.Range(0, (int)(length / 0.1f) + 1).Select(i => new Vector3(i * 0.1f, 0f, 0f));

    [Fact]
    public void Undo_RemovesAWholeStroke() {
        var drawing = new RouteDrawing();
        Stroke(drawing, new Vector3(-3f, 0f, 0f));
        Stroke(drawing, [.. Line(4f), new Vector3(4f, 0f, 4f)]);
        Assert.Equal(4, drawing.Points.Count); // the click, and the corner with its two ends
        drawing.Undo();
        Assert.Equal(new Vector3(-3f, 0f, 0f), Assert.Single(drawing.Points));
        drawing.Undo();
        drawing.Undo();
        Assert.Empty(drawing.Points);
    }

    [Fact]
    public void AClickOnTheLastPoint_AddsNothingToUndo() {
        var drawing = new RouteDrawing();
        Stroke(drawing, Vector3.Zero);
        Stroke(drawing, new Vector3(0.1f, 0f, 0f));
        Assert.Single(drawing.Points);
        drawing.Undo();
        Assert.Empty(drawing.Points);
    }

    [Fact]
    public void Freehand_StaysCloseToTheStroke_WithFewPoints() {
        var circle = Enumerable.Range(0, 300).Select(i => 5f * new Vector3(MathF.Cos(i * 0.02f), 0f, MathF.Sin(i * 0.02f))).ToArray();
        var drawing = new RouteDrawing();
        Stroke(drawing, circle);
        Assert.InRange(drawing.Points.Count, 8, 40);
        foreach (var position in circle)
            Assert.True(drawing.Points.Zip(drawing.Points.Skip(1)).Min(leg => RouteEditing.DistanceToSegment(position, leg.First, leg.Second)) < 0.35f);
    }

    [Fact]
    public void Drawing_NeverGoesOverTheLimit() {
        var random = new Random(1);
        var drawing = new RouteDrawing();
        for (var stroke = 0; stroke < 5; stroke++)
            Stroke(drawing, Enumerable.Range(0, 400).Select(_ => new Vector3(random.NextSingle() * 20f, 0f, random.NextSingle() * 20f)).ToArray());
        Assert.InRange(drawing.Points.Count, 2, RouteDrawing.MaxPoints);

        while (!drawing.IsFull)
            Stroke(drawing, new Vector3(drawing.Points.Count * 2f, 0f, 50f));
        Stroke(drawing, new Vector3(-50f, 0f, 0f));
        Assert.Equal(RouteDrawing.MaxPoints, drawing.Points.Count);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(7)]
    [InlineData(50)]
    public void BuildRoute_SpreadsTheCharactersEvenly(int characters) {
        Vector3[] square = [new(2, 0, 2), new(6, 0, 2), new(6, 0, 6), new(2, 0, 6)];
        var starts = Enumerable.Range(1, characters).Select(cid => new FormationPoint { Cids = [(ulong)cid] })
            .Append(new FormationPoint()); // a free point gives no start
        var route = RouteDrawing.BuildRoute(square, new FormationPoint { Offset = new(9, 0, 9), Cids = [99] }, starts);

        Assert.Equal((Vector3.Zero, 99ul), (route.Points[0].Offset, route.Points[0].Cids.Single()));
        // the square is still there, in order
        Assert.Equal(square, route.Points.Skip(1).Select(p => p.Offset).Where(square.Contains));

        var travelled = 0f;
        var found = new List<(ulong Cid, float At)>();
        for (var i = 1; i < route.Points.Count; i++) {
            if (i > 1)
                travelled += Vector3.Distance(route.Points[i - 1].Offset, route.Points[i].Offset);
            if (route.Points[i].Cids.Count > 0)
                found.Add((route.Points[i].Cids.Single(), travelled));
        }
        Assert.Equal(Enumerable.Range(1, characters).Select(cid => (ulong)cid), found.Select(f => f.Cid));
        for (var i = 0; i < found.Count; i++)
            Assert.InRange(found[i].At, i * 16f / characters - 0.06f, i * 16f / characters + 0.06f);
    }

    [Fact]
    public void ADrawnRoute_GeneratesOnePathPerCharacter() {
        var route = RouteDrawing.BuildRoute(
            [new(0, 0, 2), new(2, 0, 0), new(0, 0, -2)],
            new FormationPoint { Cids = [99] },
            [new FormationPoint { Cids = [1] }, new FormationPoint { Cids = [2] }]);
        var macro = FormationMacroGenerator.GenerateLoopMacro(route, new FormationMacroGeneratorOptions {
            UsePathCommand = true,
            OriginReference = "Me",
            TransformRelativeMovesByOriginRotation = true,
            EmitRelativeMoveFacing = true,
        });
        Assert.Equal([1ul, 2ul], macro.Commands.Select(c => c.Cids.Single()));
        foreach (var command in macro.Commands) {
            Assert.True(MovementPath.TryParse(command.Actions["/moppath ".Length..], out var origin, out var path, out _));
            Assert.Equal(("Me", true, route.Points.Count - 1), (origin, path!.Loop, path.Points.Count));
        }
    }
}
