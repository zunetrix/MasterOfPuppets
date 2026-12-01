using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Resources;
using MasterOfPuppets.Util.ImGuiExt;

namespace MasterOfPuppets;

/// <summary>Settings of the screen overlays (aetheryte travel, housing). Opened from the Teleport page too.</summary>
public class OverlaySettingsWidget : Widget {
    public const string TabId = "Overlays";

    private Plugin Plugin { get; }

    internal OverlaySettingsWidget(Plugin plugin) {
        Plugin = plugin;
    }

    public override void Draw() {
        using (ImGuiGroupPanel.BeginGroupPanel("Aetheryte Overlay")) {
            var showOverlay = Plugin.Config.ShowAetheryteOverlay;
            if (ImGui.Checkbox("Show overlay when standing near an aetheryte", ref showOverlay)) {
                Plugin.Config.ShowAetheryteOverlay = showOverlay;
                Plugin.IpcProvider.SyncConfiguration();
            }

            ImGui.SameLine();
            if (ImGuiUtil.IconButton(FontAwesomeIcon.Users, $"##ShowCharactersBtn", Language.ShowCharactersBtn)) {
                Plugin.Windows.OpenPage(Pages.Characters);
            }
            ImGuiUtil.ToolTip("Global toggle. Each character can also be enabled/disabled in the Characters settings");


            using (ImRaii.Disabled(!showOverlay)) {
                ImGui.Indent();

                var showAethernet = Plugin.Config.AetheryteOverlayShowAethernet;
                if (ImGui.Checkbox("Aethernet##OverlayAethernet", ref showAethernet)) {
                    Plugin.Config.AetheryteOverlayShowAethernet = showAethernet;
                    Plugin.IpcProvider.SyncConfiguration();
                }

                using (ImRaii.Disabled(!showAethernet)) {
                    ImGui.Indent();
                    var nativeMap = Plugin.Config.AetheryteOverlayNativeMapPreview;
                    if (ImGui.Checkbox("Show destination on native aethernet map##OverlayNativeMap", ref nativeMap)) {
                        Plugin.Config.AetheryteOverlayNativeMapPreview = nativeMap;
                        Plugin.IpcProvider.SyncConfiguration();
                    }
                    ImGuiUtil.ToolTip("Opening the Aethernet submenu interacts with the aetheryte to open the game's aethernet window.\nHovering a destination in the overlay moves the native map to it.");
                    ImGui.Unindent();
                }

                var showResidential = Plugin.Config.AetheryteOverlayShowResidential;
                if (ImGui.Checkbox("Residential Travel##OverlayResidential", ref showResidential)) {
                    Plugin.Config.AetheryteOverlayShowResidential = showResidential;
                    Plugin.IpcProvider.SyncConfiguration();
                }

                var showWorldVisit = Plugin.Config.AetheryteOverlayShowWorldVisit;
                if (ImGui.Checkbox("World Visit##OverlayWorldVisit", ref showWorldVisit)) {
                    Plugin.Config.AetheryteOverlayShowWorldVisit = showWorldVisit;
                    Plugin.IpcProvider.SyncConfiguration();
                }

                ImGui.Spacing();

                var iconsOnly = Plugin.Config.AetheryteOverlayIconsOnly;
                if (ImGui.Checkbox("Show category icons only (no text)##OverlayIconsOnly", ref iconsOnly)) {
                    Plugin.Config.AetheryteOverlayIconsOnly = iconsOnly;
                    Plugin.IpcProvider.SyncConfiguration();
                }

                var dock = (int)Plugin.Config.AetheryteOverlayDock;
                ImGui.SetNextItemWidth(150f * ImGuiHelpers.GlobalScale);
                if (ImGui.Combo("Position##OverlayDock", ref dock, ["Left side", "Right side", "Free (drag)"])) {
                    Plugin.Config.AetheryteOverlayDock = (AetheryteOverlayDock)dock;
                    Plugin.IpcProvider.SyncConfiguration();
                }

                using (ImRaii.Disabled(Plugin.Config.AetheryteOverlayDock == AetheryteOverlayDock.Free)) {
                    var offsetY = Plugin.Config.AetheryteOverlayOffsetY * 100f;
                    ImGui.SetNextItemWidth(150f * ImGuiHelpers.GlobalScale);
                    if (ImGui.SliderFloat("Vertical offset##OverlayOffsetY", ref offsetY, -50f, 50f, "%.0f%%")) {
                        Plugin.Config.AetheryteOverlayOffsetY = offsetY / 100f;
                    }
                    if (ImGui.IsItemDeactivatedAfterEdit())
                        Plugin.IpcProvider.SyncConfiguration();
                }

                ImGui.Unindent();
            }
        }

        ImGui.Spacing();
        ImGui.Spacing();

        using (ImGuiGroupPanel.BeginGroupPanel("Housing Overlay")) {
            var showOverlay = Plugin.Config.ShowHousingOverlay;
            if (ImGui.Checkbox("Show overlay when standing near a house entrance / exit or inn room exit", ref showOverlay)) {
                Plugin.Config.ShowHousingOverlay = showOverlay;
                Plugin.IpcProvider.SyncConfiguration();
            }
            ImGuiUtil.ToolTip("Only in residential districts, house interiors and inn rooms. Uses the same per-character overlay toggle as the aetheryte overlay");

            using (ImRaii.Disabled(!showOverlay)) {
                ImGui.Indent();

                var range = Plugin.Config.HousingOverlayRange;
                ImGui.SetNextItemWidth(150f * ImGuiHelpers.GlobalScale);
                if (ImGui.SliderFloat("Detection range##HousingOverlayRange", ref range, 1f, 6f, "%.0f"))
                    Plugin.Config.HousingOverlayRange = range;
                if (ImGui.IsItemDeactivatedAfterEdit())
                    Plugin.IpcProvider.SyncConfiguration();
                ImGuiUtil.ToolTip("Distance from the door at which the overlay appears. The action walks into interact range by itself");

                var anywhereInside = Plugin.Config.HousingOverlayShowAnywhereInside;
                if (ImGui.Checkbox("Show anywhere inside a house (Exit / Front Door)##HousingOverlayInside", ref anywhereInside)) {
                    Plugin.Config.HousingOverlayShowAnywhereInside = anywhereInside;
                    Plugin.IpcProvider.SyncConfiguration();
                }

                var innExit = Plugin.Config.HousingOverlayShowInnExit;
                if (ImGui.Checkbox("Show Inn Room exit##HousingOverlayInnExit", ref innExit)) {
                    Plugin.Config.HousingOverlayShowInnExit = innExit;
                    Plugin.IpcProvider.SyncConfiguration();
                }

                ImGui.Spacing();

                var iconsOnly = Plugin.Config.HousingOverlayIconsOnly;
                if (ImGui.Checkbox("Show icons only##HousingOverlayIconsOnly", ref iconsOnly)) {
                    Plugin.Config.HousingOverlayIconsOnly = iconsOnly;
                    Plugin.IpcProvider.SyncConfiguration();
                }

                var dock = (int)Plugin.Config.HousingOverlayDock;
                ImGui.SetNextItemWidth(150f * ImGuiHelpers.GlobalScale);
                if (ImGui.Combo("Position##HousingOverlayDock", ref dock, ["Left side", "Right side", "Free (drag)"])) {
                    Plugin.Config.HousingOverlayDock = (AetheryteOverlayDock)dock;
                    Plugin.IpcProvider.SyncConfiguration();
                }

                using (ImRaii.Disabled(Plugin.Config.HousingOverlayDock == AetheryteOverlayDock.Free)) {
                    var offsetY = Plugin.Config.HousingOverlayOffsetY * 100f;
                    ImGui.SetNextItemWidth(150f * ImGuiHelpers.GlobalScale);
                    if (ImGui.SliderFloat("Vertical offset##HousingOverlayOffsetY", ref offsetY, -50f, 50f, "%.0f%%"))
                        Plugin.Config.HousingOverlayOffsetY = offsetY / 100f;
                    if (ImGui.IsItemDeactivatedAfterEdit())
                        Plugin.IpcProvider.SyncConfiguration();
                }

                ImGui.Unindent();
            }
        }
    }
}
