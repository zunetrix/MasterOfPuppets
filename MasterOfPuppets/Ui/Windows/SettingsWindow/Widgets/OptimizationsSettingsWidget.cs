using System;
using System.Linq;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Colors;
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
            if (ImUi.SettingToggle("Render Hack", ref enabled, "Disables game render, turns windows black to save GPU resources"))
                _gameRenderManager.SetDisableRendering(enabled);
        }

        ImGui.Spacing();
        ImGui.Spacing();

        DrawFixedWeather();

        ImGui.Spacing();
        ImGui.Spacing();

        using (ImUi.Card("Cam Hack", FontAwesomeIcon.Video)) {
            bool enabled = _gameCameraManager.Enabled;
            if (ImUi.SettingToggle("Cam Hack", ref enabled, "Sets game camera to a high altitude in order to save GPU resources")) {
                if (enabled) {
                    _cameraYOffset = GameCameraManager.MaxYOffset;
                    _gameCameraManager.EnableCamHighHeight();
                } else
                    _gameCameraManager.Disable();
            }

            if (ImUi.SettingDrag("Camera Height Offset", ref _cameraYOffset, 1f, 0f, GameCameraManager.MaxYOffset, GameCameraManager.MaxYOffset, "%.0f"))
                _gameCameraManager.SetHeight(_cameraYOffset, true);
            ImUi.TextMuted($"Current offset: {_gameCameraManager.YOffset}");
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
                if (ImUi.SettingToggle("Fixed Weather##FixedWeatherEnabled", ref enabled, """
                    Keeps the scene steady on this client: the time and weather chosen below.
                    The time and weather are shared by every client, each client turns it on.

                    Command: /mop weather on|off|toggle
                    """))
                    weather.SetFixed(enabled);
            }

            DrawFixedTime();
            DrawFixedWeatherCombo();

            using (ImRaii.PushFont(UiBuilder.IconFont))
                ImGui.TextColored(ImGuiColors.DalamudOrange, FontAwesomeIcon.ExclamationTriangle.ToIconString());
            ImGui.SameLine();
            ImUi.TextMuted("Do not use together with the Weatherman plugin");
            ImUi.ToolTip("Both change the same game code, and turning one off restores the original code under the other.");
        }
    }

    /// <summary>Time of day in 15 minute steps.</summary>
    private void DrawFixedTime() {
        var timeEnabled = _config.FixedTimeEnabled;
        if (ImUi.SettingToggle("Fixed time##FixedTimeEnabled", ref timeEnabled, "Off: the real Eorzea time is kept.")) {
            _config.FixedTimeEnabled = timeEnabled;
            SaveFixedWeather();
        }

        using (ImUi.SettingDependents(timeEnabled)) {
            const int stepSeconds = 15 * 60;
            var span = TimeSpan.FromSeconds(_config.FixedTimeSeconds);
            var step = _config.FixedTimeSeconds / stepSeconds;
            if (ImUi.SettingSlider("Time of day##FixedTimeSeconds", ref step, 0, 24 * 4 - 1, GameWeatherManager.DefaultTimeSeconds / stepSeconds,
                    $"{span.Hours:D2}:{span.Minutes:D2}", "Day starts at 06:00 and night at 18:00.")) {
                _config.FixedTimeSeconds = step * stepSeconds;
                SaveFixedWeather();
            }
        }
    }

    private void DrawFixedWeatherCombo() {
        var weather = _gameWeatherManager;
        var selectedId = (byte)Math.Clamp(_config.FixedWeatherId, 0, 254);
        var selectedName = selectedId == 0
            ? "Keep real weather"
            : weather.Weathers.FirstOrDefault(w => w.Id == selectedId).Name ?? $"#{selectedId}";

        using (SettingRows.Resettable("Weather", selectedId != GameWeatherManager.ClearSkiesWeatherId, () => SetWeather(GameWeatherManager.ClearSkiesWeatherId),
                   "Applied only in zones where this weather can occur (green in the list = current zone); elsewhere the real weather is kept."))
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
