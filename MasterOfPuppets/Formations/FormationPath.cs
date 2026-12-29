using System;
using System.Collections.Generic;
using System.Numerics;

using MasterOfPuppets.Movement;

namespace MasterOfPuppets.Formations;

public static class FormationPath {
    public static List<int> BuildDestinationSequence(
        Formation formation,
        int anchorPointIndex,
        int startPointIndex,
        int step,
        bool reverse) {
        if (!formation.Points.IndexExists(anchorPointIndex)
            || !formation.Points.IndexExists(startPointIndex)
            || anchorPointIndex == startPointIndex)
            return [];

        var destinations = new List<int>();
        for (var i = 0; i < formation.Points.Count; i++) {
            if (i != anchorPointIndex)
                destinations.Add(i);
        }

        var startListIndex = destinations.IndexOf(startPointIndex);
        if (startListIndex < 0)
            return [];

        step = Math.Max(1, step);
        var direction = reverse ? -1 : 1;
        var sequence = new List<int>();
        var seen = new HashSet<int>();
        var idx = startListIndex;

        while (seen.Add(idx)) {
            sequence.Add(destinations[idx]);
            idx = PositiveMod(idx + direction * step, destinations.Count);
        }

        while (sequence.Count < destinations.Count)
            sequence.AddRange(sequence);

        return sequence.GetRange(0, destinations.Count);
    }

    public static (Vector3 Position, float Rotation)? BuildWorldMove(
        Formation formation,
        int anchorPointIndex,
        int startPointIndex,
        Vector3 anchorWorldPosition,
        float anchorWorldRotation,
        int step,
        bool reverse,
        int sequenceIndex) {
        var sequence = BuildDestinationSequence(formation, anchorPointIndex, startPointIndex, step, reverse);
        if (sequence.Count == 0)
            return null;

        var anchorPoint = formation.Points[anchorPointIndex];
        var pointIndex = sequence[PositiveMod(sequenceIndex, sequence.Count)];
        return FormationMath.GetMopRelativeWorld(
            anchorPoint,
            formation.Points[pointIndex],
            anchorWorldPosition,
            anchorWorldRotation);
    }

    /// <summary>
    /// The points of the sequence as a path around the anchor, along the map axes, for an anchor frame turned by
    /// <paramref name="anchorWorldRotation"/>. Empty when the character has nowhere to go.
    /// </summary>
    internal static List<MovementPathPoint> BuildPathPoints(
        Formation formation,
        int anchorPointIndex,
        int startPointIndex,
        int step,
        bool reverse,
        float anchorWorldRotation) =>
        BuildDestinationSequence(formation, anchorPointIndex, startPointIndex, step, reverse).ConvertAll(index => {
            var (offset, rotation) = FormationMath.GetMopRelativeWorld(
                formation.Points[anchorPointIndex], formation.Points[index], Vector3.Zero, anchorWorldRotation);
            return new MovementPathPoint(new Vector2(offset.X, offset.Z), FormationMath.NormalizeDegrees(rotation * Angle.RadToDeg));
        });

    private static int PositiveMod(int value, int mod) =>
        (value % mod + mod) % mod;
}
