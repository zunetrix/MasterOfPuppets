using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

using Dalamud.Plugin.Services;

namespace MasterOfPuppets.Ipc;

public record PeerCharacterInfo(
    ulong ContentId,
    string CharacterName,
    string HomeWorld,
    uint HomeWorldId,
    string CurrentWorld,
    uint CurrentWorldId,
    DateTime LastSeen = default,
    string InstanceId = ""
);

internal partial class IpcProvider {
    /// <summary>
    /// Online peers (including self) ordered by ContentId, so every client computes the same order.
    /// Presence comes from the <see cref="PeerNetwork"/> (event driven, see ZuneCommon.Peers).
    /// </summary>
    public IReadOnlyList<PeerCharacterInfo> GetOnlinePeers() =>
        _peers.OnlinePeers.Select(ToCharacterInfo).ToList();

    internal static PeerCharacterInfo ToCharacterInfo(Peer peer) {
        var p = peer.Presence;
        return new PeerCharacterInfo(
            p.ContentId,
            p.Name,
            WorldHelper.GetWorld(p.HomeWorldId)?.Name.ToString() ?? "",
            p.HomeWorldId,
            WorldHelper.GetWorld(p.CurrentWorldId)?.Name.ToString() ?? "",
            p.CurrentWorldId,
            peer.LastSeen,
            peer.InstanceId);
    }

    /// <summary>Asks every peer to answer now (refreshes the peer list).</summary>
    public void PingPeers() => _peers.Ping();

    public void Tick(IFramework framework) {
        TickConfigurationBroadcast();
    }

    internal void BroadcastCharacterData(IpcMessageType type) {
        if (!DalamudApi.PlayerState.IsLoaded) return;

        BroadCast(IpcMessage.Create(
            type,
            new CharacterDataPayload {
                ContentId = DalamudApi.PlayerState.ContentId,
                HomeWorldId = DalamudApi.PlayerState.HomeWorld.RowId,
                CurrentWorldId = DalamudApi.PlayerState.CurrentWorld.RowId,
            },
            DalamudApi.PlayerState.CharacterName,
            DalamudApi.PlayerState.HomeWorld.ValueNullable?.Name.ToString() ?? "",
            DalamudApi.PlayerState.CurrentWorld.ValueNullable?.Name.ToString() ?? ""
        ).Serialize(), includeSelf: true);
    }

    internal void BroadcastTargetedCharacterData(IpcMessageType type, long targetId) {
        if (!DalamudApi.PlayerState.IsLoaded) return;

        BroadCast(IpcMessage.Create(
            type,
            new CharacterDataPayload {
                ContentId = DalamudApi.PlayerState.ContentId,
                HomeWorldId = DalamudApi.PlayerState.HomeWorld.RowId,
                CurrentWorldId = DalamudApi.PlayerState.CurrentWorld.RowId,
            },
            DalamudApi.PlayerState.CharacterName,
            DalamudApi.PlayerState.HomeWorld.ValueNullable?.Name.ToString() ?? "",
            DalamudApi.PlayerState.CurrentWorld.ValueNullable?.Name.ToString() ?? "",
            targetId.ToString()
        ).Serialize(), includeSelf: true);
    }

    internal static PeerCharacterInfo ParseCharacterInfo(IpcMessage message) {
        var p = message.DataStruct<CharacterDataPayload>();
        var name = message.StringData?.ElementAtOrDefault(0) ?? "";
        var homeWorld = message.StringData?.ElementAtOrDefault(1) ?? "";
        var currentWorld = message.StringData?.ElementAtOrDefault(2) ?? "";
        return new PeerCharacterInfo(p.ContentId, name, homeWorld, p.HomeWorldId, currentWorld, p.CurrentWorldId,
            InstanceId: message.InstanceId ?? "");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CharacterDataPayload {
        public ulong ContentId;
        public uint HomeWorldId;
        public uint CurrentWorldId;
    }
}
