using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace MasterOfPuppets.Formations;

/// <summary>
/// The points of a route being drawn, in strokes: a click is a stroke of one point, a freehand one keeps only the
/// points its form needs. Knows nothing about the screen or the game.
/// </summary>
internal sealed class RouteDrawing {
    public const int MaxPoints = 100;

    private const int MaxStrokeSamples = 2000;
    private const float SampleDistance = 0.25f;
    private const float StrokeTolerance = 0.08f;
    // a start this close to a drawn point uses that point
    private const float SamePoint = 0.05f;

    private readonly List<Vector3> _points = [];
    private readonly Stack<int> _strokeStarts = [];

    public IReadOnlyList<Vector3> Points => _points;
    public bool InStroke { get; private set; }
    public bool IsFull => !InStroke && _points.Count >= MaxPoints;

    public void BeginStroke(Vector3 position) {
        if (InStroke || IsFull)
            return;
        _strokeStarts.Push(_points.Count);
        InStroke = true;
        ContinueStroke(position);
    }

    public void ContinueStroke(Vector3 position) {
        if (!InStroke || _points.Count - _strokeStarts.Peek() >= MaxStrokeSamples)
            return;
        if (_points.Count == 0 || Distance(_points[^1], position) >= SampleDistance)
            _points.Add(position);
    }

    public void EndStroke() {
        if (!InStroke)
            return;
        InStroke = false;

        var start = _strokeStarts.Peek();
        var stroke = _points.GetRange(start, _points.Count - start);
        if (stroke.Count == 0) {
            _strokeStarts.Pop(); // a click on the last point
            return;
        }

        var room = MaxPoints - start;
        var simplified = Simplify(stroke, StrokeTolerance);
        for (var tolerance = StrokeTolerance * 2f; simplified.Count > Math.Max(room, 2); tolerance *= 2f)
            simplified = Simplify(stroke, tolerance);
        _points.RemoveRange(start, stroke.Count);
        _points.AddRange(simplified.Take(room));
    }

    /// <summary>Removes the last click or the last freehand stroke.</summary>
    public void Undo() {
        if (_strokeStarts.Count == 0)
            return;
        InStroke = false;
        var start = _strokeStarts.Pop();
        _points.RemoveRange(start, _points.Count - start);
    }

    public void Clear() {
        InStroke = false;
        _points.Clear();
        _strokeStarts.Clear();
    }

    /// <summary>The fewest of the points that keep the line within <paramref name="tolerance"/> (Douglas-Peucker).</summary>
    internal static List<Vector3> Simplify(IReadOnlyList<Vector3> points, float tolerance) {
        if (points.Count < 3)
            return [.. points];

        var keep = new bool[points.Count];
        keep[0] = keep[^1] = true;
        var ranges = new Stack<(int First, int Last)>();
        ranges.Push((0, points.Count - 1));
        while (ranges.TryPop(out var range)) {
            var (farthest, distance) = (-1, tolerance);
            for (var i = range.First + 1; i < range.Last; i++) {
                var d = RouteEditing.DistanceToSegment(points[i], points[range.First], points[range.Last]);
                if (d > distance)
                    (farthest, distance) = (i, d);
            }
            if (farthest < 0)
                continue;
            keep[farthest] = true;
            ranges.Push((range.First, farthest));
            ranges.Push((farthest, range.Last));
        }
        return points.Where((_, i) => keep[i]).ToList();
    }

    /// <summary>
    /// The route as a formation: point 1 is the origin, the others are the closed path in order. Each point of
    /// <paramref name="starts"/> with characters gives them a start, all at the same distance from the next along the path.
    /// </summary>
    /// <param name="path">Offsets from the origin.</param>
    /// <param name="origin">The point of the character that stays in the origin.</param>
    public static Formation BuildRoute(IReadOnlyList<Vector3> path, FormationPoint origin, IEnumerable<FormationPoint> starts) {
        var route = new Formation {
            Name = "Drawn path",
            Points = [new FormationPoint { Cids = [.. origin.Cids], GroupIds = [.. origin.GroupIds] }],
        };
        var assigned = new Queue<FormationPoint>(starts.Where(point => point.Cids.Count > 0 || point.GroupIds.Count > 0));
        var length = 0f;
        for (var i = 0; i < path.Count; i++)
            length += Distance(path[i], path[(i + 1) % path.Count]);
        var spacing = assigned.Count > 0 ? length / assigned.Count : 0f;

        var travelled = 0f;
        var nextStart = 0f;
        for (var i = 0; i < path.Count; i++) {
            var (from, to) = (path[i], path[(i + 1) % path.Count]);
            var leg = Distance(from, to);
            var atPoint = new FormationPoint { Offset = from };
            route.Points.Add(atPoint);

            var free = true;
            while (assigned.Count > 0 && nextStart < travelled + leg - SamePoint) {
                var onLeg = nextStart - travelled;
                var point = atPoint;
                if (!free || onLeg > SamePoint) {
                    point = new FormationPoint { Offset = Vector3.Lerp(from, to, Math.Clamp(onLeg / leg, 0f, 1f)) };
                    route.Points.Add(point);
                }
                free = false;
                var start = assigned.Dequeue();
                point.Cids = [.. start.Cids];
                point.GroupIds = [.. start.GroupIds];
                nextStart += spacing;
            }
            travelled += leg;
        }
        return route;
    }

    private static float Distance(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.X, a.Z), new Vector2(b.X, b.Z));
}
