using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

using ProtoBuf;

namespace MasterOfPuppets.Ipc;

internal enum UnlockCategory {
    Emotes,
    FaceWear,
    FashionAccessories,
    Items,
    Minions,
    Mounts,
}

/// <summary>
/// What each client has unlocked, kept per peer so the action widgets can show what every peer has in common
/// (and who lacks an item).
/// <para>
/// Each client reads its own unlocked state once after login (and again on "sync") and puts a stamp of it in its
/// peer presence (<see cref="PeerPresence.DataStamp"/>). When a peer's stamp differs from the copy kept here, only
/// that peer is asked for its state; nothing is exchanged while the stamps match. The common sets are computed here,
/// from the online peers' copies, whenever a copy or the online peers change.
/// </para>
/// </summary>
internal partial class IpcProvider {
    private static readonly TimeSpan UnlockRequestRetry = TimeSpan.FromSeconds(5);
    private static readonly UnlockCategory[] UnlockCategories = Enum.GetValues<UnlockCategory>();

    [ProtoContract]
    internal sealed class UnlockedStatePayload {
        [ProtoMember(1)] public ulong ContentId { get; set; }
        [ProtoMember(2)] public ulong Stamp { get; set; }
        [ProtoMember(3)] public uint[] Emotes { get; set; } = [];
        [ProtoMember(4)] public uint[] FaceWear { get; set; } = [];
        [ProtoMember(5)] public uint[] FashionAccessories { get; set; } = [];
        [ProtoMember(6)] public uint[] Items { get; set; } = [];
        [ProtoMember(7)] public uint[] Minions { get; set; } = [];
        [ProtoMember(8)] public uint[] Mounts { get; set; } = [];

        public uint[] Get(UnlockCategory category) => category switch {
            UnlockCategory.Emotes => Emotes,
            UnlockCategory.FaceWear => FaceWear,
            UnlockCategory.FashionAccessories => FashionAccessories,
            UnlockCategory.Items => Items,
            UnlockCategory.Minions => Minions,
            UnlockCategory.Mounts => Mounts,
            _ => [],
        } ?? [];

        /// <summary>FNV-1a over every category, in order.</summary>
        public ulong ComputeStamp() {
            var hash = 14695981039346656037UL;
            foreach (var category in UnlockCategories) {
                var ids = Get(category);
                hash = (hash ^ (ulong)ids.Length) * 1099511628211UL;
                foreach (var id in ids)
                    hash = (hash ^ id) * 1099511628211UL;
            }
            return hash == 0 ? 1 : hash;
        }
    }

    private sealed class PeerUnlocks {
        public required ulong Stamp { get; init; }
        public required Dictionary<UnlockCategory, HashSet<uint>> Sets { get; init; }
    }

    private UnlockedStatePayload? _localUnlocks;
    // framework thread only
    private readonly Dictionary<ulong, PeerUnlocks> _peerUnlocks = new();
    private readonly Dictionary<ulong, DateTime> _unlockRequests = new();
    private Dictionary<UnlockCategory, HashSet<uint>> _commonUnlocks = UnlockCategories.ToDictionary(c => c, _ => new HashSet<uint>());
    private int _unlockedStateVersion;

    public HashSet<uint> CommonEmotes => GetCommon(UnlockCategory.Emotes);
    public HashSet<uint> CommonFaceWear => GetCommon(UnlockCategory.FaceWear);
    public HashSet<uint> CommonFashionAccessories => GetCommon(UnlockCategory.FashionAccessories);
    public HashSet<uint> CommonItems => GetCommon(UnlockCategory.Items);
    public HashSet<uint> CommonMinions => GetCommon(UnlockCategory.Minions);
    public HashSet<uint> CommonMounts => GetCommon(UnlockCategory.Mounts);

    /// <summary>
    /// Ids every online peer (with known data) has unlocked; empty when no peer data is known yet.
    /// Do not change the returned set.
    /// </summary>
    public HashSet<uint> GetCommon(UnlockCategory category) => Volatile.Read(ref _commonUnlocks)[category];

    /// <summary>Changes whenever the common sets are recomputed: widgets filter again when it moves.</summary>
    public int UnlockedStateVersion => Volatile.Read(ref _unlockedStateVersion);

    /// <summary>Stamp of this client's unlocked state (0 until read after login).</summary>
    public ulong LocalUnlockStamp => Volatile.Read(ref _localUnlocks)?.Stamp ?? 0;

    /// <summary>Every online peer's data is known and up to date.</summary>
    public bool UnlockedStateInSync => RemoteOnlinePeers().All(p => _peerUnlocks.TryGetValue(p.ContentId, out var u) && u.Stamp == p.Presence.DataStamp);

    /// <summary>Names of the online peers whose known data lacks <paramref name="id"/> (framework thread).</summary>
    public IReadOnlyList<string> GetPeersMissing(UnlockCategory category, uint id) =>
        RemoteOnlinePeers()
            .Where(p => _peerUnlocks.TryGetValue(p.ContentId, out var u) && !u.Sets[category].Contains(id))
            .Select(p => p.Name)
            .ToList();

    internal enum PeerUnlockSync {
        /// <summary>The peer has not read its unlocks yet (stamp 0).</summary>
        Unknown,
        NotReceived,
        Outdated,
        Synced,
    }

