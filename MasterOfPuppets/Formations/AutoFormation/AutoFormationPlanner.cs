using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace MasterOfPuppets.Formations;

/// <summary>A slot of an auto formation: offset and facing in the shape's frame, and who goes there (0 = nobody).</summary>
public sealed record AutoFormationPlannedSlot(Vector3 Offset, float AngleDegrees, ulong Cid, bool IsCenter = false);

public sealed record AutoFormationPlan(IReadOnlyList<AutoFormationPlannedSlot> Slots, bool UsedGroupOrderFallback);

/// <summary>Builds the slots of an auto formation. Pure: the game state comes in through the parameters.</summary>
public static class AutoFormationPlanner {
    public const int MaxPoints = 64;

    /// <summary>
    /// Points of the shape centered on their centroid, so the anchor is the middle of the shape.
    /// Facing (<see cref="AutoFormationShape.FaceMode"/>) is relative to the frame, as in saved formations.
    /// </summary>
    public static List<FormationPoint> GenerateShape(AutoFormationShape shape, int count) {
        count = Math.Clamp(count, 0, MaxPoints);
        if (count == 0)
            return [];

        var points = FormationShapeGenerator.Generate(new FormationShapeSpec {
            Type = shape.Type,
            Count = count,
            AnchorMode = FormationShapeAnchorMode.ShapeOnly,
            AnchorNorthernmostPoint = false,
            Radius = shape.Radius,
            Radius2 = shape.Radius2,
            Width = shape.Width,
            Depth = shape.Depth,
            Spacing = shape.Spacing,
            IntParameter = shape.IntParameter,
            FaceMode = shape.FaceMode,
        });
        if (points.Count == 0)
            return points;

        // the generator computed inward/outward facing around this same centroid
        var centerX = points.Average(p => p.Offset.X);
        var centerZ = points.Average(p => p.Offset.Z);
        foreach (var p in points)
            p.Offset = new Vector3(p.Offset.X - centerX, 0f, p.Offset.Z - centerZ);
        return points;
    }

    /// <summary>Number of slots on the shape for <paramref name="participantCount"/> characters.</summary>
    public static int ResolvePointCount(AutoFormationShape shape, int participantCount) =>
        Math.Clamp(shape.PointCount > 0 ? shape.PointCount : participantCount, 0, MaxPoints);

    /// <summary>Rotation of the shape's frame, in game radians (0 = the shape as drawn, north up).</summary>
    /// <param name="anchorFacing">Facing of the anchor (game rotation).</param>
    /// <param name="cameraDirH">Camera azimuth (<c>Camera.DirH</c>); the camera looks towards <c>DirH + π</c>.</param>
    public static float ResolveFrameRotation(AutoFormationOrientation orientation, float rotationDegrees, float anchorFacing, float cameraDirH) {
        var baseRotation = orientation switch {
            AutoFormationOrientation.AnchorFacing => anchorFacing,
            AutoFormationOrientation.Camera => cameraDirH + MathF.PI,
            _ => 0f,
        };
        return NormalizeRadians(baseRotation + rotationDegrees * Movement.Angle.DegToRad);
    }

    /// <summary>
    /// Builds the plan.
    /// </summary>
    /// <param name="participants">Characters on the shape, in group order (without <paramref name="centerCid"/>).</param>
    /// <param name="centerCid">Character placed on the anchor itself (0 = none).</param>
    /// <param name="shift">Group order only: everyone moves this many slots along the shape.</param>
    /// <param name="anchorPosition">World position of the anchor (used by <see cref="AutoFormationAssignmentMode.Nearest"/>).</param>
    /// <param name="frameRotation">Frame rotation (see <see cref="ResolveFrameRotation"/>).</param>
    /// <param name="currentPosition">Where a character is now, or null when it is not visible.</param>
    public static AutoFormationPlan Plan(
        AutoFormationShape shape,
        IReadOnlyList<ulong> participants,
        ulong centerCid,
        AutoFormationAssignmentMode mode,
        int shift,
        Vector3 anchorPosition,
        float frameRotation,
        Func<ulong, Vector3?> currentPosition) {
        var ring = participants.Where(cid => cid != 0 && cid != centerCid).Distinct().ToList();
        var points = GenerateShape(shape, ResolvePointCount(shape, ring.Count));
        var facingOffset = shape.FacingOffsetDegrees;
        foreach (var p in points)
            p.Angle = FormationMath.NormalizeDegrees(p.Angle + facingOffset);

        var assigned = AssignPoints(points, ring, mode, shift, anchorPosition, frameRotation, currentPosition, out var usedFallback);

        var slots = new List<AutoFormationPlannedSlot>(points.Count + 1);
        if (centerCid != 0)
            slots.Add(new AutoFormationPlannedSlot(Vector3.Zero, FormationMath.NormalizeDegrees(facingOffset), centerCid, IsCenter: true));
        for (var j = 0; j < points.Count; j++)
            slots.Add(new AutoFormationPlannedSlot(points[j].Offset, points[j].Angle, assigned[j]));

        return new AutoFormationPlan(slots, usedFallback);
    }

