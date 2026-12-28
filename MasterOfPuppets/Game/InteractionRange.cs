using System;

using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;

using FFXIVClientStructs.FFXIV.Client.Game.Event;

using MasterOfPuppets.Extensions;

using GameObjectStruct = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace MasterOfPuppets;

/// <summary>
/// From how far an object can be interacted with, so a move to it can end there instead of pushing against its body.
/// </summary>
internal static unsafe class InteractionRange {
    /// <summary>Stops a little inside the range, so the interaction does not fail at its very edge.</summary>
    private const float Margin = 0.5f;

    // The door, repair and shop flows interacted from here before; kept for when the game's check says no
    private const float CloseDistance = 3.5f;

    /// <summary>Kept from a character or an enemy, besides the two bodies.</summary>
    private const float CharacterDistance = 3f;

    public const string RangeOption = "range";

    /// <summary>
    /// Horizontal distance to stop at, for two bodies whose radii add up to <paramref name="combinedRadius"/>.
    /// Null for what the game has no such range for (characters, enemies).
    /// </summary>
    public static float? GetReach(ObjectKind kind, float combinedRadius) => kind switch {
        ObjectKind.EventNpc => 6f + combinedRadius - Margin,
        ObjectKind.EventObj => 3.6f + combinedRadius - Margin,
        ObjectKind.GatheringPoint => 3f + combinedRadius - Margin,
        _ => null,
    };

    /// <summary>
    /// <paramref name="text"/> is the option of the move commands that ends the move in range of the target.
    /// </summary>
    public static bool IsRangeOption(string? text) => string.Equals(text?.Trim(), RangeOption, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The local player is in reach of <paramref name="target"/>. Aetherytes and shards use the range of the travel
    /// flows; for what can be interacted with, the game itself has to agree. Framework thread only.
    /// </summary>
    public static bool IsInReach(IGameObject target) {
        var player = DalamudApi.ObjectTable.LocalPlayer;
        if (player == null || !target.IsValid())
            return false;
        if (AethernetCatalog.IsAethernetObject(target))
            return AethernetCatalog.IsInInteractRange(player.Position, target);

        var playerStruct = (GameObjectStruct*)player.Address;
        var targetStruct = (GameObjectStruct*)target.Address;
        var events = EventFramework.Instance();
        if (playerStruct == null || targetStruct == null || events == null)
            return false;

        var bodies = playerStruct->GetRadius() + targetStruct->GetRadius();
        var distance = player.Position.Distance2D(target.Position);
        if (GetReach(target.ObjectKind, bodies) is not { } reach)
            return distance <= CharacterDistance + bodies;
        return distance <= reach && events->CheckInteractRange(playerStruct, targetStruct, 1, false);
    }

    /// <summary>In reach, or so close that the interaction is worth trying anyway.</summary>
    public static bool CanTryInteract(IGameObject target) =>
        DalamudApi.ObjectTable.LocalPlayer is { } player
        && (player.Position.Distance2D(target.Position) <= CloseDistance || IsInReach(target));
}
