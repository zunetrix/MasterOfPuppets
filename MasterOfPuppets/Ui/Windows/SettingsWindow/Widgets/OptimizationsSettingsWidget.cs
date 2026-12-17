using System;
using System.Collections.Generic;
using System.Linq;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Camera;

namespace MasterOfPuppets;

/// <summary>Per-client switches that save CPU/GPU or keep the scene steady: render, VFX, camera, fixed weather.</summary>
internal class OptimizationsSettingsWidget : Widget {
    public const string TabId = "Optimizations";

    private float _cameraYOffset = GameCameraManager.MaxYOffset;
    private string _vfxPathInput = string.Empty;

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

        using (ImUi.Card("VFX", FontAwesomeIcon.Magic)) {
            bool vfxBlocked = _gameVfxManager.Enabled;
            using (ImRaii.Disabled(!_gameVfxManager.Available)) {
                if (ImGui.Checkbox("Block All VFX", ref vfxBlocked))
                    _gameVfxManager.SetBlocking(vfxBlocked);
            }
            ImUi.HelpMarker("Blocks every VFX (spells, abilities, environment effects) to save GPU resources (turns Block VFX List off)");

            bool listBlocked = _gameVfxManager.ListEnabled;
            using (ImRaii.Disabled(!_gameVfxManager.Available)) {
                if (ImGui.Checkbox("Block VFX List", ref listBlocked))
                    _gameVfxManager.SetListBlocking(listBlocked);
            }
            ImUi.HelpMarker("""
            Blocks only the VFX paths in the list below (turns Block All VFX off).
            Entries ending in .avfx must match the full path, anything else blocks every path starting with it (e.g. vfx/common/eff/emt_played).
            """);

            if (ImUi.Section("VFX Block List##VfxBlockList")) {
                DrawVfxBlockList();
            }
        }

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

    private void DrawVfxBlockList() {
        var vfx = _gameVfxManager;
        var paths = _config.BlockedVfxPaths;

        ImGui.SetNextItemWidth(300 * ImGuiHelpers.GlobalScale);
        var submit = ImGui.InputTextWithHint("##VfxPathInput", "full path (.avfx) or partial: vfx/common/eff/emt_", ref _vfxPathInput, 256, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.SameLine();
        if ((ImUi.IconButton(FontAwesomeIcon.Plus, "##AddVfxPath", "Add") || submit) && AddVfxPath(_vfxPathInput))
            _vfxPathInput = string.Empty;
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Music, "##AddPerformancePreset", "Add preset: Performance music notes"))
            AddVfxPaths(GameVfxManager.PerformanceNotesPreset);

        string? remove = null;
        using (var child = ImRaii.Child("##VfxBlockList", new(0, 120 * ImGuiHelpers.GlobalScale), true)) {
            if (child) {
                foreach (var path in paths) {
                    if (ImUi.IconButton(FontAwesomeIcon.Trash, $"##RemoveVfx{path}", "Remove"))
                        remove = path;
                    ImGui.SameLine();
                    ImGui.TextUnformatted(path);
                }
            }
        }
        if (remove != null) {
            paths.Remove(remove);
            SaveVfxList();
        }

        // recorder: lists the .avfx paths requested by the game so they can be added
        var recording = vfx.Recording;
        using (ImRaii.Disabled(!vfx.Available)) {
            if (ImGui.Checkbox("Record requested VFX##VfxRecord", ref recording))
                vfx.Recording = recording;
        }
        ImUi.HelpMarker("Logs the VFX paths loaded by the game (most recent first, each path once). Paths already covered by the list are hidden. Use the + button to add one to the list");
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Eraser, "##ClearRecentVfx", "Clear"))
            vfx.ClearRecentPaths();

        using (var child = ImRaii.Child("##VfxRecentList", new(0, 150 * ImGuiHelpers.GlobalScale), true)) {
            if (child) {
                string? add = null;
                foreach (var path in vfx.RecentPaths) {
                    if (ImUi.IconButton(FontAwesomeIcon.Plus, $"##AddRecentVfx{path}", "Add to list"))
                        add = path;
                    ImGui.SameLine();
                    ImGui.TextUnformatted(path);
                }
                if (add != null) AddVfxPath(add);
            }
        }
    }

    private bool AddVfxPath(string path) => AddVfxPaths([path]);

    /// <summary>Adds the paths missing from the list (existing entries are kept), saves and syncs once.</summary>
    private bool AddVfxPaths(IEnumerable<string> paths) {
        var added = false;
        foreach (var path in paths) {
            var normalized = GameVfxManager.NormalizePath(path);
            if (normalized.Length == 0 || _config.BlockedVfxPaths.Contains(normalized)) continue;
            _config.BlockedVfxPaths.Add(normalized);
            added = true;
        }
        if (added) SaveVfxList();
        return added;
    }

    private void SaveVfxList() {
        _gameVfxManager.RefreshBlockList();
        _configSync.Save();
    }
}
