using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using MasterOfPuppets;
using MasterOfPuppets.Formations;

using Xunit;

public class FormationEditingTests {
    private const float Tolerance = 0.001f;

    private static Formation Make(params (float X, float Z, float Angle)[] points) => new() {
        Name = "Test",
        Points = points.Select(p => new FormationPoint { Offset = new Vector3(p.X, 0f, p.Z), Angle = p.Angle }).ToList(),
    };

    private static void AssertPoint(FormationPoint point, float x, float z, float angle) {
        Assert.Equal(x, point.Offset.X, Tolerance);
        Assert.Equal(z, point.Offset.Z, Tolerance);
        Assert.Equal(angle, point.Angle, Tolerance);
    }

    [Fact]
    public void Scale_Multiplies_Distances_From_The_Pivot() {
        var formation = Make((2, 0, 0), (0, -4, 90));

        FormationTransforms.Scale(formation, 1.5f);

        AssertPoint(formation.Points[0], 3, 0, 0);
        AssertPoint(formation.Points[1], 0, -6, 90);
    }

    [Fact]
    public void Rotate_Turns_Clockwise_On_The_Plot_With_Facing() {
        // plot: x = -X, y = Z. A point in front (plot up) goes to plot right after 90° clockwise: X = -1.
        var formation = Make((0, 1, 0));

        FormationTransforms.Rotate(formation, 90f);

        AssertPoint(formation.Points[0], -1, 0, -90);
    }

    [Fact]
    public void Rotate_Full_Turn_Is_Identity() {
        var formation = Make((1.5f, -2, 30));

        for (var i = 0; i < 4; i++)
            FormationTransforms.Rotate(formation, 90f);

        AssertPoint(formation.Points[0], 1.5f, -2, 30);
    }

    [Fact]
    public void MirrorX_Flips_Sides_And_Facing() {
        var formation = Make((2, 3, 45));

        FormationTransforms.MirrorX(formation);

        AssertPoint(formation.Points[0], -2, 3, -45);
    }

    [Fact]
    public void MirrorZ_Flips_Front_And_Back() {
        var formation = Make((2, 3, 45));

        FormationTransforms.MirrorZ(formation);

        AssertPoint(formation.Points[0], 2, -3, 135);
    }

    [Fact]
    public void CenterOnPoint_Moves_Point_To_Origin() {
        var formation = Make((1, 1, 0), (3, 5, 0));

        FormationTransforms.CenterOnPoint(formation, 0);

        AssertPoint(formation.Points[0], 0, 0, 0);
        AssertPoint(formation.Points[1], 2, 4, 0);
    }

    [Fact]
    public void CenterOnCentroid_Puts_Average_At_Origin() {
        var formation = Make((0, 0, 0), (4, 2, 0));

        FormationTransforms.CenterOnCentroid(formation);

        AssertPoint(formation.Points[0], -2, -1, 0);
        AssertPoint(formation.Points[1], 2, 1, 0);
    }

    private static readonly List<Character> Characters = [new() { Cid = 1, Name = "Ana" }, new() { Cid = 2, Name = "Bia" }];
    private static readonly List<CidGroup> Groups = [new() { Name = "Both", Cids = [1, 2] }];

    [Fact]
    public void Validation_Reports_No_Points() {
        var issues = FormationValidation.Validate(new Formation(), Characters, Groups);

        Assert.Single(issues);
        Assert.Equal(FormationIssueKind.NoPoints, issues[0].Kind);
    }

    [Fact]
    public void Validation_Ignores_Unassigned_Point_One_But_Not_Others() {
        var formation = Make((0, 0, 0), (1, 0, 0));

        var issues = FormationValidation.Validate(formation, Characters, Groups);

        Assert.Single(issues);
        Assert.Equal(FormationIssueKind.EmptyPoint, issues[0].Kind);
        Assert.Equal(1, issues[0].PointIndex);
    }

    [Fact]
    public void Validation_Finds_Duplicates_Through_Groups() {
        var formation = Make((0, 0, 0), (1, 0, 0));
        formation.Points[0].Cids.Add(1);
        formation.Points[1].GroupIds.Add("Both");

        var issues = FormationValidation.Validate(formation, Characters, Groups);

        var duplicate = Assert.Single(issues);
        Assert.Equal(FormationIssueKind.DuplicateCharacter, duplicate.Kind);
        Assert.Equal(1, duplicate.PointIndex);
    }

    [Fact]
    public void Validation_Finds_Unknown_Characters_And_Groups() {
        var formation = Make((0, 0, 0));
        formation.Points[0].Cids.Add(99);
        formation.Points[0].GroupIds.Add("Gone");

        var kinds = FormationValidation.Validate(formation, Characters, Groups).Select(i => i.Kind).ToList();

        Assert.Contains(FormationIssueKind.UnknownCharacter, kinds);
        Assert.Contains(FormationIssueKind.UnknownGroup, kinds);
    }
}
