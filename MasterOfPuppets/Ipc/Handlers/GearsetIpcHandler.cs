namespace MasterOfPuppets.Ipc;

/// <summary>Applies the gearset messages.</summary>
[AutoConstruct]
internal sealed partial class GearsetIpcHandler : IIpcHandler {
    private readonly ItemMover _itemMover;

    [IpcHandle(IpcMessageType.ChangeGearset)]
    private void HandleChangeGearset(IpcMessage message) {
        GearsetManager.ChangeGearset(_itemMover, message.DataStruct<int>());
    }

    [IpcHandle(IpcMessageType.RenameGearset)]
    private void HandleRenameGearset(IpcMessage message) {
        int gearsetIndex = message.DataStruct<int>();
        string gearsetName = message.StringData[0];
        GearsetManager.RenameGearset(gearsetIndex, gearsetName);
    }

    [IpcHandle(IpcMessageType.ReorderGearset)]
    private void HandleReorderGearset(IpcMessage message) {
        var data = message.DataStruct<IpcProvider.ReorderGearsetData>();

        GearsetManager.ReorderGearset(data.GearsetIndex, data.NewGearsetIndex);
    }

    [IpcHandle(IpcMessageType.MoveGearsetToArmoury)]
    private void HandleMoveGearsetToArmoury(IpcMessage message) {
        var data = message.DataStruct<IpcProvider.MoveGearsetData>();
        GearsetManager.MoveGearsetItemsToArmoury(_itemMover, data.GearsetIndex, data.IgnoreWeapons, data.IgnoreAccessories, data.IgnoreSoulCrystal);
    }

    [IpcHandle(IpcMessageType.MoveGearsetToInventory)]
    private void HandleMoveGearsetToInventory(IpcMessage message) {
        var data = message.DataStruct<IpcProvider.MoveGearsetData>();
        GearsetManager.MoveGearsetItemsToInventory(_itemMover, data.GearsetIndex, data.IgnoreWeapons, data.IgnoreAccessories, data.IgnoreSoulCrystal);
    }
}
