using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

/// <summary>Settings of the screen overlays (aetheryte travel, housing, NPC target). Opened from the Teleport page too.</summary>
internal class OverlaySettingsWidget : Widget {
    public const string TabId = "Overlays";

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
            if (ImGui.Checkbox("Show overlay when standing near an aetheryte", ref showOverlay)) {
                _config.ShowAetheryteOverlay = showOverlay;
                _configSync.Save();
            }

            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Users, $"##ShowCharactersBtn", Language.ShowCharactersBtn)) {
                _windows.OpenPage(Pages.Characters);
            }
            ImUi.ToolTip("Global toggle. Each character can also be enabled/disabled in the Characters settings");


            using (ImRaii.Disabled(!showOverlay)) {
                ImGui.Indent();

                var showAethernet = _config.AetheryteOverlayShowAethernet;
                if (ImGui.Checkbox("Aethernet##OverlayAethernet", ref showAethernet)) {
                    _config.AetheryteOverlayShowAethernet = showAethernet;
                    _configSync.Save();
                }

                using (ImRaii.Disabled(!showAethernet)) {
                    ImGui.Indent();
                    var nativeMap = _config.AetheryteOverlayNativeMapPreview;
                    if (ImGui.Checkbox("Show destination on native aethernet map##OverlayNativeMap", ref nativeMap)) {
                        _config.AetheryteOverlayNativeMapPreview = nativeMap;
                        _configSync.Save();
                    }
                    ImUi.ToolTip("Opening the Aethernet submenu interacts with the aetheryte to open the game's aethernet window.\nHovering a destination in the overlay moves the native map to it.");
                    ImGui.Unindent();
                }

                var showResidential = _config.AetheryteOverlayShowResidential;
                if (ImGui.Checkbox("Residential Travel##OverlayResidential", ref showResidential)) {
                    _config.AetheryteOverlayShowResidential = showResidential;
                    _configSync.Save();
                }

                var showWorldVisit = _config.AetheryteOverlayShowWorldVisit;
                if (ImGui.Checkbox("World Visit##OverlayWorldVisit", ref showWorldVisit)) {
                    _config.AetheryteOverlayShowWorldVisit = showWorldVisit;
                    _configSync.Save();
                }

                ImGui.Spacing();

                var iconsOnly = _config.AetheryteOverlayIconsOnly;
                if (ImGui.Checkbox("Show category icons only (no text)##OverlayIconsOnly", ref iconsOnly)) {
                    _config.AetheryteOverlayIconsOnly = iconsOnly;
                    _configSync.Save();
                }

                var dock = (int)_config.AetheryteOverlayDock;
                ImGui.SetNextItemWidth(150f * ImGuiHelpers.GlobalScale);
                if (ImGui.Combo("Position##OverlayDock", ref dock, ["Left side", "Right side", "Free (drag)"])) {
                    _config.AetheryteOverlayDock = (AetheryteOverlayDock)dock;
                    _configSync.Save();
                }

                using (ImRaii.Disabled(_config.AetheryteOverlayDock == AetheryteOverlayDock.Free)) {
                    var offsetY = _config.AetheryteOverlayOffsetY * 100f;
                    ImGui.SetNextItemWidth(150f * ImGuiHelpers.GlobalScale);
                    if (ImGui.SliderFloat("Vertical offset##OverlayOffsetY", ref offsetY, -50f, 50f, "%.0f%%")) {
                        _config.AetheryteOverlayOffsetY = offsetY / 100f;
                    }
                    if (ImGui.IsItemDeactivatedAfterEdit())
                        _configSync.Save();
                }

                ImGui.Unindent();
            }
        }

        ImGui.Spacing();
        ImGui.Spacing();

        using (ImUi.Card("Housing Overlay", FontAwesomeIcon.Home)) {
            var showOverlay = _config.ShowHousingOverlay;
            if (ImGui.Checkbox("Show overlay when standing near a house entrance / exit or inn room exit", ref showOverlay)) {
                _config.ShowHousingOverlay = showOverlay;
                _configSync.Save();
            }
            ImUi.ToolTip("Only in residential districts, house interiors and inn rooms. Uses the same per-character overlay toggle as the aetheryte overlay");

            using (ImRaii.Disabled(!showOverlay)) {
                ImGui.Indent();

                var range = _config.HousingOverlayRange;
                ImGui.SetNextItemWidth(150f * ImGuiHelpers.GlobalScale);
                if (ImGui.SliderFloat("Detection range##HousingOverlayRange", ref range, 1f, 6f, "%.0f"))
                    _config.HousingOverlayRange = range;
                if (ImGui.IsItemDeactivatedAfterEdit())
                    _configSync.Save();
                ImUi.ToolTip("Distance from the door at which the overlay appears. The action walks into interact range by itself");

                var anywhereInside = _config.HousingOverlayShowAnywhereInside;
                if (ImGui.Checkbox("Show anywhere inside a house (Exit / Front Door)##HousingOverlayInside", ref anywhereInside)) {
                    _config.HousingOverlayShowAnywhereInside = anywhereInside;
                    _configSync.Save();
                }

                var innExit = _config.HousingOverlayShowInnExit;
                if (ImGui.Checkbox("Show Inn Room exit##HousingOverlayInnExit", ref innExit)) {
                    _config.HousingOverlayShowInnExit = innExit;
                    _configSync.Save();
                }

                ImGui.Spacing();

                var iconsOnly = _config.HousingOverlayIconsOnly;
                if (ImGui.Checkbox("Show icons only##HousingOverlayIconsOnly", ref iconsOnly)) {
                    _config.HousingOverlayIconsOnly = iconsOnly;
                    _configSync.Save();
                }

                var dock = (int)_config.HousingOverlayDock;
                ImGui.SetNextItemWidth(150f * ImGuiHelpers.GlobalScale);
                if (ImGui.Combo("Position##HousingOverlayDock", ref dock, ["Left side", "Right side", "Free (drag)"])) {
                    _config.HousingOverlayDock = (AetheryteOverlayDock)dock;
                    _configSync.Save();
                }

                using (ImRaii.Disabled(_config.HousingOverlayDock == AetheryteOverlayDock.Free)) {
                    var offsetY = _config.HousingOverlayOffsetY * 100f;
                    ImGui.SetNextItemWidth(150f * ImGuiHelpers.GlobalScale);
                    if (ImGui.SliderFloat("Vertical offset##HousingOverlayOffsetY", ref offsetY, -50f, 50f, "%.0f%%"))
                        _config.HousingOverlayOffsetY = offsetY / 100f;
                    if (ImGui.IsItemDeactivatedAfterEdit())
                        _configSync.Save();
                }

                ImGui.Unindent();
            }
        }

        ImGui.Spacing();
        ImGui.Spacing();

        DrawTargetOverlay();
    }

    private void DrawTargetOverlay() {
        using (ImUi.Card("NPC Target Overlay", FontAwesomeIcon.Crosshairs)) {
            var showOverlay = _config.ShowTargetOverlay;
            if (ImGui.Checkbox("Show overlay when targeting an NPC", ref showOverlay)) {
                _config.ShowTargetOverlay = showOverlay;
                _configSync.Save();
            }
            ImUi.ToolTip("Buttons to broadcast Interact With My Target (all clients) and Move To My Target (other clients). Hidden in combat and cutscenes. Uses the same per-character overlay toggle as the aetheryte overlay");

            using (ImRaii.Disabled(!showOverlay)) {
                ImGui.Indent();

                var showObjects = _config.TargetOverlayShowObjects;
                if (ImGui.Checkbox("Also for objects (doors, aetherytes, chests...)##TargetOverlayObjects", ref showObjects)) {
                    _config.TargetOverlayShowObjects = showObjects;
                    _configSync.Save();
                }

                ImGui.Spacing();

                var iconsOnly = _config.TargetOverlayIconsOnly;
                if (ImGui.Checkbox("Show icons only##TargetOverlayIconsOnly", ref iconsOnly)) {
                    _config.TargetOverlayIconsOnly = iconsOnly;
                    _configSync.Save();
                }

                var dock = (int)_config.TargetOverlayDock;
                ImGui.SetNextItemWidth(150f * ImGuiHelpers.GlobalScale);
                if (ImGui.Combo("Position##TargetOverlayDock", ref dock, ["Left side", "Right side", "Free (drag)"])) {
                    _config.TargetOverlayDock = (AetheryteOverlayDock)dock;
                    _configSync.Save();
                }

                using (ImRaii.Disabled(_config.TargetOverlayDock == AetheryteOverlayDock.Free)) {
                    var offsetY = _config.TargetOverlayOffsetY * 100f;
                    ImGui.SetNextItemWidth(150f * ImGuiHelpers.GlobalScale);
                    if (ImGui.SliderFloat("Vertical offset##TargetOverlayOffsetY", ref offsetY, -50f, 50f, "%.0f%%"))
                        _config.TargetOverlayOffsetY = offsetY / 100f;
                    if (ImGui.IsItemDeactivatedAfterEdit())
                        _configSync.Save();
                }

                ImGui.Unindent();
            }
        }
    }
}
