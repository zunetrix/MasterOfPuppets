using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface.Utility;
using Dalamud.Plugin.Services;

using ZuneCommon.Ui;

namespace MasterOfPuppets;

internal enum WorldClickResult {
    None,
    Picked,
    Cancelled,
}

/// <summary>
/// "Click in the world": a transparent full-screen window takes the click, so the game does not get it (it would
/// change the target), and Esc is kept from the game, which would open its menu. Draw it every frame while picking.
/// </summary>
internal sealed class WorldClickPicker : IDisposable {
    private const int Escape = (int)VirtualKey.ESCAPE;
    private const int Backspace = (int)VirtualKey.BACK;

    public const string WheelHint = "wheel: rotate, Ctrl + wheel: size, Shift: finer";

    // Dalamud gives Esc to ImGui only while a text field is active
    private readonly GameKeyCapture _keys = new(DalamudApi.Framework, DalamudApi.KeyState);

    public WorldClickPicker() {
        _keys.SetKeys([Escape, Backspace]);
        DalamudApi.Framework.Update += OnUpdate;
    }

    public void Dispose() {
        DalamudApi.Framework.Update -= OnUpdate;
        _keys.Dispose();
    }

    /// <summary>Keeps the Esc that cancelled from the game until it is let go, or its key repeat would open the menu.</summary>
    private void OnUpdate(IFramework framework) {
        if (_keys.IsDown(Escape))
            _keys.Capture();
    }

    /// <summary>For other tools drawn over the world: call it every frame they want Esc and Backspace.</summary>
    public void CaptureKeys() => _keys.Capture();
    public bool EscapePressed => _keys.Pressed(Escape);
    public bool BackspacePressed => _keys.Pressed(Backspace, repeat: true);

    /// <summary>Steps of the mouse wheel in this frame, over the picking window. The game does not get them.</summary>
    public float Wheel { get; private set; }

    /// <summary>Degrees to rotate by for the wheel in this frame, clockwise when it goes up. 0 while Ctrl is held.</summary>
    public float RotationStep {
        get {
            var io = ImGui.GetIO();
            return io.KeyCtrl ? 0f : -Wheel * (io.KeyShift ? 1f : 15f);
        }
    }

    /// <param name="windowId">ImGui window id, unique across plugins ("##Mop...").</param>
    /// <param name="position">The ground under the mouse; null when there is none.</param>
    public WorldClickResult Draw(string windowId, string hint, out Vector3? position) {
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings
            | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoNav;

        _keys.Capture();
        position = null;
        Wheel = 0f;
        var result = WorldClickResult.None;
        var viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos);
        ImGui.SetNextWindowSize(viewport.Size);
        ImGui.SetNextWindowBgAlpha(0f);
        if (ImGui.Begin(windowId, flags)) {
            var mouse = ImGui.GetMousePos();
            var dl = ImGui.GetForegroundDrawList(viewport);
            var textPos = mouse + new Vector2(18f, 18f) * ImGuiHelpers.GlobalScale;
            dl.AddRectFilled(textPos - new Vector2(4, 2), textPos + ImGui.CalcTextSize(hint) + new Vector2(4, 2), 0xC0000000, 4f);
            dl.AddText(textPos, 0xFFFFFFFF, hint);

            var hovered = ImGui.IsWindowHovered();
            if (hovered)
                Wheel = ImGui.GetIO().MouseWheel;
            if (hovered && WorldPositionPicker.TryScreenToWorld(mouse, out var ground))
                position = ground;

            if (ImGui.IsMouseClicked(ImGuiMouseButton.Right) || _keys.Pressed(Escape))
                result = WorldClickResult.Cancelled;
            else if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                result = position.HasValue ? WorldClickResult.Picked : WorldClickResult.Cancelled;
        }
        ImGui.End();
        return result;
    }
}
