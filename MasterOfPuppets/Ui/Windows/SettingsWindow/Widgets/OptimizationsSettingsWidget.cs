using System;
using System.Linq;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Camera;

namespace MasterOfPuppets;

/// <summary>Per-client switches that save CPU/GPU or keep the scene steady: render, VFX, camera, fixed weather.</summary>
internal partial class OptimizationsSettingsWidget : Widget {
    public const string TabId = "Optimizations";

    private float _cameraYOffset = GameCameraManager.MaxYOffset;

    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly GameCameraManager _gameCameraManager;
    private readonly GameRenderManager _gameRenderManager;
    private readonly GameVfxManager _gameVfxManager;
    private readonly GameWeatherManager _gameWeatherManager;

    public OptimizationsSettingsWidget(Configuration config, ConfigSync configSync, GameCameraManager gameCameraManager, GameRenderManager gameRenderManager, GameVfxManager gameVfxManager, GameWeatherManager gameWeatherManager) {
        _config = config;
        _configSync = configSync;
        _gameCameraManager = gameCameraManager;
        _gameRenderManager = gameRenderManager;
        _gameVfxManager = gameVfxManager;
        _gameWeatherManager = gameWeatherManager;
    }

    public override void Draw() {
        using (ImUi.Card("Render Hack", FontAwesomeIcon.EyeSlash)) {
            bool enabled = _gameRenderManager.Enabled;
            if (ImGui.Checkbox("Render Hack", ref enabled))
                _gameRenderManager.SetDisableRendering(enabled);
            ImUi.HelpMarker("Disables game render, turns windows black to save GPU resources");
        }

        ImGui.Spacing();
        ImGui.Spacing();

        DrawFixedWeather();

        ImGui.Spacing();
        ImGui.Spacing();

        using (ImUi.Card("Cam Hack", FontAwesomeIcon.Video)) {
            bool enabled = _gameCameraManager.Enabled;
            if (ImGui.Checkbox("Cam Hack", ref enabled)) {
                if (enabled) {
                    _cameraYOffset = GameCameraManager.MaxYOffset;
                    _gameCameraManager.EnableCamHighHeight();
                } else
                    _gameCameraManager.Disable();
            }
            ImUi.HelpMarker("Sets game camera to a high altitude in order to save GPU resources");

            ImGui.Text($"Camera Height Offset: {_gameCameraManager.YOffset}");
            ImGui.SetNextItemWidth(150 * ImGuiHelpers.GlobalScale);
            if (ImGui.DragFloat("##CameraYOffset", ref _cameraYOffset, 1f, 0f, GameCameraManager.MaxYOffset, "%.0f")) {
                float YOffset = Math.Clamp(_cameraYOffset, 0f, GameCameraManager.MaxYOffset);
                _gameCameraManager.SetHeight(YOffset, true);
            }
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) {
                _cameraYOffset = 0;
                _gameCameraManager.SetHeight(0, false);
            }
            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Undo, "##ResetCameraOffsetBtn", "Reset")) {
                _cameraYOffset = GameCameraManager.MaxYOffset;
                _gameCameraManager.SetHeight(GameCameraManager.MaxYOffset, true);
            }
        }

        ImGui.Spacing();
        ImGui.Spacing();

        // last: its list takes the height left in the page
        DrawVfx();
    }

    private void DrawFixedWeather() {
        using (ImUi.Card("Fixed Weather", FontAwesomeIcon.Sun)) {
            var weather = _gameWeatherManager;
            if (!weather.Available)
                ImGui.TextColored(ImGuiColors.DalamudRed, "Unavailable: game code not found (or already changed by another plugin).");

            bool enabled = weather.Enabled;
            using (ImRaii.Disabled(!weather.Available)) {
                if (ImGui.Checkbox("Fixed Weather##FixedWeatherEnabled", ref enabled))
                    weather.SetFixed(enabled);
            }
            ImUi.HelpMarker("""
                Keeps the scene steady on this client: the time and weather chosen below.
                The time and weather are shared by every client, each client turns it on.

                Command: /mop weather on|off|toggle
                """);
            ImGui.SameLine();
            using (ImRaii.PushFont(UiBuilder.IconFont))
                ImGui.TextColored(ImGuiColors.DalamudOrange, FontAwesomeIcon.ExclamationTriangle.ToIconString());
            ImUi.ToolTip("""
            Do not use together with the Weatherman plugin:
            both change the same game code, and turning one off restores the original code under the other.
            """);

            using (ImRaii.PushIndent()) {
                DrawFixedTime();
                DrawFixedWeatherCombo();
            }
        }
    }

    /// <summary>Time of day in 15 minute steps.</summary>
    private void DrawFixedTime() {
        var timeEnabled = _config.FixedTimeEnabled;
        if (ImGui.Checkbox("Time##FixedTimeEnabled", ref timeEnabled)) {
            _config.FixedTimeEnabled = timeEnabled;
            SaveFixedWeather();
        }

        ImGui.SameLine();
        var span = TimeSpan.FromSeconds(_config.FixedTimeSeconds);
        var step = _config.FixedTimeSeconds / (15 * 60);
        ImGui.SetNextItemWidth(150 * ImGuiHelpers.GlobalScale);
        using (ImRaii.Disabled(!timeEnabled)) {
            if (ImGui.SliderInt("##FixedTimeSeconds", ref step, 0, 24 * 4 - 1, $"{span.Hours:D2}:{span.Minutes:D2}")) {
                _config.FixedTimeSeconds = step * 15 * 60;
                _gameWeatherManager.RefreshSettings();
            }
            if (ImGui.IsItemDeactivatedAfterEdit())
                _configSync.Save();
        }
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Undo, "##ResetFixedTime", "Reset (06:00)")) {
            _config.FixedTimeSeconds = GameWeatherManager.DefaultTimeSeconds;
            SaveFixedWeather();
        }
        ImUi.HelpMarker("Day starts at 06:00 and night at 18:00. Unchecked: the real Eorzea time is kept.");
    }

    private void DrawFixedWeatherCombo() {
        var weather = _gameWeatherManager;
        var selectedId = (byte)Math.Clamp(_config.FixedWeatherId, 0, 254);
        var selectedName = selectedId == 0
            ? "Keep real weather"
            : weather.Weathers.FirstOrDefault(w => w.Id == selectedId).Name ?? $"#{selectedId}";

        ImGui.AlignTextToFramePadding();
        ImGui.Text("Weather");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        using (ImUi.PushPopupBorder())
        using (var combo = ImRaii.Combo("##FixedWeatherId", selectedName)) {
            if (combo) {
                if (ImGui.Selectable("Keep real weather", selectedId == 0))
                    SetWeather(0);
                foreach (var (id, name) in weather.Weathers) {
                    // green: can occur in the current zone, so it is applied here
                    using (ImRaii.PushColor(ImGuiCol.Text, ImGuiColors.HealerGreen, weather.IsWeatherInCurrentZone(id))) {
                        if (ImGui.Selectable($"{name}##Weather{id}", selectedId == id))
                            SetWeather(id);
                    }
                    if (selectedId == id)
                        ImGui.SetItemDefaultFocus();
                }
            }
        }
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Undo, "##ResetFixedWeather", "Reset (Clear Skies)"))
            SetWeather(GameWeatherManager.ClearSkiesWeatherId);
        ImUi.HelpMarker("Applied only in zones where this weather can occur (green in the list = current zone); elsewhere the real weather is kept.");

        if (selectedId != 0 && !weather.IsWeatherInCurrentZone(selectedId))
            ImUi.TextMuted("Not applied in this zone: this weather does not occur here.");
    }

    private void SetWeather(byte weatherId) {
        _config.FixedWeatherId = weatherId;
        SaveFixedWeather();
    }

    private void SaveFixedWeather() {
        _gameWeatherManager.RefreshSettings();
        _configSync.Save();
    }
}