    /// <summary>
    /// The points of a saved formation, relative to the anchor: point 1 at the anchor (or the middle of the points when
    /// <paramref name="centerOnMiddle"/>), distances multiplied by <paramref name="scale"/>, every facing turned by
    /// <paramref name="facingOffsetDegrees"/>. The formation is not changed.
    /// </summary>
    /// <param name="origin">Point 1 when it is the origin (unassigned, and the anchor is on it): the anchor stands there, no character is sent to it.</param>
    public static List<FormationPoint> FormationPoints(Formation formation, float scale, bool centerOnMiddle, float facingOffsetDegrees, out FormationPoint? origin) {
        origin = null;
        if (formation.Points.Count == 0)
            return [];

        var pivot = centerOnMiddle
            ? new Vector3(formation.Points.Average(p => p.Offset.X), 0f, formation.Points.Average(p => p.Offset.Z))
            : formation.Points[FormationPointMovement.AnchorPointIndex].Offset with { Y = 0f };

        var points = formation.Points.ConvertAll(p => {
            var copy = p.Clone();
            copy.Offset = (p.Offset with { Y = 0f } - pivot) * scale;
            copy.Angle = FormationMath.NormalizeDegrees(p.Angle + facingOffsetDegrees);
            return copy;
        });

        if (!centerOnMiddle && FormationAnchorRules.IsPointOneUnassigned(formation)) {
            origin = points[FormationPointMovement.AnchorPointIndex];
            points.RemoveAt(FormationPointMovement.AnchorPointIndex);
        }
        return points;
    }

    /// <summary>
    /// Builds the plan from a saved formation (see <see cref="FormationPoints"/>).
    /// </summary>
    /// <param name="participants">Characters that may move (the others stay where they are).</param>
    /// <param name="savedAssignments">
    /// True: each point gets the first of its saved characters (directly, then through its groups) that takes part and is not on an
    /// earlier point. False: <paramref name="mode"/> over the points, ignoring the saved assignments.
    /// </param>
    public static AutoFormationPlan PlanFormation(
        Formation formation,
        float scale,
        bool centerOnMiddle,
        float facingOffsetDegrees,
        IReadOnlyList<ulong> participants,
        bool savedAssignments,
        IReadOnlyList<CidGroup> groups,
        AutoFormationAssignmentMode mode,
        int shift,
        Vector3 anchorPosition,
        float frameRotation,
        Func<ulong, Vector3?> currentPosition) {
        var points = FormationPoints(formation, scale, centerOnMiddle, facingOffsetDegrees, out var origin);
        var ring = participants.Where(cid => cid != 0).Distinct().ToList();

        ulong[] assigned;
        var usedFallback = false;
        if (savedAssignments) {
            var allowed = ring.ToHashSet();
            var used = new HashSet<ulong>();
            assigned = new ulong[points.Count];
            for (var j = 0; j < points.Count; j++) {
                var candidates = points[j].Cids.Concat(points[j].GroupIds
                    .SelectMany(name => groups.FirstOrDefault(g => g.Name == name)?.Cids ?? []));
                foreach (var cid in candidates) {
                    if (!allowed.Contains(cid) || !used.Add(cid)) continue;
                    assigned[j] = cid;
                    break;
                }
            }
        } else {
            assigned = AssignPoints(points, ring, mode, shift, anchorPosition, frameRotation, currentPosition, out usedFallback);
        }

        var slots = new List<AutoFormationPlannedSlot>(points.Count + 1);
        if (origin != null)
            slots.Add(new AutoFormationPlannedSlot(Vector3.Zero, origin.Angle, 0, IsCenter: true));
        for (var j = 0; j < points.Count; j++)
            slots.Add(new AutoFormationPlannedSlot(points[j].Offset, points[j].Angle, assigned[j]));
        return new AutoFormationPlan(slots, usedFallback);
    }

