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

[StructLayout(LayoutKind.Explicit, Size = 0x76F0)]
internal unsafe partial struct ControlEx {
    // Base movement speed scalar.  Modify with care - the game reads this
    // every frame to scale all movement input.
    [FieldOffset(0x7118)] public float BaseMoveSpeed;

    public static ControlEx* Instance() => (ControlEx*)Control.Instance();
}
