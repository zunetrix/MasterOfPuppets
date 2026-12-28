using System.Linq;
using System.Numerics;

using MasterOfPuppets;
using MasterOfPuppets.Formations;

using Xunit;

public class RouteEditingTests {
    // origin in the middle of the list; a square around it
    private static Formation Square() => new() {
        Points = new Vector3[] { new(0, 0, 0), new(4, 0, 0), new(2, 0, 2), new(4, 0, 4), new(0, 0, 4) }
            .Select(offset => new FormationPoint { Offset = offset }).ToList(),
    };

    [Theory]
    [InlineData(2, -1, 1, 3)] // between points 1 and 2: the origin moves on
    [InlineData(5, 2, 2, 3)]  // between points 2 and 4, across the origin in the list
    [InlineData(2, 5, 4, 2)]
    [InlineData(-1, 2, 5, 2)] // on the way back to the first point
    public void Insert_GoesToTheNearestStretch(float x, float z, int expectedIndex, int expectedOrigin) {
        var route = Square();
        var origin = 2;
        RouteEditing.Insert(route, ref origin, new Vector3(x, 0, z));
        Assert.Equal(new Vector3(x, 0, z), route.Points[expectedIndex].Offset);
        Assert.Equal(expectedOrigin, origin);
        Assert.Equal(new Vector3(2, 0, 2), route.Points[origin].Offset);
    }

    [Fact]
    public void Remove_KeepsTheOrigin() {
        var route = Square();
        var origin = 2;
        RouteEditing.Remove(route, ref origin, 2);
        Assert.Equal(5, route.Points.Count);
        RouteEditing.Remove(route, ref origin, 0);
        Assert.Equal((4, 1), (route.Points.Count, origin));
        Assert.Equal(new Vector3(2, 0, 2), route.Points[origin].Offset);
    }

    [Fact]
    public void RotateAndScale_AreAroundTheOrigin() {
        var route = Square();
        RouteEditing.Rotate(route, 2, 90f);
        RouteEditing.Scale(route, 2, 2f);
        Assert.Equal(new Vector3(2, 0, 2), route.Points[2].Offset);
        Assert.Equal(0f, route.Points[2].Angle);
        Assert.Equal(90f, route.Points[0].Angle);
        // (-2, -2) from the origin turns to (-2, 2), then doubles
        Assert.True(Vector3.Distance(new Vector3(-2, 0, 6), route.Points[0].Offset) < 0.001f);
    }
}
