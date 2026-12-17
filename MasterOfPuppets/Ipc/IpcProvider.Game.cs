using System.Numerics;

namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    public void ExecuteAbandonDuty() {
        BroadCast(IpcMessage.Create(IpcMessageType.ExecuteAbandonDuty).Serialize(), includeSelf: true);
    }

    public void EnableCamHack() {
        BroadCast(IpcMessage.Create(IpcMessageType.EnableCamHack).Serialize(), includeSelf: false);
    }

    public void DisableCamHack() {
        BroadCast(IpcMessage.Create(IpcMessageType.DisableCamHack).Serialize(), includeSelf: false);
    }

    public void EnableRenderHack() {
        BroadCast(IpcMessage.Create(IpcMessageType.EnableRenderHack).Serialize(), includeSelf: false);
    }

    public void DisableRenderHack() {
        BroadCast(IpcMessage.Create(IpcMessageType.DisableRenderHack).Serialize(), includeSelf: false);
    }

    public void EnableVfxHack() {
        BroadCast(IpcMessage.Create(IpcMessageType.EnableVfx).Serialize(), includeSelf: false);
    }

    public void DisableVfxHack() {
        BroadCast(IpcMessage.Create(IpcMessageType.DisableVfx).Serialize(), includeSelf: false);
    }

    public void EnableFixedWeather() {
        BroadCast(IpcMessage.Create(IpcMessageType.EnableFixedWeather).Serialize(), includeSelf: true);
    }

    public void DisableFixedWeather() {
        BroadCast(IpcMessage.Create(IpcMessageType.DisableFixedWeather).Serialize(), includeSelf: true);
    }

    public void BroadcastMyFlagMapMarker() {
        var flagPos = GameMapManager.GetFlagPosition();
        if (flagPos == null) return;

        var mark = new MapMark {
            MapId = DalamudApi.ClientState.MapId,
            TerritoryId = DalamudApi.ClientState.TerritoryType,
            Position = flagPos.Value,
        };

        var payload = mark.JsonSerialize();
        BroadCast(IpcMessage.Create(IpcMessageType.SetFlagMapMarker, payload).Serialize(), includeSelf: false);
    }

    internal sealed class MapMark {
        public uint MapId;
        public uint TerritoryId;
        public Vector2 Position;
    }
}
