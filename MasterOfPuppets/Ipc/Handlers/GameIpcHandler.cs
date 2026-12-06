using MasterOfPuppets.Camera;

namespace MasterOfPuppets.Ipc;

/// <summary>Applies the game messages: abandon duty, camera, render and VFX hacks, and the map flag.</summary>
[AutoConstruct]
internal sealed partial class GameIpcHandler : IIpcHandler {
    private readonly GameRenderManager _render;
    private readonly GameVfxManager _vfx;
    private readonly GameCameraManager _camera;

    [IpcHandle(IpcMessageType.ExecuteAbandonDuty)]
    private void HandleExecuteAbandonDuty(IpcMessage message) {
        GameFunctions.AbandonDuty();
    }

    [IpcHandle(IpcMessageType.EnableCamHack)]
    private void HandleEnableCamHack(IpcMessage message) {
        _camera.EnableCamHighHeight();
    }

    [IpcHandle(IpcMessageType.DisableCamHack)]
    private void HandleDisableCamHack(IpcMessage message) {
        _camera.Disable();
    }

    [IpcHandle(IpcMessageType.EnableRenderHack)]
    private void HandleEnableRenderHack(IpcMessage message) {
        _render.SetDisableRendering(true);
    }

    [IpcHandle(IpcMessageType.DisableRenderHack)]
    private void HandleDisableRenderHack(IpcMessage message) {
        _render.SetDisableRendering(false);
    }

    [IpcHandle(IpcMessageType.EnableVfx)]
    private void HandleEnableVfxHack(IpcMessage message) {
        _vfx.SetBlocking(true);
    }

    [IpcHandle(IpcMessageType.DisableVfx)]
    private void HandleDisableVfxHack(IpcMessage message) {
        _vfx.SetBlocking(false);
    }

    [IpcHandle(IpcMessageType.SetFlagMapMarker)]
    private void HandleSetFlagMapMarker(IpcMessage message) {
        var mapMark = message.StringData[0].JsonDeserialize<IpcProvider.MapMark>();
        GameMapManager.SetFlagMapMarker(mapMark.TerritoryId, mapMark.MapId, mapMark.Position);
    }
}
