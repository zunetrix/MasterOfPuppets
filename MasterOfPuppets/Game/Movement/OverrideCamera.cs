using System;

using Dalamud.Hooking;
using Dalamud.Utility.Signatures;

using FFXIVClientStructs.FFXIV.Client.System.Framework;

using GameCamera = FFXIVClientStructs.FFXIV.Client.Game.Camera;

namespace MasterOfPuppets.Movement;

public unsafe class OverrideCamera : IDisposable {
    public bool Enabled {
        get => _rmiCameraHook.IsEnabled;
        set {
            if (value)
                _rmiCameraHook.Enable();
            else
                _rmiCameraHook.Disable();
        }
    }

    public bool IgnoreUserInput; // if true - override even if user tries to change camera orientation, otherwise override only if user does nothing
    // facing north = 0, facing west = pi/4, facing south = +-pi/2, facing east = -pi/4
    public Angle DesiredAzimuth;
    // facing horizontally = 0, facing down = pi/4, facing up = -pi/4
    public Angle DesiredAltitude;
    public Angle SpeedH = 360.Degrees(); // per second
    public Angle SpeedV = 360.Degrees(); // per second

    private delegate void RMICameraDelegate(GameCamera* self, int inputMode, float speedH, float speedV);
    [Signature(Signatures.RmiCamera)]
    private Hook<RMICameraDelegate> _rmiCameraHook = null!;

    public OverrideCamera() {
        DalamudApi.GameInteropProvider.InitializeFromAttributes(this);
        // DalamudApi.PluginLog.Information($"RMICamera address: 0x{_rmiCameraHook.Address:X}");
    }

    public void Dispose() {
        _rmiCameraHook.Dispose();
    }

    private void RMICameraDetour(GameCamera* self, int inputMode, float speedH, float speedV) {
        _rmiCameraHook.Original(self, inputMode, speedH, speedV);
        if (IgnoreUserInput || inputMode == 0) // let user override...
        {
            var dt = Framework.Instance()->FrameDeltaTime;
            var deltaH = (DesiredAzimuth - self->DirH.Radians()).Normalized();
            var deltaV = (DesiredAltitude - self->DirV.Radians()).Normalized();
            var maxH = SpeedH.Rad * dt;
            var maxV = SpeedV.Rad * dt;
            self->InputDeltaH = Math.Clamp(deltaH.Rad, -maxH, maxH);
            self->InputDeltaV = Math.Clamp(deltaV.Rad, -maxV, maxV);
        }
    }
}
