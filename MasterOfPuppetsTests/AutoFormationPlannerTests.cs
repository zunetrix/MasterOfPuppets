using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using MasterOfPuppets;
using MasterOfPuppets.Formations;

using Xunit;

public class AutoFormationPlannerTests {
    private static readonly AutoFormationShape Circle4 = new() { Type = FormationShapeType.Circle, Radius = 2f, FaceMode = FormationShapeFaceMode.Inward };

    [Fact]
    public void Assignment_Finds_Minimum_Total_Cost() {
        var cost = new float[,] {
            { 4, 1, 3 },
            { 2, 0, 5 },
            { 3, 2, 2 },
        };

        var result = AutoFormationAssignment.Solve(cost);

        Assert.Equal([1, 0, 2], result);
    }

    [Fact]
    public void Assignment_With_More_Columns_Gives_Every_Row_A_Column() {
        var cost = new float[,] {
            { 9, 1, 9 },
            { 9, 9, 1 },
        };

        Assert.Equal([1, 2], AutoFormationAssignment.Solve(cost));
    }

    [Fact]
    public void Assignment_With_More_Rows_Leaves_The_Costliest_Without_Column() {
        var cost = new float[,] {
            { 1, 9 },
            { 9, 1 },
            { 5, 5 },
        };

        Assert.Equal([0, 1, -1], AutoFormationAssignment.Solve(cost));
    }

    [Fact]
    public void Shape_Is_Centered_On_The_Anchor() {
        var points = AutoFormationPlanner.GenerateShape(Circle4, 4);

        Assert.Equal(4, points.Count);
        AssertClose(0f, points.Average(p => p.Offset.X));
        AssertClose(0f, points.Average(p => p.Offset.Z));
        Assert.All(points, p => AssertClose(2f, new Vector2(p.Offset.X, p.Offset.Z).Length()));
    }

    [Fact]
    public void Group_Order_Shift_Moves_Everyone_Along_The_Shape() {
        var plan = AutoFormationPlanner.Plan(Circle4, [11, 22, 33, 44], 0, AutoFormationAssignmentMode.GroupOrder, 1, Vector3.Zero, 0f, _ => null);

        Assert.Equal([44ul, 11, 22, 33], plan.Slots.Select(s => s.Cid));
        Assert.False(plan.UsedGroupOrderFallback);
    }

    [Fact]
    public void Point_Count_Above_Participants_Leaves_Empty_Slots() {
        var shape = Circle4.Clone();
        shape.PointCount = 6;

        var plan = AutoFormationPlanner.Plan(shape, [11, 22], 0, AutoFormationAssignmentMode.GroupOrder, 0, Vector3.Zero, 0f, _ => null);

        Assert.Equal(6, plan.Slots.Count);
        Assert.Equal(4, plan.Slots.Count(s => s.Cid == 0));
    }

    [Fact]
    public void Nearest_Sends_Each_Character_To_The_Slot_Next_To_It() {
        var anchor = new Vector3(100f, 5f, 50f);
        var points = AutoFormationPlanner.GenerateShape(Circle4, 4);
        var world = points.Select(p => FormationMath.ToMopWorld(p, anchor, 0f).Position).ToList();
        // character i stands next to slot (3 - i)
        var positions = new Dictionary<ulong, Vector3> {
            [1] = world[3] + new Vector3(0.1f, 0, 0),
            [2] = world[2],
            [3] = world[1],
            [4] = world[0] - new Vector3(0, 0, 0.1f),
        };

        var plan = AutoFormationPlanner.Plan(Circle4, [1, 2, 3, 4], 0, AutoFormationAssignmentMode.Nearest, 0, anchor, 0f, cid => positions[cid]);

        Assert.Equal([4ul, 3, 2, 1], plan.Slots.Select(s => s.Cid));
        Assert.False(plan.UsedGroupOrderFallback);
    }

    [Fact]
    public void Nearest_Falls_Back_To_Group_Order_When_A_Character_Is_Not_Visible() {
        var plan = AutoFormationPlanner.Plan(Circle4, [1, 2, 3, 4], 0, AutoFormationAssignmentMode.Nearest, 0, Vector3.Zero, 0f,
            cid => cid == 3 ? null : Vector3.Zero);

        Assert.True(plan.UsedGroupOrderFallback);
        Assert.Equal([1ul, 2, 3, 4], plan.Slots.Select(s => s.Cid));
    }

    [Fact]
    public void Center_Character_Gets_The_Anchor_And_Leaves_The_Ring() {
        var plan = AutoFormationPlanner.Plan(Circle4, [1, 2, 3, 4, 5], 3, AutoFormationAssignmentMode.GroupOrder, 0, Vector3.Zero, 0f, _ => null);

        Assert.True(plan.Slots[0].IsCenter);
        Assert.Equal(3ul, plan.Slots[0].Cid);
        AssertClose(Vector3.Zero, plan.Slots[0].Offset);
        Assert.Equal([1ul, 2, 4, 5], plan.Slots.Skip(1).Select(s => s.Cid));
    }

