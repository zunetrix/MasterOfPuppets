namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    public void ExecuteEnterHouse() {
        BroadCast(IpcMessage.Create(IpcMessageType.EnterHouse).Serialize(), includeSelf: true);
    }

    public void ExecuteExitHouse() {
        BroadCast(IpcMessage.Create(IpcMessageType.ExitHouse).Serialize(), includeSelf: true);
    }

    public void ExecuteExitInn() {
        BroadCast(IpcMessage.Create(IpcMessageType.ExitInn).Serialize(), includeSelf: true);
    }

    public void ExecuteMoveToFrontDoor() {
        BroadCast(IpcMessage.Create(IpcMessageType.MoveToFrontDoor).Serialize(), includeSelf: true);
    }

    public void ExecuteTeleportToWard(int ward) {
        BroadCast(IpcMessage.Create(IpcMessageType.TeleportToWard, ward).Serialize(), includeSelf: true);
    }

    public void ExecuteTravelToWorld(string world) {
        BroadCast(IpcMessage.Create(IpcMessageType.TravelToWorld, world).Serialize(), includeSelf: true);
    }

    public void ExecuteTeleportToAethernet(string destination) {
        BroadCast(IpcMessage.Create(IpcMessageType.TeleportToAethernet, destination).Serialize(), includeSelf: true);
    }

    public void ExecuteTeleportToEstate(string contentIdOrFriendName, string teleportOptionIndex) {
        BroadCast(IpcMessage.Create(IpcMessageType.TeleportToEstate, contentIdOrFriendName, teleportOptionIndex).Serialize(), includeSelf: true);
    }
}
