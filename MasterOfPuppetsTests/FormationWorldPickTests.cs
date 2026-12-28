using System;
using System.Collections.Generic;
using System.Numerics;

using MasterOfPuppets;
using MasterOfPuppets.Formations;

using Xunit;

public class FormationWorldPickTests {
    private static Formation Sample(params ulong[] pointOne) => new() {
        Name = "Sample",
        Points = [
            new FormationPoint { Offset = new Vector3(1, 0, 1), Angle = 90, Cids = [.. pointOne] },
            new FormationPoint { Offset = new Vector3(3, 0, 1), Angle = 0, Cids = [2] },
            new FormationPoint { Offset = new Vector3(1, 0, 4), Angle = 0, GroupIds = ["Duo"] },
        ],
    };

    private static readonly List<CidGroup> Groups = [new CidGroup { Name = "Duo", Cids = [3, 4] }];

    [Fact]
    public void FreePointOne_IsForTheCaller_UnlessTheyHaveAPoint() {
        Assert.Equal(0, FormationWorldPick.GetAssignments(Sample(), Groups, 9)[9]);
        Assert.Equal(1, FormationWorldPick.GetAssignments(Sample(), Groups, 2)[2]);
        Assert.DoesNotContain(9ul, (IDictionary<ulong, int>)FormationWorldPick.GetAssignments(Sample(1), Groups, 9));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(1.2f)]
    [InlineData(-2.5f)]
    public void Payload_PlacesEveryoneLikeANormalExecution_WithPointOneOnTheClick(float facing) {
        var formation = Sample(1);
        var click = new Vector3(100, 5, -40);
        var frame = FormationMath.GetFormationFrameRotation(formation.Points[0], facing);
        var assignments = FormationWorldPick.GetAssignments(formation, Groups, 1);
        var payload = FormationWorldPick.BuildPayload(formation, assignments, click, frame);
        Assert.Equal(4, payload.Slots.Count);

        foreach (var slot in payload.Slots) {
            var (position, rotation) = FormationMath.ToMopWorld(
                new Vector3(slot.OffsetX, 0, slot.OffsetZ), slot.AngleDegrees,
                new Vector3(payload.AnchorX, payload.AnchorY, payload.AnchorZ), payload.AnchorRotation);
            var expected = FormationPointMovement.BuildAnchoredWorldMove(formation, assignments[slot.Cid], 0, click, frame)!.Value;
            Assert.True(Vector3.Distance(expected.Position, position) < 0.001f);
            Assert.Equal(expected.Rotation, rotation, 3);
            if (slot.Cid == 1) {
                Assert.True(Vector3.Distance(click, position) < 0.001f);
                Assert.Equal(facing, rotation, 3);
            }
        }
    }

    [Fact]
    public void Resize_ChangesTheMainDistance_AndKeepsTheProportions() {
        var line = new AutoFormationShape { Type = FormationShapeType.Line, Spacing = 2f, Radius = 5f };
        line.Resize(1, fine: false);
        Assert.Equal((2.25f, 5f), (line.Spacing, line.Radius));

        var circle = new AutoFormationShape { Type = FormationShapeType.Circle, Radius = 5f, Spacing = 2f };
        circle.Resize(-1, fine: true);
        Assert.Equal((4.9f, 2f), (circle.Radius, circle.Spacing));

        var star = new AutoFormationShape { Type = FormationShapeType.Star, Radius = 4f, Radius2 = 2f };
        star.Resize(2, fine: false);
        Assert.Equal((5f, 2.5f), (star.Radius, star.Radius2));

        var spiral = new AutoFormationShape { Type = FormationShapeType.Spiral, Radius = 4f, Radius2 = 3f };
        spiral.Resize(1, fine: false);
        Assert.Equal((4.5f, 3f), (spiral.Radius, spiral.Radius2)); // Radius2 = number of turns
    }

    [Fact]
    public void Resize_StopsAtTheLimits() {
        foreach (var type in Enum.GetValues<FormationShapeType>()) {
            var shape = AutoFormationShape.DefaultsFor(type);
            shape.Resize(-1000, fine: false);
            Assert.True(shape.Radius > 0f && shape.Width > 0f && shape.Spacing > 0f, type.ToString());
        }
    }
}
