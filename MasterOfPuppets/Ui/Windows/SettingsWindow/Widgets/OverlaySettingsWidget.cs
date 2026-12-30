using System;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

/// <summary>Settings of the screen overlays (aetheryte travel, housing, NPC target). Opened from the Teleport page too.</summary>
internal class OverlaySettingsWidget : Widget {
    public const string TabId = "Overlays";

    // in the order of AetheryteOverlayDock
    private static readonly string[] DockLabels = ["Left side", "Right side", "Free (drag)"];

    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly WindowManager _windows;

    public OverlaySettingsWidget(Configuration config, ConfigSync configSync, WindowManager windows) {
        _config = config;
        _configSync = configSync;
        _windows = windows;
    }

    public override void Draw() {
        using (ImUi.Card("Aetheryte Overlay", FontAwesomeIcon.MapMarkerAlt)) {
            var showOverlay = _config.ShowAetheryteOverlay;
            if (ImUi.SettingToggle("Show overlay when standing near an aetheryte", ref showOverlay,
                    "Global toggle. Each character can also be enabled/disabled in the Characters settings",
                    action: new ImUiSettingAction(FontAwesomeIcon.Users, Language.ShowCharactersBtn, () => _windows.OpenPage(Pages.Characters)))) {
                _config.ShowAetheryteOverlay = showOverlay;
                _configSync.Save();
            }

            using var options = ImUi.SettingDependents(showOverlay, hideWhenOff: true);
            if (options.Visible) DrawAetheryteOptions();
        }

        ImGui.Spacing();
        ImGui.Spacing();

        using (ImUi.Card("Housing Overlay", FontAwesomeIcon.Home)) {
            var showOverlay = _config.ShowHousingOverlay;
            if (ImUi.SettingToggle("Show overlay when standing near a house entrance / exit or inn room exit", ref showOverlay,
                    "Only in residential districts, house interiors and inn rooms. Uses the same per-character overlay toggle as the aetheryte overlay")) {
                _config.ShowHousingOverlay = showOverlay;
                _configSync.Save();
            }

            using var options = ImUi.SettingDependents(showOverlay, hideWhenOff: true);
            if (options.Visible) DrawHousingOptions();
        }

        ImGui.Spacing();
        ImGui.Spacing();

        using (ImUi.Card("NPC Target Overlay", FontAwesomeIcon.Crosshairs)) {
            var showOverlay = _config.ShowTargetOverlay;
            if (ImUi.SettingToggle("Show overlay when targeting an NPC", ref showOverlay,
                    "Buttons to broadcast Interact With My Target (all clients) and Move To My Target (other clients).\nHidden in combat and cutscenes. Uses the same per-character overlay toggle as the aetheryte overlay")) {
                _config.ShowTargetOverlay = showOverlay;
                _configSync.Save();
            }

            using var options = ImUi.SettingDependents(showOverlay, hideWhenOff: true);
            if (options.Visible) DrawTargetOptions();
        }
    }

    private void DrawAetheryteOptions() {
        var showAethernet = _config.AetheryteOverlayShowAethernet;
        if (ImUi.SettingToggle("Aethernet##OverlayAethernet", ref showAethernet)) {
            _config.AetheryteOverlayShowAethernet = showAethernet;
            _configSync.Save();
        }

        using (ImUi.SettingDependents(showAethernet)) {
            var nativeMap = _config.AetheryteOverlayNativeMapPreview;
            if (ImUi.SettingToggle("Show destination on native aethernet map##OverlayNativeMap", ref nativeMap,
                    "Opening the Aethernet submenu interacts with the aetheryte to open the game's aethernet window.\nHovering a destination in the overlay moves the native map to it.")) {
                _config.AetheryteOverlayNativeMapPreview = nativeMap;
                _configSync.Save();
            }
        }

        var showResidential = _config.AetheryteOverlayShowResidential;
        if (ImUi.SettingToggle("Residential Travel##OverlayResidential", ref showResidential)) {
            _config.AetheryteOverlayShowResidential = showResidential;
            _configSync.Save();
        }

        var showWorldVisit = _config.AetheryteOverlayShowWorldVisit;
        if (ImUi.SettingToggle("World Visit##OverlayWorldVisit", ref showWorldVisit)) {
            _config.AetheryteOverlayShowWorldVisit = showWorldVisit;
            _configSync.Save();
        }

        var iconsOnly = _config.AetheryteOverlayIconsOnly;
        if (ImUi.SettingToggle("Show category icons only (no text)##OverlayIconsOnly", ref iconsOnly)) {
            _config.AetheryteOverlayIconsOnly = iconsOnly;
            _configSync.Save();
        }

        var dock = _config.AetheryteOverlayDock;
        var offsetY = _config.AetheryteOverlayOffsetY;
        if (DrawPosition(ref dock, ref offsetY)) {
            _config.AetheryteOverlayDock = dock;
            _config.AetheryteOverlayOffsetY = offsetY;
            _configSync.Save();
        }
    }

