using System.Runtime.InteropServices;

namespace MasterOfPuppets;

/// <summary>Fields of ClientStructs' UIInputModule that it does not map (game version 2026.11.25).</summary>
[StructLayout(LayoutKind.Explicit, Size = 0xF0)]
internal struct UIInputModuleEx
{
    [FieldOffset(0x14)] public ushort Flags;
    /// <summary>Bit 0 blocks the chat menus.</summary>
    [FieldOffset(0x16)] public byte Block;
}

/// <summary>Fields of ClientStructs' RaptureAtkModule that it does not map (game version 2026.11.25).</summary>
[StructLayout(LayoutKind.Explicit)]
internal struct RaptureAtkModuleEx
{
    [FieldOffset(0x82D0)] public int LockStateA;
    [FieldOffset(0x82D4)] public int LockStateB;
}

/// <summary>Fields of ClientStructs' TargetSystem that it does not map (game version 2026.11.25).</summary>
[StructLayout(LayoutKind.Explicit)]
internal struct TargetSystemEx
{
    /// <summary>Bit 0x20 makes the game refuse target changes.</summary>
    [FieldOffset(0x135)] public byte Flags;
}
