namespace MasterOfPuppets.Ipc;

/// <summary>Applies the teleport and housing messages.</summary>
internal sealed class TeleportIpcHandler : IIpcHandler {
    private readonly Plugin _plugin;

    public TeleportIpcHandler(Plugin plugin) {
        _plugin = plugin;
    }

    [IpcHandle(IpcMessageType.EnterHouse)]
    private void HandleExecuteEnterHouse(IpcMessage message) {
        GameDoorManager.InteractWithNearestHouseEntrance(_plugin);
    }

    [IpcHandle(IpcMessageType.ExitHouse)]
    private void HandleExecuteExitHouse(IpcMessage message) {
        GameDoorManager.InteractWithNearestHouseExit(_plugin);
    }

    [IpcHandle(IpcMessageType.ExitInn)]
    private void HandleExecuteExitInn(IpcMessage message) {
        GameDoorManager.InteractWithNearestInnExit(_plugin);
    }

    [IpcHandle(IpcMessageType.MoveToFrontDoor)]
    private void HandleExecuteMoveToFrontDoor(IpcMessage message) {
        GameDoorManager.MoveToFrontDoor();
    }

    [IpcHandle(IpcMessageType.TeleportToWard)]
    private void HandleExecuteTeleportToWard(IpcMessage message) {
        ResidentialTeleportManager.TeleportToWard(message.DataStruct<int>(), _plugin);
    }

    [IpcHandle(IpcMessageType.TravelToWorld)]
    private void HandleExecuteTravelToWorld(IpcMessage message) {
        WorldTravelManager.TravelToWorld(message.StringData[0], _plugin);
    }

    [IpcHandle(IpcMessageType.TeleportToAethernet)]
    private void HandleExecuteTeleportToAethernet(IpcMessage message) {
        AethernetTeleportManager.TeleportToAethernet(message.StringData[0], _plugin);
    }

    [IpcHandle(IpcMessageType.TeleportToEstate)]
    private void HandleExecuteTeleportToEstate(IpcMessage message) {
        EstateTeleportManager.TeleportToEstate(message.StringData[0], message.StringData[1]);
    }
}
