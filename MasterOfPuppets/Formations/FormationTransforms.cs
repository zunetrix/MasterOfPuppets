using System.Linq;
using System.Numerics;

using MasterOfPuppets.Movement;

namespace MasterOfPuppets.Formations;

/// <summary>Edits applied to every point of a formation at once (positions and facing stay consistent).</summary>
public static class FormationTransforms {
    /// <summary>Multiplies every distance from <paramref name="pivot"/> by <paramref name="factor"/>.</summary>
    public static void Scale(Formation formation, float factor, Vector3 pivot = default) {
        foreach (var p in formation.Points)
            p.Offset = pivot + (p.Offset - pivot) * factor;
    }

    /// <summary>Turns the points around the origin, clockwise on the plot (north up), and their facing with them.</summary>
    public static void Rotate(Formation formation, float clockwiseDegrees) {
        // game headings grow counterclockwise seen from above with north up
        var radians = -clockwiseDegrees * Angle.DegToRad;
        foreach (var p in formation.Points) {
            p.Offset = FormationMath.RotateOffset(p.Offset, radians);
            p.Angle = FormationMath.NormalizeDegrees(p.Angle - clockwiseDegrees);
        }
    }

    /// <summary>Left ↔ right (X → -X); a character facing east then faces west.</summary>
    public static void MirrorX(Formation formation) {
        foreach (var p in formation.Points) {
            p.Offset = p.Offset with { X = -p.Offset.X };
            p.Angle = FormationMath.NormalizeDegrees(-p.Angle);
        }
    }

    /// <summary>Front ↔ back (Z → -Z); a character facing north then faces south.</summary>
    public static void MirrorZ(Formation formation) {
        foreach (var p in formation.Points) {
            p.Offset = p.Offset with { Z = -p.Offset.Z };
            p.Angle = FormationMath.NormalizeDegrees(180f - p.Angle);
        }
    }

    /// <summary>Moves every point so <paramref name="pointIndex"/> is at the origin.</summary>
    public static void CenterOnPoint(Formation formation, int pointIndex) {
        if (pointIndex < 0 || pointIndex >= formation.Points.Count)
            return;
        var shift = formation.Points[pointIndex].Offset with { Y = 0f };
        foreach (var p in formation.Points)
            p.Offset -= shift;
    }

    /// <summary>Moves every point so the average position is at the origin.</summary>
    public static void CenterOnCentroid(Formation formation) {
        if (formation.Points.Count == 0)
            return;
        var shift = new Vector3(formation.Points.Average(p => p.Offset.X), 0f, formation.Points.Average(p => p.Offset.Z));
        foreach (var p in formation.Points)
            p.Offset -= shift;
    }
}
