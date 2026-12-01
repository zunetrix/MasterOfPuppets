using System;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Util.ImGuiExt;

namespace MasterOfPuppets;

/// <summary>House / estate commands, residential and world travel, Lifestream data center travel.</summary>
public sealed class TeleportWidget : Widget {
    private Plugin Plugin { get; }

    internal TeleportWidget(Plugin plugin) {
        Plugin = plugin;
    }

    public override void Draw() {
        using var scroll = ImRaii.Child("##TeleportSectionScroll", new Vector2(-1, -1), false);

        if (ImGuiUtil.IconButton(FontAwesomeIcon.Cog, "##TeleportOverlaySettingsBtn", "Overlay settings"))
            SettingsWidget.Open(Plugin.Windows, OverlaySettingsWidget.TabId);
        ImGui.SameLine();
        ImGui.TextDisabled("Aetheryte and housing overlay settings");
        ImGui.Spacing();

        var (cols, btnW) = CmdGrid.Layout();

        CmdGrid.Section("HOUSE", cols, btnW, [
            new(FontAwesomeIcon.HouseCircleCheck, "Enter House", "/mop enterhouse",     Style.Components.ButtonSuccessNormal, () => Plugin.IpcProvider.ExecuteEnterHouse()),
            new(FontAwesomeIcon.HouseCircleXmark, "Exit House", "/mop exithouse", Style.Components.ButtonDangerNormal,  () => Plugin.IpcProvider.ExecuteExitHouse()),
            new(FontAwesomeIcon.DoorClosed, "Move To Front Door", "/mop movefrontdoor", Style.Components.ButtonBlueNormal,  () => Plugin.IpcProvider.ExecuteMoveToFrontDoor()),
            new(FontAwesomeIcon.DoorOpen, "Exit Inn Room", "/mop exitinn", Style.Components.ButtonDangerNormal,  () => Plugin.IpcProvider.ExecuteExitInn()),
        ]);

        CmdGrid.Section("ESTATE", cols, btnW, [
            new(FontAwesomeIcon.City, "Free Company Estate", "/mop estate \"Name\" fc",            Style.Components.ButtonBlueNormal, () => Plugin.IpcProvider.ExecuteTeleportToEstate(DalamudApi.PlayerState.CharacterName, "fc")),
            new(FontAwesomeIcon.Home, "Private Estate",       "/mop estate \"Name\" pe",           Style.Components.ButtonBlueNormal,  () => Plugin.IpcProvider.ExecuteTeleportToEstate(DalamudApi.PlayerState.CharacterName, "pe")),
            new(FontAwesomeIcon.Building, "Apartments",    "/mop estate \"Name\" ap",         Style.Components.ButtonBlueNormal, () => Plugin.IpcProvider.ExecuteTeleportToEstate(DalamudApi.PlayerState.CharacterName, "ap")),
        ]);

        ImGui.Spacing();

        using (ImGuiGroupPanel.BeginGroupPanel("Residential Travel")) {
            ImGuiUtil.ToolTip("/mop ward <1-30>");
            AetheryteTravelPanel.DrawResidential(Plugin, 6);
        }

        ImGui.Spacing();

        using (ImGuiGroupPanel.BeginGroupPanel("World Visit")) {
            ImGuiUtil.ToolTip("/mop world <WorldName>");
            AetheryteTravelPanel.DrawWorldVisit(Plugin);
        }

        // ImGui.Spacing();

        // using (ImGuiGroupPanel.BeginGroupPanel("Aethernet")) {
        //     AethernetCatalog.TryGetContext(out var ctx);
        //     AetheryteTravelPanel.DrawAethernet(Plugin, ctx.Object != null ? ctx : null);
        // }

        if (HasTravelPlugin()) {
            ImGui.Spacing();
            ImGui.Spacing();
            DrawLifestreamDataCenterTravelSection();
        }
    }

    private void DrawLifestreamDataCenterTravelSection() {
        using var group = ImGuiGroupPanel.BeginGroupPanel("Lifestream Data Center Travel");

        var localPlayer = DalamudApi.PlayerState;
        var currentWorld = localPlayer.IsLoaded ? localPlayer.CurrentWorld.ValueNullable : null;

        if (currentWorld == null) {
            ImGui.TextDisabled("Not logged in");
            return;
        }

        // JP = 1, NA = 2, EU = 3, OC = 4 - grouped by display DC
        var currentRegionId = currentWorld.Value.DataCenter.ValueNullable?.Region.RowId ?? 0;
        // non merged datacenters
        var datacenters = WorldCatalog.GetDataCenterTravelGroups(currentRegionId).Where(dc => !WorldCatalog.IsMergedGroup(dc)).ToList();
        if (datacenters.Count == 0) {
            ImGui.TextDisabled("No data centers to show");
            return;
        }

        var currentDisplayDc = WorldCatalog.GetDisplayDataCenterId(currentWorld.Value);

        if (ImGui.BeginTable("##DCTravelTable", datacenters.Count, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.BordersV | ImGuiTableFlags.BordersOuter | ImGuiTableFlags.NoSavedSettings)) {
            foreach (var dc in datacenters) {
                var isCurrentDc = currentDisplayDc == dc.Id;
                ImGui.TableSetupColumn($"{(isCurrentDc ? "> " : "")}{dc.Name}##dc{dc.Id}");
            }
            ImGui.TableHeadersRow();
            ImGui.TableNextRow();

            foreach (var dc in datacenters) {
                ImGui.TableNextColumn();

                foreach (var world in dc.Worlds) {
                    var isCurrentWorld = currentWorld.Value.RowId == world.RowId;
                    var btnText = $"{(isCurrentWorld ? "> " : "")}{world.Name}";

                    float btnWidth = ImGui.GetContentRegionAvail().X;
                    if (ImGui.Button($"{btnText}##DCWorld{world.RowId}", new Vector2(btnWidth, 0))) {
                        Plugin.IpcProvider.ExecuteTextCommand($"/li {world.Name}");
                    }
                }
            }
            ImGui.EndTable();
        }
    }

    private static bool HasTravelPlugin() {
        return DalamudApi.PluginInterface.InstalledPlugins
            .Any(p => p.IsLoaded && string.Equals(p.InternalName, "Lifestream", StringComparison.OrdinalIgnoreCase));
    }
}
