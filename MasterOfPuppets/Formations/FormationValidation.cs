using System.Collections.Generic;
using System.Linq;

namespace MasterOfPuppets.Formations;

public enum FormationIssueKind {
    NoPoints,
    /// <summary>A point nobody stands on (point 1 excepted: unassigned, it is the formation's origin).</summary>
    EmptyPoint,
    /// <summary>A character on more than one point (directly or through a group): it goes to the first.</summary>
    DuplicateCharacter,
    UnknownCharacter,
    UnknownGroup,
}

/// <param name="PointIndex">0-based point, -1 for the whole formation.</param>
public sealed record FormationIssue(FormationIssueKind Kind, int PointIndex, string Message);

/// <summary>Problems in a formation's points and assignments, for the editor.</summary>
public static class FormationValidation {
    public static List<FormationIssue> Validate(Formation formation, IReadOnlyList<Character> characters, IReadOnlyList<CidGroup> groups) {
        var issues = new List<FormationIssue>();
        if (formation.Points.Count == 0) {
            issues.Add(new FormationIssue(FormationIssueKind.NoPoints, -1, "No points yet"));
            return issues;
        }

        string Name(ulong cid) => characters.FirstOrDefault(c => c.Cid == cid)?.Name ?? cid.ToString();
        var firstPointOf = new Dictionary<ulong, int>();

        for (var i = 0; i < formation.Points.Count; i++) {
            var point = formation.Points[i];
            if (point.Cids.Count == 0 && point.GroupIds.Count == 0 && i != FormationPointMovement.AnchorPointIndex)
                issues.Add(new FormationIssue(FormationIssueKind.EmptyPoint, i, $"Point {i + 1}: nobody assigned"));

            foreach (var cid in point.Cids.Where(cid => characters.All(c => c.Cid != cid)))
                issues.Add(new FormationIssue(FormationIssueKind.UnknownCharacter, i, $"Point {i + 1}: character {cid} is not in the character list"));
            foreach (var name in point.GroupIds.Where(name => groups.All(g => g.Name != name)))
                issues.Add(new FormationIssue(FormationIssueKind.UnknownGroup, i, $"Point {i + 1}: group \"{name}\" does not exist"));

            foreach (var cid in point.GetEffectiveCids(groups)) {
                if (firstPointOf.TryGetValue(cid, out var first)) {
                    issues.Add(new FormationIssue(FormationIssueKind.DuplicateCharacter, i,
                        $"Point {i + 1}: {Name(cid)} is also on point {first + 1} (goes to point {first + 1})"));
                } else {
                    firstPointOf[cid] = i;
                }
            }
        }
        return issues;
    }
}
