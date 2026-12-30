using System.Linq;
using System.Numerics;

using MasterOfPuppets;
using MasterOfPuppets.Formations;
using MasterOfPuppets.Movement;

using Xunit;

namespace MasterOfPuppetsTests;

public class PathCommandResolverTests {
    // 1 in the middle, 2 to 5 around it
    private static readonly Formation Ring = new() {
        Name = "Ring",
        Points = new[] { Vector3.Zero, new(0f, 0f, 3f), new(3f, 0f, 0f), new(0f, 0f, -3f), new(-3f, 0f, 0f) }
            .Select((offset, i) => new FormationPoint { Offset = offset, Cids = [(ulong)i + 1] }).ToList(),
    };

    [Theory]
    [InlineData(0ul)] // someone who is not in the formation
    [InlineData(1ul)]
    [InlineData(3ul)] // one of the others: still the middle
    public void ThePathGoesAroundItsOrigin_WhoeverItIs(ulong originCid) {
        Assert.True(PathCommand.TryParse("\"Name\" loop formation=Ring", out var command, out _));

        Assert.True(PathCommandResolver.TryBuildFormationPath([], command!, Ring, cid: 2, originCid, 0f, out var path, out _));

        Assert.Equal(4, path.Points.Count);
        Assert.All(path.Points, point => Assert.Equal(3f, point.Offset.Length(), 3));
    }

    [Theory]
    [InlineData("Some One@Behemoth", true)]
    [InlineData("some one", true)]
    [InlineData("Some One@Raiden", false)]
    [InlineData("Some", false)]
    [InlineData("", false)]
    public void AHiddenPlayerIsFoundOnlyByTheExactName(string name, bool expected) =>
        Assert.Equal(expected, FormationCharacterName.IsSamePlayer("Some One@Behemoth", name));
}
