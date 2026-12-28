using System.Runtime.InteropServices;

using FFXIVClientStructs.FFXIV.Client.Game.Control;

namespace MasterOfPuppets;

// from: bossmod
/// <summary>Fields of the character's MoveController that ClientStructs does not map.</summary>
[StructLayout(LayoutKind.Explicit, Size = 0x440)]
internal struct MoveControllerEx {
    /// <summary>
    /// The angle the character is turning to. Set it along with the rotation, or the game turns the character back
    /// on the next frame.
    /// </summary>
    [FieldOffset(0x1D0)] public float DesiredRotation;
}

/// <summary>What the game does with an <see cref="AutoMoveRequest"/>. The other values were seen but not identified.</summary>
internal enum AutoMoveKind : byte {
    None = 0,
    Cancel = 1,
    // Unknown2 = 2,
    Follow = 4,
    // Unknown3 = 3,
    // Unknown5 = 5
}

/// <summary>
/// The automatic move asked of the game, which reads and clears it on its next update. This is what /follow writes.
/// It is the field at 0x450 of the game's move control object, not mapped by ClientStructs.
/// </summary>
[StructLayout(LayoutKind.Explicit, Size = 0x10)]
internal struct AutoMoveRequest {
    /// <summary>The id the game uses for "no object".</summary>
    public const ulong NoTarget = 0xE000_0000;

    /// <summary>GameObjectId of the character to follow. For players it is the same as the entity id.</summary>
    [FieldOffset(0x0)] public ulong TargetId;
    [FieldOffset(0x8)] public AutoMoveKind Kind;
    /// <summary>When not set, the game writes the "following" message in the chat.</summary>
    [FieldOffset(0x9)] public bool Silent;
}

[StructLayout(LayoutKind.Explicit, Size = 0x76F0)]
internal unsafe partial struct ControlEx {
    // Base movement speed scalar.  Modify with care - the game reads this
    // every frame to scale all movement input.
    [FieldOffset(0x7118)] public float BaseMoveSpeed;

    public static ControlEx* Instance() => (ControlEx*)Control.Instance();
}
