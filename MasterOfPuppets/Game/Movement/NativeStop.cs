using Dalamud.Utility.Signatures;

namespace MasterOfPuppets.Movement;

internal unsafe sealed class NativeStop {
    [Signature(Signatures.MoveControllerInstance, ScanType = ScanType.StaticAddress)]
    private nint _moveControllerSubMemberForMineInstance = 0;

    [Signature(Signatures.MoveStop, ScanType = ScanType.Text)]
    private readonly delegate* unmanaged<nint, long> _moveStop = null;

    public NativeStop() {
        DalamudApi.GameInteropProvider.InitializeFromAttributes(this);
        DalamudApi.PluginLog.Debug($"[SimpleInputMovement] MoveControllerInstance: {_moveControllerSubMemberForMineInstance:X}");
    }

    public void Stop() {
        if (_moveStop == null || _moveControllerSubMemberForMineInstance == 0)
            return;

        try {
            _moveStop(_moveControllerSubMemberForMineInstance);
        } catch {
            // ignored
        }
    }
}