    private void DrawHousingOptions() {
        var range = (int)MathF.Round(_config.HousingOverlayRange);
        if (ImUi.SettingSlider("Detection range##HousingOverlayRange", ref range, 1, 6, 5,
                help: "Distance from the door at which the overlay appears. The action walks into interact range by itself")) {
            _config.HousingOverlayRange = range;
            _configSync.Save();
        }

        var anywhereInside = _config.HousingOverlayShowAnywhereInside;
        if (ImUi.SettingToggle("Show anywhere inside a house (Exit / Front Door)##HousingOverlayInside", ref anywhereInside)) {
            _config.HousingOverlayShowAnywhereInside = anywhereInside;
            _configSync.Save();
        }

        var innExit = _config.HousingOverlayShowInnExit;
        if (ImUi.SettingToggle("Show Inn Room exit##HousingOverlayInnExit", ref innExit)) {
            _config.HousingOverlayShowInnExit = innExit;
            _configSync.Save();
        }

        var iconsOnly = _config.HousingOverlayIconsOnly;
        if (ImUi.SettingToggle("Show icons only##HousingOverlayIconsOnly", ref iconsOnly)) {
            _config.HousingOverlayIconsOnly = iconsOnly;
            _configSync.Save();
        }

        var dock = _config.HousingOverlayDock;
        var offsetY = _config.HousingOverlayOffsetY;
        if (DrawPosition(ref dock, ref offsetY)) {
            _config.HousingOverlayDock = dock;
            _config.HousingOverlayOffsetY = offsetY;
            _configSync.Save();
        }
    }

    private void DrawTargetOptions() {
        var showObjects = _config.TargetOverlayShowObjects;
        if (ImUi.SettingToggle("Also for objects (doors, aetherytes, chests...)##TargetOverlayObjects", ref showObjects)) {
            _config.TargetOverlayShowObjects = showObjects;
            _configSync.Save();
        }

        var iconsOnly = _config.TargetOverlayIconsOnly;
        if (ImUi.SettingToggle("Show icons only##TargetOverlayIconsOnly", ref iconsOnly)) {
            _config.TargetOverlayIconsOnly = iconsOnly;
            _configSync.Save();
        }

        var dock = _config.TargetOverlayDock;
        var offsetY = _config.TargetOverlayOffsetY;
        if (DrawPosition(ref dock, ref offsetY)) {
            _config.TargetOverlayDock = dock;
            _config.TargetOverlayOffsetY = offsetY;
            _configSync.Save();
        }
    }

    /// <summary>Side of the screen and vertical offset (a fraction of the screen height, shown as a percentage).</summary>
    private static bool DrawPosition(ref AetheryteOverlayDock dock, ref float offsetY) {
        var changed = ImUi.SettingEnum("Position", ref dock, DockLabels);

        using (ImRaii.Disabled(dock == AetheryteOverlayDock.Free)) {
            var percent = (int)MathF.Round(offsetY * 100f);
            if (ImUi.SettingSlider("Vertical offset", ref percent, -50, 50, 0, "%d%%")) {
                offsetY = percent / 100f;
                changed = true;
            }
        }
        return changed;
    }
}
