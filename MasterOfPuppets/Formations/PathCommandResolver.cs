using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;

using MasterOfPuppets.Movement;

namespace MasterOfPuppets.Formations;

/// <param name="OriginId">GameObjectId of the origin.</param>
/// <param name="OriginMissing">The origin was not found, and the local character took its place (preview only).</param>
internal sealed record ResolvedPath(MovementPath Path, ulong OriginId, Vector3 OriginPosition, float OriginRotation, bool OriginMissing);

/// <summary>
/// Finds what a /moppath refers to: its origin and, with formation=, the points of that formation for one character.
/// The macro and its preview both use it, so the preview shows what would run.
/// </summary>
internal static class PathCommandResolver {
    /// <param name="cid">The character that would follow the path.</param>
    /// <param name="aroundMeWhenMissing">Use the local character when the origin is not found.</param>
    /// <param name="findOrigin">Used in place of <see cref="FindOrigin"/>, by who resolves many commands at once.</param>
    public static bool TryResolve(
        Configuration config, PathCommand command, ulong cid, out ResolvedPath? resolved, out string error, bool aroundMeWhenMissing = false,
        Func<PathCommand, IGameObject?>? findOrigin = null) {
        resolved = null;
        error = string.Empty;

        var origin = findOrigin != null ? findOrigin(command) : FindOrigin(command);
        var missing = origin == null;
        if (missing && aroundMeWhenMissing)
            origin = DalamudApi.ObjectTable.LocalPlayer;
        if (origin == null) {
            error = command.OriginKind switch {
                PathOriginKind.Target => "no target selected",
                PathOriginKind.FocusTarget => "no focus target selected",
                _ => $"character not found: \"{command.Origin}\"",
            };
            return false;
        }

        // who stands on the origin, also when it is not here to be seen
        var originCid = missing ? FindCid(config, command.Origin) : FindCid(config, GetFullName(origin));
        if (cid != 0 && originCid == cid) {
            error = "this character is the origin, and stays where it is";
            return false;
        }

        MovementPath path;
        if (command.FormationName == null) {
            path = command.ToPath();
        } else {
            var formation = config.Formations.FirstOrDefault(f => f.Name.Equals(command.FormationName, StringComparison.OrdinalIgnoreCase));
            if (formation == null) {
                error = $"formation not found: \"{command.FormationName}\"";
                return false;
            }
            if (!TryBuildFormationPath(config.CidsGroups, command, formation, cid, originCid, origin.Rotation, out path, out error))
                return false;
        }

        resolved = new ResolvedPath(path, origin.GameObjectId, origin.Position, origin.Rotation, missing);
        return true;
    }

    internal static bool TryBuildFormationPath(
        IReadOnlyList<CidGroup> groups, PathCommand command, Formation formation, ulong cid, ulong originCid, float originRotation,
        out MovementPath path, out string error) {
        path = null!;
        error = string.Empty;

        // the path goes around its origin, so that is always point 1, also for a character that has another point.
        // /mopformationgoto is different: there everyone takes a place, and that character is already on its own
        const int anchorIndex = FormationPointMovement.AnchorPointIndex;
        if (command.OriginKind == PathOriginKind.Named && originCid != 0
            && FormationExecution.GetAssignedPointIndex(formation, originCid, groups) == anchorIndex)
            originRotation = FormationMath.GetFormationFrameRotation(formation.Points[anchorIndex], originRotation);

        var startIndex = FormationExecution.GetAssignedPointIndex(formation, cid, groups);
        if (startIndex < 0) {
            error = $"this character is not on a point of \"{formation.Name}\"";
            return false;
        }
        if (startIndex == anchorIndex) {
            error = $"this character is on the point of \"{formation.Name}\" that is the origin, and stays where it is";
            return false;
        }

        var points = FormationPath.BuildPathPoints(formation, anchorIndex, startIndex, command.Stride, command.Backward, originRotation);
        if (points.Count < 2) {
            error = $"\"{formation.Name}\" needs at least two points besides the origin";
            return false;
        }
        path = command.ToPath(points);
        return true;
    }

    /// <summary>Goes through every object around when the origin is a name.</summary>
    public static IGameObject? FindOrigin(PathCommand command) => command.OriginKind switch {
        PathOriginKind.Target => DalamudApi.ObjectTable.LocalPlayer?.TargetObject,
        PathOriginKind.FocusTarget => DalamudApi.TargetManager.FocusTarget,
        _ => MovementManager.FindObject(command.Origin),
    };

    private static string GetFullName(IGameObject actor) {
        if (actor.ObjectKind != ObjectKind.Pc)
            return string.Empty;
        var name = actor.Name.TextValue;
        return actor is IPlayerCharacter player && player.HomeWorld.ValueNullable is { } world ? $"{name}@{world.Name}" : name;
    }

    /// <summary>The configured character with this name, 0 when none.</summary>
    private static ulong FindCid(Configuration config, string name) =>
        string.IsNullOrWhiteSpace(name)
            ? 0
            : config.Characters.FirstOrDefault(character => !string.IsNullOrWhiteSpace(character.Name)
                && FormationCharacterName.MatchScore(character.Name, name) >= int.MaxValue - 1)?.Cid ?? 0;
}
