using System.Collections.Generic;

using ProtoBuf;

namespace MasterOfPuppets.Ipc;

/// <summary>
/// An auto formation sent to every client (<see cref="IpcMessageType.ExecuteAutoFormation"/>). Self-contained:
/// the receivers need neither the configuration nor the shape generator. Each client looks for its own CID in
/// <see cref="Slots"/> and moves to <c>FormationMath.ToMopWorld(offset, angle, anchor, AnchorRotation)</c>.
/// </summary>
[ProtoContract]
internal sealed class AutoFormationPayload {
    [ProtoMember(1)] public uint TerritoryId { get; set; }
    [ProtoMember(2)] public float AnchorX { get; set; }
    [ProtoMember(3)] public float AnchorY { get; set; }
    [ProtoMember(4)] public float AnchorZ { get; set; }
    /// <summary>Rotation of the frame the slots are expressed in (game radians).</summary>
    [ProtoMember(5)] public float AnchorRotation { get; set; }
    /// <summary>Anchor character or object (0 = fixed position): lets the Natural mode follow it.</summary>
    [ProtoMember(6)] public ulong AnchorGameObjectId { get; set; }
    [ProtoMember(7)] public ulong AnchorContentId { get; set; }
    [ProtoMember(8)] public string AnchorName { get; set; } = string.Empty;
    [ProtoMember(9)] public string MovementMode { get; set; } = string.Empty;
    /// <summary>Increases with every execution from the same caller; a receiver ignores an older one.</summary>
    [ProtoMember(10)] public long Sequence { get; set; }
    /// <summary>Clients farther than this from their slot ignore the command (0 = no limit).</summary>
    [ProtoMember(11)] public float MaxDistance { get; set; }
    [ProtoMember(12)] public List<AutoFormationPayloadSlot> Slots { get; set; } = [];
}

[ProtoContract]
internal sealed class AutoFormationPayloadSlot {
    [ProtoMember(1)] public ulong Cid { get; set; }
    [ProtoMember(2)] public float OffsetX { get; set; }
    [ProtoMember(3)] public float OffsetZ { get; set; }
    [ProtoMember(4)] public float AngleDegrees { get; set; }
}
