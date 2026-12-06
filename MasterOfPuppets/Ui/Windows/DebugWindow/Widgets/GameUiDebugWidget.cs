using System;
using System.Globalization;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;

using MasterOfPuppets.Camera;
using MasterOfPuppets.Movement;

namespace MasterOfPuppets.Debug;

internal sealed class GameUiDebugWidget : Widget {
    private bool _enableCamHack = false;
    private bool _showWorldMark = false;
    private float _cameraYOffset = 10000;
    private bool _disableRendering = false;

    private GameRenderManager GameRenderManager { get; }
    private readonly GameCameraManager _camera;

    public GameUiDebugWidget(GameRenderManager gameRenderManager, GameCameraManager camera) {
        GameRenderManager = gameRenderManager;
        _camera = camera;
    }

    //TODO: create a world drawer to render markers on main Draw before windows system
    public override void Draw() {
        var position = DalamudApi.ObjectTable[0].Position;
        var rotation = DalamudApi.ObjectTable[0].Rotation;
        var positionAngle = Angle.FromDirectionXZ(position);

        // DalamudApi.PluginLog.Warning($"rotation {rotation}, rotation rad: {rotation.Radians().Rad} angle from position {positionAngle.Rad}");
        var previewAetheryteOverlay = AetheryteOverlayWindow.PreviewMode;
        if (ImGui.Checkbox("Preview Aetheryte Overlay##PreviewAetheryteOverlay", ref previewAetheryteOverlay))
            AetheryteOverlayWindow.PreviewMode = previewAetheryteOverlay;
        ImUi.ToolTip("Shows the aetheryte overlay away from any aetheryte, every category available.\nButtons still run the real travel.");

        ImGui.Checkbox("Show World Mark##ShowWorldMark", ref _showWorldMark);
        if (_showWorldMark) {
            DrawScreenCricle(position, ImGui.ColorConvertFloat4ToU32(Style.Colors.Green));
        }

        ImGui.Text($"Camera Height Offset: {_camera.CurrentY}");
        ImGui.SetNextItemWidth(150 * ImGuiHelpers.GlobalScale);
        if (ImGui.DragFloat("##CameraYOffset", ref _cameraYOffset, 1f, 0f, GameCameraManager.MaxYOffset, "%.0f")) {
            float YOffset = Math.Clamp(_cameraYOffset, 0f, GameCameraManager.MaxYOffset);
            _camera.SetHeight(YOffset, true);
        }
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Undo, "##ResetCameraOffsetBtn", "Reset")) {
            _camera.SetHeight(GameCameraManager.MaxYOffset, true);
        }

        if (ImGui.Checkbox("Toggle Cam Hack##ToggleCamHack", ref _enableCamHack)) {
            if (_enableCamHack) {
                _camera.SetHeight(_cameraYOffset, true);
            } else {
                _camera.Disable();
            }
        }

        ImGui.Separator();

        using (ImUi.GroupPanel("Render")) {
            if (ImGui.Checkbox("Disable Rendering", ref _disableRendering)) {
                GameRenderManager.SetDisableRendering(_disableRendering);
            }
        }
    }

    private static void DrawScreenCricle(Vector3 position, uint color = 0xFF33FF33) {
        bool visible = DalamudApi.GameGui.WorldToScreen(position, out Vector2 screenPos);
        if (!visible)
            return;

        ImGui.GetWindowDrawList().AddCircleFilled(screenPos, 3f, color);
        ImGui.GetWindowDrawList().AddText(screenPos + new Vector2(10, -8), color,
            $"{position.ToString("G", CultureInfo.InvariantCulture)} [{(position - DalamudApi.ObjectTable[0].Position).Length():N2}]");
    }
}