    [Fact]
    public void Facing_Offset_Turns_The_Characters_But_Not_The_Slots() {
        var turned = Circle4.Clone();
        turned.FacingOffsetDegrees = 90f;

        var plain = AutoFormationPlanner.Plan(Circle4, [1, 2, 3, 4], 0, AutoFormationAssignmentMode.GroupOrder, 0, Vector3.Zero, 0f, _ => null);
        var plan = AutoFormationPlanner.Plan(turned, [1, 2, 3, 4], 0, AutoFormationAssignmentMode.GroupOrder, 0, Vector3.Zero, 0f, _ => null);

        for (var i = 0; i < plan.Slots.Count; i++) {
            AssertClose(plain.Slots[i].Offset, plan.Slots[i].Offset);
            AssertClose(FormationMath.NormalizeDegrees(plain.Slots[i].AngleDegrees + 90f), plan.Slots[i].AngleDegrees);
        }
    }

    [Fact]
    public void ToFrame_Keeps_The_World_Position_And_Facing() {
        var anchor = new Vector3(10f, 0f, -4f);
        var offset = new Vector3(3f, 0f, 1f);
        const float angle = 30f;
        const float from = 1.1f;
        const float to = -0.4f;

        var before = FormationMath.ToMopWorld(offset, angle, anchor, from);
        var (newOffset, newAngle) = AutoFormationPlanner.ToFrame(offset, angle, from, to);
        var after = FormationMath.ToMopWorld(newOffset, newAngle, anchor, to);

        AssertClose(before.Position, after.Position);
        AssertClose(MathF.Sin(before.Rotation), MathF.Sin(after.Rotation));
        AssertClose(MathF.Cos(before.Rotation), MathF.Cos(after.Rotation));
    }

    [Fact]
    public void Frame_Rotation_By_Orientation() {
        AssertClose(MathF.PI / 2, AutoFormationPlanner.ResolveFrameRotation(AutoFormationOrientation.World, 90f, 1f, 2f));
        AssertClose(1f, AutoFormationPlanner.ResolveFrameRotation(AutoFormationOrientation.AnchorFacing, 0f, 1f, 2f));
        // the camera looks towards DirH + π
        AssertClose(0f, AutoFormationPlanner.ResolveFrameRotation(AutoFormationOrientation.Camera, 0f, 1f, MathF.PI));
    }

    [Fact]
    public void Rows_Shift_Every_Other_Row_And_Center_A_Short_Last_Row() {
        var points = FormationShapeGenerator.Generate(new FormationShapeSpec {
            Type = FormationShapeType.Rows,
            Count = 5,
            IntParameter = 2,
            Spacing = 2f,
            Width = 3f,
            Depth = 1f,
            AnchorNorthernmostPoint = false,
            FaceMode = FormationShapeFaceMode.North,
        });

        Assert.Equal(5, points.Count);
        AssertClose(new Vector3(-1f, 0f, -3f), points[0].Offset);
        AssertClose(new Vector3(1f, 0f, -3f), points[1].Offset);
        AssertClose(new Vector3(0f, 0f, 0f), points[2].Offset);   // second row: shifted by 1
        AssertClose(new Vector3(2f, 0f, 0f), points[3].Offset);
        AssertClose(new Vector3(0f, 0f, 3f), points[4].Offset);   // last row: one point, centered
    }

    private static void AssertClose(float expected, float actual) =>
        Assert.True(MathF.Abs(expected - actual) < 0.001f, $"expected {expected}, got {actual}");

    private static void AssertClose(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < 0.001f, $"expected {expected}, got {actual}");

    private static Formation SavedFormation() => new() {
        Name = "Saved",
        Points = [
            new FormationPoint { Offset = new Vector3(1, 0, 1), Angle = 10 },                          // origin (unassigned)
            new FormationPoint { Offset = new Vector3(3, 0, 1), Angle = 20, Cids = [5] },
            new FormationPoint { Offset = new Vector3(1, 0, 5), Angle = 30, GroupIds = ["G"] },
        ],
    };

    private static readonly List<CidGroup> SavedGroups = [new() { Name = "G", Cids = [5, 6] }];

    [Fact]
    public void FormationPoints_Puts_Point_One_On_The_Anchor_And_Scales() {
        var formation = SavedFormation();

        var points = AutoFormationPlanner.FormationPoints(formation, 2f, centerOnMiddle: false, facingOffsetDegrees: 90f, out var origin);

        Assert.NotNull(origin);
        Assert.Equal(Vector3.Zero, origin!.Offset);
        Assert.Equal(2, points.Count);
        Assert.Equal(new Vector3(4, 0, 0), points[0].Offset);
        Assert.Equal(new Vector3(0, 0, 8), points[1].Offset);
        Assert.Equal(110f, points[0].Angle, 0.001f);
        // the saved formation is not changed
        Assert.Equal(new Vector3(3, 0, 1), formation.Points[1].Offset);
    }

