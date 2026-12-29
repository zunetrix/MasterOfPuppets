using System.Numerics;

using MasterOfPuppets;
using MasterOfPuppets.Movement;

using Xunit;

namespace MasterOfPuppetsTests;

public class PathPreviewTests {
    // 4 yalms at 2 per second: 2 seconds, or 4 with the way back
    private static MovementPath Path(bool loop = false) =>
        new([new MovementPathPoint(Vector2.Zero), new MovementPathPoint(new Vector2(4f, 0f))], speed: 2f, loop: loop);

    [Theory]
    [InlineData(1d, 0, 1d)]
    [InlineData(3d, 1, 1d)]
    [InlineData(4.5d, 1, 2.5d)] // waits at the end
    [InlineData(6d, 0, 1d)] // starts again after 5 seconds
    public void OnePathAfterTheOther_AndAgain(double seconds, int expectedPath, double expectedSeconds) {
        var (path, inPath) = PathPreview.PathAt([Path(), Path()], seconds);

        Assert.Equal(expectedPath, path);
        Assert.Equal(expectedSeconds, inPath, 5);
    }

    [Fact]
    public void TheLoopNeverEnds() => Assert.Equal((1, 98d), PathPreview.PathAt([Path(), Path(loop: true)], 100d));
}
