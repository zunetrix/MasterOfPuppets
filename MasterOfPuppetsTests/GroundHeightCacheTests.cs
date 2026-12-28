using System.Numerics;

using MasterOfPuppets;

using Xunit;

public class GroundHeightCacheTests {
    [Fact]
    public void Snap_KeepsTheCallersXAndZ_WhenTheCellIsCached() {
        var samples = 0;
        var cache = new GroundHeightCache(_ => { samples++; return 5f; }, () => 1);

        cache.Snap(new Vector3(1.00f, 4f, 2.00f));
        var second = cache.Snap(new Vector3(1.03f, 4f, 2.04f));

        Assert.Equal(new Vector3(1.03f, 5f, 2.04f), second);
        Assert.Equal(1, samples);
    }

    [Fact]
    public void Snap_SamplesAgain_AfterAZoneChange() {
        uint territory = 1;
        var cache = new GroundHeightCache(_ => territory == 1 ? 5f : 9f, () => territory);

        cache.Snap(Vector3.Zero);
        territory = 2;

        Assert.Equal(9f, cache.Snap(Vector3.Zero).Y);
    }

    [Fact]
    public void Snap_LeavesThePositionUnchanged_WithoutGround() {
        var cache = new GroundHeightCache(_ => null, () => 1);
        var position = new Vector3(1f, 2.4f, 3f);

        Assert.Equal(position, cache.Snap(position));
    }
}
