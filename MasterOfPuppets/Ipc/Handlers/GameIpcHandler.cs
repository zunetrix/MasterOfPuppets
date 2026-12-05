using MasterOfPuppets.Camera;

namespace MasterOfPuppets.Ipc;

/// <summary>Applies the game messages: abandon duty, camera, render and VFX hacks, and the map flag.</summary>
internal sealed class GameIpcHandler : IIpcHandler {
    private readonly Plugin _plugin;

    public GameIpcHandler(Plugin plugin) {
        _plugin = plugin;
    }

    [IpcHandle(IpcMessageType.ExecuteAbandonDuty)]
    private void HandleExecuteAbandonDuty(IpcMessage message) {
        GameFunctions.AbandonDuty();
    }

    [IpcHandle(IpcMessageType.EnableCamHack)]
    private void HandleEnableCamHack(IpcMessage message) {
        GameCameraManager.EnableCamHighHeight();
    }

    [IpcHandle(IpcMessageType.DisableCamHack)]
    private void HandleDisableCamHack(IpcMessage message) {
        GameCameraManager.Disable();
    }

    [IpcHandle(IpcMessageType.EnableRenderHack)]
    private void HandleEnableRenderHack(IpcMessage message) {
        _plugin.GameRenderManager.SetDisableRendering(true);
    }

    [IpcHandle(IpcMessageType.DisableRenderHack)]
    private void HandleDisableRenderHack(IpcMessage message) {
        _plugin.GameRenderManager.SetDisableRendering(false);
    }

    [IpcHandle(IpcMessageType.EnableVfx)]
    private void HandleEnableVfxHack(IpcMessage message) {
        _plugin.GameVfxManager.SetBlocking(true);
    }

    [IpcHandle(IpcMessageType.DisableVfx)]
    private void HandleDisableVfxHack(IpcMessage message) {
        _plugin.GameVfxManager.SetBlocking(false);
    }

    [IpcHandle(IpcMessageType.SetFlagMapMarker)]
    private void HandleSetFlagMapMarker(IpcMessage message) {
        var mapMark = message.StringData[0].JsonDeserialize<IpcProvider.MapMark>();
        GameMapManager.SetFlagMapMarker(mapMark.TerritoryId, mapMark.MapId, mapMark.Position);
    }
}
