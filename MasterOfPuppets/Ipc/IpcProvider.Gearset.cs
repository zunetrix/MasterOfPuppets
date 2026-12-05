namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    public void ChangeGearset(int gearsetIndex) {
        BroadCast(IpcMessage.Create(IpcMessageType.ChangeGearset, gearsetIndex).Serialize(), includeSelf: true);
    }

    public void RenameGearset(int gearsetIndex, string gearsetName) {
        BroadCast(IpcMessage.Create(IpcMessageType.RenameGearset, gearsetIndex, gearsetName).Serialize(), includeSelf: true);
    }

    public struct ReorderGearsetData {
        public int GearsetIndex;
        public int NewGearsetIndex;
    }

    public void ReorderGearset(int gearsetIndex, int newGearsetIndex) {
        var payload = new ReorderGearsetData {
            GearsetIndex = gearsetIndex,
            NewGearsetIndex = newGearsetIndex
        };

        BroadCast(IpcMessage.Create(IpcMessageType.ReorderGearset, payload).Serialize(), includeSelf: true);
    }

    public struct MoveGearsetData {
        public int GearsetIndex;
        public bool IgnoreWeapons;
        public bool IgnoreAccessories;
        public bool IgnoreSoulCrystal;
    }

    public void MoveGearsetToArmoury(int gearsetIndex, bool ignoreWeapons = false, bool ignoreAccessories = false, bool ignoreSoulCrystal = false) {
        var payload = new MoveGearsetData {
            GearsetIndex = gearsetIndex,
            IgnoreWeapons = ignoreWeapons,
            IgnoreAccessories = ignoreAccessories,
            IgnoreSoulCrystal = ignoreSoulCrystal,
        };

        BroadCast(IpcMessage.Create(IpcMessageType.MoveGearsetToArmoury, payload).Serialize(), includeSelf: true);
    }

    public void MoveGearsetToInventory(int gearsetIndex, bool ignoreWeapons = false, bool ignoreAccessories = false, bool ignoreSoulCrystal = false) {
        var payload = new MoveGearsetData {
            GearsetIndex = gearsetIndex,
            IgnoreWeapons = ignoreWeapons,
            IgnoreAccessories = ignoreAccessories,
            IgnoreSoulCrystal = ignoreSoulCrystal,
        };

        BroadCast(IpcMessage.Create(IpcMessageType.MoveGearsetToInventory, payload).Serialize(), includeSelf: true);
    }
}
