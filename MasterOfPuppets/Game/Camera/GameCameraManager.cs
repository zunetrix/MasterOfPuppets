using System;
using System.Numerics;

using Dalamud.Hooking;

using FFXIVClientStructs.FFXIV.Client.Game.Control;

using GameCamera = FFXIVClientStructs.FFXIV.Client.Game.Camera;

namespace MasterOfPuppets.Camera;

/// <summary>Raises the camera above the character (camhack) through a hook on the world camera position.</summary>
internal sealed unsafe class GameCameraManager : IDisposable {
    private Hook<GetCameraPositionDelegate>? _hook;
    private bool _enabled;
    private float _yOffset;
    private float _currentY;
    public bool Enabled => _enabled;
    public float CurrentY => _currentY;
    public float YOffset => _yOffset;
    public const float MaxYOffset = 100000000f;

    private delegate void GetCameraPositionDelegate(
        GameCamera* camera,
        IntPtr target,
        Vector3* position,
        bool swapPerson
    );

    public GameCameraManager() {
        var camManager = CameraManager.Instance();
        if (camManager == null || camManager->Camera == null)
            return;

        // set position: ClientStructs does not map this virtual function
        var vtbl = *(nint**)camManager->Camera;
        _hook = DalamudApi.GameInteropProvider.HookFromAddress<GetCameraPositionDelegate>(vtbl[15], Detour);

        _hook.Enable();
    }

    public void Enable(float offset) {
        _yOffset = offset;
        _enabled = true;
        DalamudApi.ChatGui.Print("", "MOP: Camhack ON", Style.Colors.SeGreen);
    }

    public void Disable() {
        _enabled = false;
        DalamudApi.ChatGui.Print("", "MOP: Camhack OFF", Style.Colors.SeRed);
    }

    public void Toggle() {
        if (!_enabled) {
            EnableCamHighHeight();
        } else {
            Disable();
        }
    }

    public void EnableCamHighHeight() {
        Enable(MaxYOffset);
    }

    public void SetHeight(float offset, bool autoEnable = false) {
        _yOffset = offset;

        if (autoEnable)
            _enabled = true;
    }

    private void Detour(
        GameCamera* camera,
        IntPtr target,
        Vector3* position,
        bool swapPerson) {
        _hook!.Original(camera, target, position, swapPerson);

        if (position == null)
            return;

        _currentY = position->Y;

        if (!_enabled)
            return;

        position->Y += _yOffset;
    }

    public void Dispose() {
        if (_hook == null)
            return;

        _hook.Disable();

        _hook.Dispose();
        _hook = null;

        _enabled = false;
        _yOffset = 0f;
    }
}
