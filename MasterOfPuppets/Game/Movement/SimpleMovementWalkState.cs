using FFXIVClientStructs.FFXIV.Client.Game.Control;

namespace MasterOfPuppets.Movement;

internal static unsafe class SimpleMovementWalkState {
    public static bool IsWalking {
        get {
            var control = Control.Instance();
            if (control == null) return false;
            return control->IsWalking;
        }
        set {
            var control = Control.Instance();
            if (control == null || control->IsWalking == value)
                return;

            control->IsWalking = value;
        }
    }

    /// <summary>The user's walk setting, and what a move applies over it.</summary>
    public static readonly WalkOverride Override = new(() => IsWalking, walk => IsWalking = walk);
}
