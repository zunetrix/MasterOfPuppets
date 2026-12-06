using MasterOfPuppets.Formations;
using MasterOfPuppets.Ipc;

namespace MasterOfPuppets.Movement;

/// <summary>Stops every kind of movement: formation tracking, input movement and path/native follow.</summary>
[AutoConstruct]
internal sealed partial class MovementControl {
    private readonly FormationTrackingSession _formationTracking;
    private readonly SimpleInputMovement _simpleInputMovement;
    private readonly MovementManager _movementManager;
    private readonly IpcProvider _ipcProvider;

    /// <summary>Stops the movement on this client only.</summary>
    public void StopAllLocal() {
        _formationTracking.Stop();
        _simpleInputMovement.StopMove();
        _movementManager.StopMove();
    }

    /// <summary>Stops the movement on this client and on the other clients.</summary>
    public void StopAll() {
        StopAllLocal();
        _ipcProvider.BroadcastStopMovement();
    }
}