    /// <summary>Who goes to which point: nearest (least total walk) or group order with a shift.</summary>
    private static ulong[] AssignPoints(
        List<FormationPoint> points,
        List<ulong> ring,
        AutoFormationAssignmentMode mode,
        int shift,
        Vector3 anchorPosition,
        float frameRotation,
        Func<ulong, Vector3?> currentPosition,
        out bool usedFallback) {
        var assigned = new ulong[points.Count];
        usedFallback = false;
        if (mode == AutoFormationAssignmentMode.Nearest && ring.Count > 0 && points.Count > 0) {
            var positions = ring.Select(currentPosition).ToList();
            if (positions.All(p => p.HasValue)) {
                var cost = new float[ring.Count, points.Count];
                for (var j = 0; j < points.Count; j++) {
                    var world = FormationMath.ToMopWorld(points[j], anchorPosition, frameRotation).Position;
                    for (var i = 0; i < ring.Count; i++) {
                        var from = positions[i]!.Value;
                        cost[i, j] = Vector2.Distance(new Vector2(from.X, from.Z), new Vector2(world.X, world.Z));
                    }
                }

                var columns = AutoFormationAssignment.Solve(cost);
                for (var i = 0; i < ring.Count; i++) {
                    if (columns[i] >= 0)
                        assigned[columns[i]] = ring[i];
                }
            } else {
                usedFallback = true;
                AssignInOrder(ring, assigned, shift);
            }
        } else {
            AssignInOrder(ring, assigned, shift);
        }
        return assigned;
    }

    /// <summary>
    /// The same slots in another frame: rotating the offsets and facings by the difference keeps their world positions.
    /// Used to send the slots relative to the anchor's own facing, so following a turning anchor turns the shape with it.
    /// </summary>
    public static (Vector3 Offset, float AngleDegrees) ToFrame(Vector3 offset, float angleDegrees, float fromRotation, float toRotation) {
        var delta = fromRotation - toRotation;
        return (FormationMath.RotateOffset(offset, delta),
            FormationMath.NormalizeDegrees(angleDegrees + delta * Movement.Angle.RadToDeg));
    }

    /// <summary>
    /// Moves the shape so the slot of <paramref name="cid"/> is on the anchor. For an anchor that has a place on the shape and
    /// leads it: it is already on its slot, and stays free to move while the others keep their places around it.
    /// The offset the shape moved by is zero when the character has no slot.
    /// </summary>
    public static (AutoFormationPlan Plan, Vector3 ShapeOffset) PlaceOnAnchor(AutoFormationPlan plan, ulong cid) {
        if (cid == 0 || plan.Slots.FirstOrDefault(s => s.Cid == cid) is not { } leader)
            return (plan, Vector3.Zero);
        var shapeOffset = -leader.Offset;
        return (plan with { Slots = [.. plan.Slots.Select(s => s with { Offset = s.Offset + shapeOffset })] }, shapeOffset);
    }

    private static void AssignInOrder(IReadOnlyList<ulong> ring, ulong[] assigned, int shift) {
        var m = assigned.Length;
        if (m == 0)
            return;

        var offset = ((shift % m) + m) % m;
        for (var i = 0; i < ring.Count && i < m; i++)
            assigned[(i + offset) % m] = ring[i];
    }

    private static float NormalizeRadians(float radians) {
        while (radians > MathF.PI)
            radians -= MathF.Tau;
        while (radians < -MathF.PI)
            radians += MathF.Tau;
        return radians;
    }
}