    /// <summary>Whether the copy of the peer's unlocked state kept here is current (framework thread).</summary>
    public PeerUnlockSync GetUnlockSync(Peer peer) {
        if (peer.Presence.DataStamp == 0) return PeerUnlockSync.Unknown;
        if (!_peerUnlocks.TryGetValue(peer.ContentId, out var known)) return PeerUnlockSync.NotReceived;
        return known.Stamp == peer.Presence.DataStamp ? PeerUnlockSync.Synced : PeerUnlockSync.Outdated;
    }

    /// <summary>"\n\nMissing on: ..." for a tooltip, or empty when every online peer has it (framework thread).</summary>
    public string MissingOnPeersText(UnlockCategory category, uint id) {
        var missing = GetPeersMissing(category, id);
        return missing.Count == 0 ? string.Empty : $"\n\nMissing on: {string.Join(", ", missing)}";
    }

    /// <summary>
    /// Reads this client's unlocked state again (framework thread). When it changed, the new stamp goes out with the
    /// presence and the other clients fetch it.
    /// </summary>
    public void RefreshLocalUnlockedState() {
        if (!DalamudApi.PlayerState.IsLoaded) return;

        var payload = new UnlockedStatePayload {
            ContentId = DalamudApi.PlayerState.ContentId,
            Emotes = EmoteHelper.GetUnlockedItemsIds(),
            FaceWear = FacewearHelper.GetUnlockedItemsIds(),
            FashionAccessories = FashionAccessoriesHelper.GetUnlockedItemsIds(),
            Items = ItemHelper.GetUnlockedItemsIds(),
            Minions = MinionHelper.GetUnlockedItemsIds(),
            Mounts = MountHelper.GetUnlockedItemsIds(),
        };
        payload.Stamp = payload.ComputeStamp();

        var previous = Volatile.Read(ref _localUnlocks);
        Volatile.Write(ref _localUnlocks, payload);
        if (previous == null || previous.Stamp != payload.Stamp || previous.ContentId != payload.ContentId)
            _peers.MarkLocalChanged();
    }

    /// <summary>
    /// "Sync" button: every client (this one included) reads its unlocked state again and sends it.
    /// Framework thread.
    /// </summary>
    public void RequestUnlockedState() {
        RefreshLocalUnlockedState();
        _unlockRequests.Clear();
        BroadCast(IpcMessage.Create(IpcMessageType.RequestUnlockedState, 0UL, "refresh").Serialize(), includeSelf: false);
    }

    /// <summary>Answers a request: refreshes first when asked to, then sends this client's state (framework thread).</summary>
    internal void AnswerUnlockedStateRequest(ulong targetContentId, bool refresh) {
        if (targetContentId != 0 && targetContentId != DalamudApi.PlayerState.ContentId) return;
        if (refresh || Volatile.Read(ref _localUnlocks) == null) RefreshLocalUnlockedState();

        var payload = Volatile.Read(ref _localUnlocks);
        if (payload == null) return;
        BroadCast(IpcMessage.Create(IpcMessageType.UnlockedState, payload.ProtoSerialize()).Serialize(), includeSelf: false);
    }

    /// <summary>A peer's unlocked state arrived (framework thread).</summary>
    internal void RecordUnlockedState(UnlockedStatePayload payload) {
        if (payload.ContentId == 0 || payload.ContentId == DalamudApi.PlayerState.ContentId) return;

        _peerUnlocks[payload.ContentId] = new PeerUnlocks {
            Stamp = payload.Stamp,
            Sets = UnlockCategories.ToDictionary(c => c, c => payload.Get(c).ToHashSet()),
        };
        _unlockRequests.Remove(payload.ContentId);
        RecomputeCommonUnlocks();
    }

    /// <summary>The online peers changed: fetch the state of peers whose stamp differs, recompute the common sets.</summary>
    private void OnPeersChanged() {
        var now = DateTime.UtcNow;
        foreach (var peer in RemoteOnlinePeers()) {
            var stamp = peer.Presence.DataStamp;
            if (stamp == 0) continue;
            if (_peerUnlocks.TryGetValue(peer.ContentId, out var known) && known.Stamp == stamp) continue;
            if (_unlockRequests.TryGetValue(peer.ContentId, out var askedAt) && now - askedAt < UnlockRequestRetry) continue;

            _unlockRequests[peer.ContentId] = now;
            BroadCast(IpcMessage.Create(IpcMessageType.RequestUnlockedState, peer.ContentId).Serialize(), includeSelf: false);
        }

        RecomputeCommonUnlocks();
    }

    private void RecomputeCommonUnlocks() {
        var known = RemoteOnlinePeers()
            .Select(p => _peerUnlocks.GetValueOrDefault(p.ContentId))
            .OfType<PeerUnlocks>()
            .ToList();

        var common = new Dictionary<UnlockCategory, HashSet<uint>>();
        foreach (var category in UnlockCategories) {
            HashSet<uint>? set = null;
            foreach (var unlocks in known) {
                if (set == null) set = [.. unlocks.Sets[category]];
                else set.IntersectWith(unlocks.Sets[category]);
            }
            common[category] = set ?? [];
        }

        Volatile.Write(ref _commonUnlocks, common);
        Interlocked.Increment(ref _unlockedStateVersion);
    }

    private IEnumerable<Peer> RemoteOnlinePeers() => _peers.OnlinePeers.Where(p => !p.IsLocal && p.ContentId != 0);
}