    [Fact]
    public void FormationPoints_On_Middle_Keeps_Every_Point() {
        var points = AutoFormationPlanner.FormationPoints(SavedFormation(), 1f, centerOnMiddle: true, facingOffsetDegrees: 0f, out var origin);

        Assert.Null(origin);
        Assert.Equal(3, points.Count);
        Assert.Equal(0f, points.Average(p => p.Offset.X), 0.001f);
        Assert.Equal(0f, points.Average(p => p.Offset.Z), 0.001f);
    }

    [Fact]
    public void PlanFormation_Saved_Assignments_Give_Each_Character_Its_Point() {
        var plan = AutoFormationPlanner.PlanFormation(SavedFormation(), 1f, false, 0f, [5, 6], savedAssignments: true, SavedGroups,
            AutoFormationAssignmentMode.Nearest, 0, Vector3.Zero, 0f, _ => null);

        // origin first (nobody sent there), then 5 on its point, and the group point gets 6 (5 is already placed)
        Assert.Equal(3, plan.Slots.Count);
        Assert.True(plan.Slots[0].IsCenter);
        Assert.Equal(0ul, plan.Slots[0].Cid);
        Assert.Equal(5ul, plan.Slots[1].Cid);
        Assert.Equal(6ul, plan.Slots[2].Cid);
    }

    [Fact]
    public void PlanFormation_Saved_Assignments_Skip_Characters_Not_Taking_Part() {
        var plan = AutoFormationPlanner.PlanFormation(SavedFormation(), 1f, false, 0f, [6], savedAssignments: true, SavedGroups,
            AutoFormationAssignmentMode.Nearest, 0, Vector3.Zero, 0f, _ => null);

        Assert.Equal(0ul, plan.Slots[1].Cid);
        Assert.Equal(6ul, plan.Slots[2].Cid);
    }

    [Fact]
    public void PlanFormation_Without_Saved_Assignments_Uses_Nearest() {
        // anchor at the origin, facing 0: point offsets are world positions
        var positions = new Dictionary<ulong, Vector3> { [7] = new(0, 0, 4), [8] = new(2, 0, 0) };

        var plan = AutoFormationPlanner.PlanFormation(SavedFormation(), 1f, false, 0f, [7, 8], savedAssignments: false, SavedGroups,
            AutoFormationAssignmentMode.Nearest, 0, Vector3.Zero, 0f, cid => positions.TryGetValue(cid, out var p) ? p : null);

        Assert.Equal(8ul, plan.Slots[1].Cid); // (2, 0) is near point 2 at (2, 0)
        Assert.Equal(7ul, plan.Slots[2].Cid); // (0, 4) is near point 3 at (0, 4)
    }

    [Fact]
    public void PlaceOnAnchor_Puts_The_Slot_Of_The_Anchor_At_The_Origin_And_Keeps_The_Shape() {
        var shape = new AutoFormationShape { Type = FormationShapeType.Line, Spacing = 2f };
        var plan = AutoFormationPlanner.Plan(shape, [1, 2, 3], 0, AutoFormationAssignmentMode.GroupOrder, 0, Vector3.Zero, 0f, _ => null);

        var (placed, shapeOffset) = AutoFormationPlanner.PlaceOnAnchor(plan, 1);

        Assert.NotEqual(Vector3.Zero, shapeOffset);
        Assert.Equal(Vector3.Zero, placed.Slots.Single(s => s.Cid == 1).Offset);
        for (var i = 0; i < plan.Slots.Count; i++)
            Assert.Equal(plan.Slots[i] with { Offset = plan.Slots[i].Offset + shapeOffset }, placed.Slots[i]);
    }

    [Theory]
    [InlineData(0ul)]
    [InlineData(9ul)]
    public void PlaceOnAnchor_Leaves_The_Plan_When_The_Anchor_Has_No_Slot(ulong cid) {
        // two characters on three points: the free slot has CID 0, and is not the anchor's
        var shape = new AutoFormationShape { Type = FormationShapeType.Line, Spacing = 2f, PointCount = 3 };
        var plan = AutoFormationPlanner.Plan(shape, [1, 2], 0, AutoFormationAssignmentMode.GroupOrder, 0, Vector3.Zero, 0f, _ => null);

        var (placed, shapeOffset) = AutoFormationPlanner.PlaceOnAnchor(plan, cid);

        Assert.Same(plan, placed);
        Assert.Equal(Vector3.Zero, shapeOffset);
    }
}
