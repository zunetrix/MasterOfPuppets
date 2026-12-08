using System;
using System.Linq;
using System.Numerics;

using Dalamud.Game.ClientState.Objects.Types;

using BattleChara = FFXIVClientStructs.FFXIV.Client.Game.Character.BattleChara;
using ObjectKind = Dalamud.Game.ClientState.Objects.Enums.ObjectKind;

namespace MasterOfPuppets;

public static class GameTargetManager {

    /// <summary>
    /// The targeted player's content id and "Name@HomeWorld" (the format of the character list), or null when the
    /// target is not a player or its content id is not loaded. Call on the framework thread.
    /// </summary>
    public static unsafe (ulong Cid, string FullName)? GetTargetPlayerInfo() {
        if (DalamudApi.TargetManager.Target is not Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter player)
            return null;

        // Dalamud's IPlayerCharacter has no content id; the client struct does
        var cid = ((FFXIVClientStructs.FFXIV.Client.Game.Character.Character*)player.Address)->ContentId;
        if (cid == 0) return null;

        var world = player.HomeWorld.ValueNullable?.Name.ToString() ?? string.Empty;
        var name = player.Name.TextValue;
        return (cid, world.Length > 0 ? $"{name}@{world}" : name);
    }

    internal static void TargetNearestObjectInternal(Func<IGameObject, bool> match) {
        DalamudApi.Framework.RunOnFrameworkThread(() => {
            var player = DalamudApi.ObjectTable.LocalPlayer;
            if (player == null) return;

            IGameObject? closest = null;
            var closestDistSq = float.MaxValue;

            foreach (var actor in DalamudApi.ObjectTable) {
                if (actor == null) continue;
                if (!actor.IsTargetable) continue;
                if (!match(actor)) continue;

                var distSq = actor.DistanceSquaredTo(player);
                if (distSq >= closestDistSq) continue;

                closest = actor;
                closestDistSq = distSq;
            }

            if (closest != null)
                DalamudApi.TargetManager.Target = closest;
        });
    }

    public static void TargetNearestAetheryte() {
        // aetheryte or aethernet shard (residential shards may be event objects)
        TargetNearestObjectInternal(AethernetCatalog.IsAethernetObject);
    }

    public static void TargetObject(string objectName) {
        if (string.IsNullOrWhiteSpace(objectName)) {
            DalamudApi.PluginLog.Warning($"Invalid target: \"{objectName}\"");
            return;
        }

        TargetNearestObjectInternal(actor =>
        actor.Name.TextValue.Contains(objectName, StringComparison.InvariantCultureIgnoreCase)
        || (actor.GetPlayerNameWorld()?.Contains(objectName, StringComparison.InvariantCultureIgnoreCase) ?? false)
        );
    }

    public static void TargetObject(ulong objectId) {
        TargetNearestObjectInternal(actor => actor.GameObjectId == objectId);
    }

    public static unsafe void TargetOf(string assistName) {
        if (string.IsNullOrWhiteSpace(assistName)) {
            DalamudApi.PluginLog.Warning($"Invalid target of: \"{assistName}\"");
            return;
        }

        DalamudApi.Framework.RunOnFrameworkThread(() => {
            var player = DalamudApi.ObjectTable.LocalPlayer;
            if (player == null) return;

            IGameObject? closestMatch = null;
            var closestDistSq = float.MaxValue;

            foreach (var actor in DalamudApi.ObjectTable) {
                if (actor == null) continue;
                if (!actor.IsTargetable) continue;

                var lookupName = actor.Name.TextValue;
                if (actor.ObjectKind == ObjectKind.Pc) {
                    lookupName = actor.GetPlayerNameWorld();
                }

                if (!lookupName.Contains(assistName, StringComparison.InvariantCultureIgnoreCase)) continue;
                var distSq = actor.DistanceSquaredTo(player);
                if (distSq >= closestDistSq) continue;

                closestMatch = actor;
                closestDistSq = distSq;
            }

            if (closestMatch?.TargetObject == null) return;
            if (!closestMatch.IsTargetable) return;

            DalamudApi.PluginLog.Debug($"targeting: {closestMatch.TargetObject.Name.TextValue}");
            DalamudApi.TargetManager.Target = closestMatch.TargetObject;
        });
    }

    public static void TargetClear() {
        DalamudApi.Framework.RunOnFrameworkThread(() => {
            DalamudApi.TargetManager.Target = null;
        });
    }

    public static unsafe void TargetMyMinion() {
        DalamudApi.Framework.RunOnFrameworkThread(() => {
            var localPlayer = DalamudApi.ObjectTable.LocalPlayer;
            if (localPlayer == null) return;

            var minion = ((BattleChara*)localPlayer.Address)->CompanionData.CompanionObject;
            if (minion == null || minion->Character.BaseId == 0) return;

            var minionObj = DalamudApi.ObjectTable.FirstOrDefault(o => o.Address == (nint)minion);
            if (minionObj == null) return;

            DalamudApi.TargetManager.Target = minionObj;
        });
    }

    public static Vector3? GetTargetPosition() =>
        DalamudApi.ObjectTable.LocalPlayer?.TargetObject?.Position;

    public static Vector3 GetTargetOffsetFromMe() {
        var target = DalamudApi.ObjectTable.LocalPlayer?.TargetObject?.Position;
        var origin = DalamudApi.ObjectTable.LocalPlayer?.Position;
        if (!target.HasValue || !origin.HasValue) return default;
        return target.Value - origin.Value;
    }

    public static ulong? GetTargetObjectId() =>
        DalamudApi.ObjectTable.LocalPlayer?.TargetObject?.GameObjectId;

    public static string GetTargetName() {
        var target = DalamudApi.ObjectTable.LocalPlayer?.TargetObject;
        if (target == null)
            return string.Empty;

        return target.GetPlayerNameWorld() ?? target.Name.TextValue;
    }

    public static string GetFocusTargetName() {
        var focusTarget = DalamudApi.TargetManager.FocusTarget;
        if (focusTarget == null)
            return string.Empty;

        return focusTarget.GetPlayerNameWorld() ?? focusTarget.Name.TextValue;
    }

    public static void InteractWithTarget() {
        DalamudApi.Framework.RunOnTick(() => {
            DalamudApi.ObjectTable.LocalPlayer?.TargetObject?.Interact();
        });
    }

    public static void InteractWithMyTarget(ulong objectId) {
        TargetThenInteract(() => TargetObject(objectId));
    }

    internal static void TargetThenInteract(Action setTarget, Action? afterInteract = null) {
        setTarget();
        var ok = false;
        Coroutine.StartRunOnFramework(
            runFunction: () => { },
            stopWhen: () => ok = DalamudApi.ObjectTable.LocalPlayer?.TargetObject != null,
            callback: () => {
                if (!ok) return;
                var target = DalamudApi.ObjectTable.LocalPlayer?.TargetObject;
                if (target == null) return;
                target.Interact();
                if (afterInteract == null) return;
                Coroutine.StartRunOnFramework(
                    runFunction: () => { },
                    timeoutMs: 500,
                    callback: () => DalamudApi.Framework.RunOnTick(afterInteract));
            },
            timeoutMs: 2000);
    }
}
