namespace MasterOfPuppets.Ipc;

/// <summary>Applies the teleport and housing messages.</summary>
[AutoConstruct]
internal sealed partial class TeleportIpcHandler : IIpcHandler {
    private readonly GameDoorManager _doors;
    private readonly ResidentialTeleportManager _residential;
    private readonly WorldTravelManager _worldTravel;
    private readonly AethernetTeleportManager _aethernet;

    [IpcHandle(IpcMessageType.EnterHouse)]
    private void HandleExecuteEnterHouse(IpcMessage message) {
        _doors.InteractWithNearestHouseEntrance();
    }

    [IpcHandle(IpcMessageType.ExitHouse)]
    private void HandleExecuteExitHouse(IpcMessage message) {
        _doors.InteractWithNearestHouseExit();
    }

    [IpcHandle(IpcMessageType.ExitInn)]
    private void HandleExecuteExitInn(IpcMessage message) {
        _doors.InteractWithNearestInnExit();
    }

    [IpcHandle(IpcMessageType.MoveToFrontDoor)]
    private void HandleExecuteMoveToFrontDoor(IpcMessage message) {
        GameDoorManager.MoveToFrontDoor();
    }

    [IpcHandle(IpcMessageType.TeleportToWard)]
    private void HandleExecuteTeleportToWard(IpcMessage message) {
        _residential.TeleportToWard(message.DataStruct<int>());
    }

    [IpcHandle(IpcMessageType.TravelToWorld)]
    private void HandleExecuteTravelToWorld(IpcMessage message) {
        _worldTravel.TravelToWorld(message.StringData[0]);
    }

    [IpcHandle(IpcMessageType.TeleportToAethernet)]
    private void HandleExecuteTeleportToAethernet(IpcMessage message) {
        _aethernet.TeleportToAethernet(message.StringData[0]);
    }

    [IpcHandle(IpcMessageType.TeleportToEstate)]
    private void HandleExecuteTeleportToEstate(IpcMessage message) {
        EstateTeleportManager.TeleportToEstate(message.StringData[0], message.StringData[1]);
    }
}
