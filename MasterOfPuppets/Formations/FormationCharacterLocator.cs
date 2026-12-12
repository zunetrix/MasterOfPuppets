using System.Collections.Generic;
using System.Linq;

using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;

namespace MasterOfPuppets.Formations;

/// <summary>Finds configured characters in the object table (by name, exact or same base name).</summary>
internal static class FormationCharacterLocator {
    /// <summary>The visible characters among <paramref name="cids"/>, the local one included.</summary>
    public static Dictionary<ulong, IGameObject> FindVisible(Configuration config, IEnumerable<ulong> cids) {
        var result = new Dictionary<ulong, IGameObject>();
        var player = DalamudApi.ObjectTable.LocalPlayer;
        var localCid = DalamudApi.PlayerState.ContentId;
        var wanted = new List<(ulong Cid, string Name)>();
        foreach (var cid in cids.Distinct()) {
            if (cid == 0) continue;
            if (cid == localCid && player != null) {
                result[cid] = player;
                continue;
            }
            var name = config.Characters.FirstOrDefault(c => c.Cid == cid)?.Name;
            if (!string.IsNullOrWhiteSpace(name))
                wanted.Add((cid, name));
        }
        if (wanted.Count == 0)
            return result;

        foreach (var obj in DalamudApi.ObjectTable) {
            if (obj is not IPlayerCharacter pc || obj.ObjectKind != ObjectKind.Pc)
                continue;
            var fullName = pc.HomeWorld.ValueNullable is { } world ? $"{pc.Name.TextValue}@{world.Name}" : pc.Name.TextValue;
            for (var i = wanted.Count - 1; i >= 0; i--) {
                if (FormationCharacterName.MatchScore(wanted[i].Name, fullName) < int.MaxValue - 1)
                    continue;
                result[wanted[i].Cid] = pc;
                wanted.RemoveAt(i);
            }
            if (wanted.Count == 0)
                break;
        }
        return result;
    }
}
