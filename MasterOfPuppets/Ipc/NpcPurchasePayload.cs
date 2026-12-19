using System.Collections.Generic;

using ProtoBuf;

namespace MasterOfPuppets.Ipc;

/// <summary>
/// A purchase the shop mirror client made at an NPC (<see cref="IpcMessageType.NpcPurchase"/>). Self-contained:
/// each receiver opens the same shop on its own (interacts with the nearest NPC with <see cref="NpcBaseId"/>, then
/// picks <see cref="Menu"/>), finds <see cref="ItemId"/> in its own list and buys <see cref="Quantity"/>.
/// </summary>
[ProtoContract]
internal sealed class NpcPurchasePayload {
    [ProtoMember(1)] public uint TerritoryId { get; set; }
    /// <summary>ENpcBase row of the vendor (IGameObject.BaseId).</summary>
    [ProtoMember(2)] public uint NpcBaseId { get; set; }
    [ProtoMember(3)] public string NpcName { get; set; } = string.Empty;
    [ProtoMember(4)] public float NpcX { get; set; }
    [ProtoMember(5)] public float NpcY { get; set; }
    [ProtoMember(6)] public float NpcZ { get; set; }
    /// <summary>Shop window the item was bought in (Shop, ShopExchangeCurrency, ShopExchangeItem).</summary>
    [ProtoMember(7)] public string ShopAddon { get; set; } = string.Empty;
    [ProtoMember(8)] public uint ItemId { get; set; }
    /// <summary>Units that entered the sender's inventory (a gear piece bought 3 times = 3).</summary>
    [ProtoMember(9)] public int Quantity { get; set; }
    /// <summary>NPC menu choices that led to the shop, in order (may be empty: some vendors open the shop directly).</summary>
    [ProtoMember(10)] public List<NpcMenuStep> Menu { get; set; } = [];
}

[ProtoContract]
internal sealed class NpcMenuStep {
    /// <summary>SelectString or SelectIconString.</summary>
    [ProtoMember(1)] public string Addon { get; set; } = string.Empty;
    [ProtoMember(2)] public string Text { get; set; } = string.Empty;
    [ProtoMember(3)] public int Index { get; set; }

    public override string ToString() => $"{Addon}[{Index}] \"{Text}\"";
}
