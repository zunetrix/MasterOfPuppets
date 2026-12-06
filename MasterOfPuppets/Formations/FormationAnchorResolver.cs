using System;
using System.Linq;
using System.Numerics;

using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;

namespace MasterOfPuppets.Formations;

public sealed record FormationResolvedAnchor(
    Vector3 Position,
    float Rotation,
    ulong? ContentId = null,
    string Name = "",
    ulong? GameObjectId = null);

internal static class FormationAnchorResolver {
    public static bool TryResolve(
        Configuration config,
        Formation formation,
        FormationAnchorReference anchor,
        out FormationResolvedAnchor resolved,
        out string failureReason,
        out FormationAnchorFailureKind failureKind) {
        resolved = new FormationResolvedAnchor(default, default);
        failureReason = string.Empty;
        failureKind = FormationAnchorFailureKind.None;

        var player = DalamudApi.ObjectTable.LocalPlayer;
        if (player == null) {
            failureReason = "local player is unavailable";
            failureKind = FormationAnchorFailureKind.ConfigurationError;
            return false;
        }

        switch (anchor.Kind) {
            case FormationAnchorKind.Default:
                return TryResolvePointOneAnchor(config, formation, out resolved, out failureReason, out failureKind);
            case FormationAnchorKind.Self:
                resolved = new FormationResolvedAnchor(
                    player.Position,
                    player.Rotation,
                    DalamudApi.PlayerState.ContentId,
                    GetLocalPlayerNameWorld(),
                    player.GameObjectId);
                return true;
            case FormationAnchorKind.Sender:
                if (string.IsNullOrWhiteSpace(anchor.Name)) {
                    failureReason = "sender name is empty";
                    failureKind = FormationAnchorFailureKind.AnchorNameEmpty;
                    return false;
                }

                if (!TryResolveNamed(anchor.Name, out resolved, out failureReason, out failureKind))
                    return false;

                resolved = resolved with { ContentId = ResolveContentIdFromName(config, resolved.Name) };
                return true;
            case FormationAnchorKind.Target:
                if (player.TargetObject == null) {
                    failureReason = "no target selected";
                    failureKind = FormationAnchorFailureKind.NoTargetSelected;
                    return false;
                }

                resolved = new FormationResolvedAnchor(
                    player.TargetObject.Position,
                    player.TargetObject.Rotation,
                    null,
                    player.TargetObject.Name.TextValue,
                    player.TargetObject.GameObjectId);
                return true;
            case FormationAnchorKind.FocusTarget:
                var focusTarget = DalamudApi.TargetManager.FocusTarget;
                if (focusTarget == null) {
                    failureReason = "no focus target selected";
                    failureKind = FormationAnchorFailureKind.NoFocusTargetSelected;
                    return false;
                }

                resolved = new FormationResolvedAnchor(
                    focusTarget.Position,
                    focusTarget.Rotation,
                    null,
                    focusTarget.Name.TextValue,
                    focusTarget.GameObjectId);
                return true;
            case FormationAnchorKind.Named:
                if (string.Equals(anchor.Name, "<t>", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(anchor.Name, "[t]", StringComparison.OrdinalIgnoreCase)) {
                    if (player.TargetObject == null) {
                        failureReason = "no target selected";
                        failureKind = FormationAnchorFailureKind.NoTargetSelected;
                        return false;
                    }

                    resolved = new FormationResolvedAnchor(
                        player.TargetObject.Position,
                        player.TargetObject.Rotation,
                        null,
                        player.TargetObject.Name.TextValue,
                        player.TargetObject.GameObjectId);
                    return true;
                }

                if (string.Equals(anchor.Name, "<f>", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(anchor.Name, "[f]", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(anchor.Name, "<focus>", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(anchor.Name, "[focus]", StringComparison.OrdinalIgnoreCase)) {
                    var namedFocus = DalamudApi.TargetManager.FocusTarget;
                    if (namedFocus == null) {
                        failureReason = "no focus target selected";
                        failureKind = FormationAnchorFailureKind.NoFocusTargetSelected;
                        return false;
                    }

                    resolved = new FormationResolvedAnchor(
                        namedFocus.Position,
                        namedFocus.Rotation,
                        null,
                        namedFocus.Name.TextValue,
                        namedFocus.GameObjectId);
                    return true;
                }

                if (!TryResolveNamed(anchor.Name ?? string.Empty, out resolved, out failureReason, out failureKind))
                    return false;

                resolved = resolved with { ContentId = ResolveContentIdFromName(config, resolved.Name) };
                return true;
            default:
                failureReason = $"unsupported anchor kind {anchor.Kind}";
                failureKind = FormationAnchorFailureKind.Unsupported;
                return false;
        }
    }

    public static bool TryResolveNamed(
        string objectName,
        out FormationResolvedAnchor resolved,
        out string failureReason,
        out FormationAnchorFailureKind failureKind) {
        resolved = new FormationResolvedAnchor(default, default);
        failureReason = string.Empty;
        failureKind = FormationAnchorFailureKind.None;

        objectName = FormationCharacterName.NormalizeWorldSeparator(objectName);
        if (string.IsNullOrWhiteSpace(objectName)) {
            failureReason = "anchor name is empty";
            failureKind = FormationAnchorFailureKind.AnchorNameEmpty;
            return false;
        }

        var candidates = DalamudApi.ObjectTable
            .Where(actor => actor != null && actor.Name.TextValue.Length > 0)
            .Select(actor => {
                var name = actor!.Name.TextValue;
                var fullName = name;
                if (actor.ObjectKind == ObjectKind.Pc &&
                    actor is IPlayerCharacter player &&
                    player.HomeWorld.ValueNullable is { } world)
                    fullName = $"{name}@{world.Name}";

                return new AnchorCandidate(
                    actor,
                    FormationCharacterName.NormalizeWorldSeparator(name),
                    FormationCharacterName.NormalizeWorldSeparator(fullName));
            })
            .ToList();

        AnchorCandidate? match =
            candidates.FirstOrDefault(candidate => candidate.FullName.Equals(objectName, StringComparison.InvariantCultureIgnoreCase))
            ?? candidates.FirstOrDefault(candidate => candidate.Name.Equals(objectName, StringComparison.InvariantCultureIgnoreCase))
            ?? candidates.FirstOrDefault(candidate => candidate.FullName.Contains(objectName, StringComparison.InvariantCultureIgnoreCase))
            ?? candidates.FirstOrDefault(candidate => candidate.Name.Contains(objectName, StringComparison.InvariantCultureIgnoreCase));

        if (match == null) {
            failureReason = $"anchor not visible: \"{objectName}\"";
            failureKind = FormationAnchorFailureKind.AnchorNotVisible;
            return false;
        }

        resolved = new FormationResolvedAnchor(
            match.Actor.Position,
            match.Actor.Rotation,
            null,
            match.FullName,
            match.Actor.GameObjectId);
        return true;
    }

    private static bool TryResolvePointOneAnchor(
        Configuration config,
        Formation formation,
        out FormationResolvedAnchor resolved,
        out string failureReason,
        out FormationAnchorFailureKind failureKind) {
        resolved = new FormationResolvedAnchor(default, default);
        failureKind = FormationAnchorFailureKind.None;
        if (!FormationPointMovement.TryGetPointOneAnchorCid(formation, config.CidsGroups, out var anchorCid, out failureReason)) {
            failureKind = FormationAnchorFailureKind.ConfigurationError;
            return false;
        }

        if (anchorCid == DalamudApi.PlayerState.ContentId) {
            var player = DalamudApi.ObjectTable.LocalPlayer;
            if (player == null) {
                failureReason = "local point-1 anchor is unavailable";
                failureKind = FormationAnchorFailureKind.ConfigurationError;
                return false;
            }

            resolved = new FormationResolvedAnchor(player.Position, player.Rotation, anchorCid, GetLocalPlayerNameWorld(), player.GameObjectId);
            return true;
        }

        var configuredName = config.Characters.FirstOrDefault(character => character.Cid == anchorCid)?.Name;
        if (string.IsNullOrWhiteSpace(configuredName)) {
            failureReason = $"point 1 character {anchorCid} is not configured";
            failureKind = FormationAnchorFailureKind.ConfigurationError;
            return false;
        }

        if (TryResolveNamed(configuredName, out resolved, out failureReason, out failureKind)) {
            resolved = resolved with { ContentId = anchorCid };
            return true;
        }

        return false;
    }

    private static string GetLocalPlayerNameWorld() {
        var name = FormationCharacterName.NormalizeWorldSeparator(DalamudApi.PlayerState.CharacterName);
        if (string.IsNullOrWhiteSpace(name))
            return string.Empty;

        var world = FormationCharacterName.NormalizeWorldSeparator(DalamudApi.PlayerState.HomeWorld.Value.Name.ToString());
        return string.IsNullOrWhiteSpace(world) ? name : $"{name}@{world}";
    }

    private static ulong? ResolveContentIdFromName(Configuration config, string actorFullName) {
        actorFullName = FormationCharacterName.NormalizeWorldSeparator(actorFullName);
        if (string.IsNullOrWhiteSpace(actorFullName))
            return null;

        ulong? bestMatch = null;
        var bestScore = -1;

        foreach (var character in config.Characters) {
            if (string.IsNullOrWhiteSpace(character.Name))
                continue;

            var score = FormationCharacterName.MatchScore(character.Name, actorFullName);
            if (score > bestScore) {
                bestScore = score;
                bestMatch = character.Cid;
            }
        }

        return bestScore >= 0 ? bestMatch : null;
    }

    private sealed record AnchorCandidate(IGameObject Actor, string Name, string FullName);
}
