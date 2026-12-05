namespace MasterOfPuppets.Ipc;

/// <summary>Applies the gearset messages.</summary>
internal sealed class GearsetIpcHandler : IIpcHandler {
    private readonly Plugin _plugin;

    public GearsetIpcHandler(Plugin plugin) {
        _plugin = plugin;
    }

    [IpcHandle(IpcMessageType.ChangeGearset)]
    private void HandleChangeGearset(IpcMessage message) {
        GearsetManager.ChangeGearset(_plugin, message.DataStruct<int>());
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
        GearsetManager.MoveGearsetItemsToArmoury(_plugin, data.GearsetIndex, data.IgnoreWeapons, data.IgnoreAccessories, data.IgnoreSoulCrystal);
    }

    [IpcHandle(IpcMessageType.MoveGearsetToInventory)]
    private void HandleMoveGearsetToInventory(IpcMessage message) {
        var data = message.DataStruct<IpcProvider.MoveGearsetData>();
        GearsetManager.MoveGearsetItemsToInventory(_plugin, data.GearsetIndex, data.IgnoreWeapons, data.IgnoreAccessories, data.IgnoreSoulCrystal);
    }
}
