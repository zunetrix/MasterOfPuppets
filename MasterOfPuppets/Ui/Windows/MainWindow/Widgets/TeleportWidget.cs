using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Ipc;

namespace MasterOfPuppets;

/// <summary>House / estate commands, residential and world travel, Lifestream data center travel.</summary>
internal sealed class TeleportWidget : Widget {
    private readonly IpcProvider _ipcProvider;
    private readonly WindowManager _windows;
    // region of the character when the data center tabs were last drawn: a change selects the new region's tab
    private uint? _shownRegion;

    public TeleportWidget(IpcProvider ipcProvider, WindowManager windows) {
        _ipcProvider = ipcProvider;
        _windows = windows;
    }

    public override void Draw() {
        using var scroll = ImRaii.Child("##TeleportSectionScroll", new Vector2(-1, -1), false);

        if (ImUi.IconButton(FontAwesomeIcon.Cog, "##TeleportOverlaySettingsBtn", "Overlay settings"))
            SettingsWidget.Open(_windows, OverlaySettingsWidget.TabId);
        ImGui.SameLine();
        ImGui.TextDisabled("Aetheryte and housing overlay settings");
        ImGui.Spacing();

        using (ImUi.Card("House", FontAwesomeIcon.Home)) {
            var (cols, btnW) = CmdGrid.Layout();
            CmdGrid.Grid("##gridHouse", cols, btnW, [
                new(FontAwesomeIcon.HouseCircleCheck, "Enter House", "/mop enterhouse", Style.Components.ButtonSuccessNormal, () => _ipcProvider.ExecuteEnterHouse()),
                new(FontAwesomeIcon.HouseCircleXmark, "Exit House", "/mop exithouse", Style.Components.ButtonDangerNormal, () => _ipcProvider.ExecuteExitHouse()),
                new(FontAwesomeIcon.DoorClosed, "Move To Front Door", "/mop movefrontdoor", Style.Components.ButtonBlueNormal, () => _ipcProvider.ExecuteMoveToFrontDoor()),
                new(FontAwesomeIcon.DoorOpen, "Exit Inn Room", "/mop exitinn", Style.Components.ButtonDangerNormal, () => _ipcProvider.ExecuteExitInn()),
            ]);
        }

        using (ImUi.Card("Estate", FontAwesomeIcon.City, trailing: "/mop estate \"Name\" fc|pe|ap")) {
            var (cols, btnW) = CmdGrid.Layout();
            CmdGrid.Grid("##gridEstate", cols, btnW, [
                new(FontAwesomeIcon.City, "Free Company Estate", "/mop estate \"Name\" fc", Style.Components.ButtonBlueNormal, () => _ipcProvider.ExecuteTeleportToEstate(DalamudApi.PlayerState.CharacterName, "fc")),
                new(FontAwesomeIcon.Home, "Private Estate", "/mop estate \"Name\" pe", Style.Components.ButtonBlueNormal, () => _ipcProvider.ExecuteTeleportToEstate(DalamudApi.PlayerState.CharacterName, "pe")),
                new(FontAwesomeIcon.Building, "Apartments", "/mop estate \"Name\" ap", Style.Components.ButtonBlueNormal, () => _ipcProvider.ExecuteTeleportToEstate(DalamudApi.PlayerState.CharacterName, "ap")),
            ]);
        }

        using (ImUi.Card("Residential Travel", FontAwesomeIcon.MapMarkerAlt, trailing: "/mop ward <1-30>"))
            AetheryteTravelPanel.DrawResidential(_ipcProvider, 6);

        using (ImUi.Card("World Visit", FontAwesomeIcon.Globe, trailing: "/mop world <WorldName>"))
            AetheryteTravelPanel.DrawWorldVisit(_ipcProvider);

        // ImGui.Spacing();

        // using (ImUi.GroupPanel("Aethernet")) {
        //     AethernetCatalog.TryGetContext(out var ctx);
        //     AetheryteTravelPanel.DrawAethernet(_ipcProvider, ctx.Object != null ? ctx : null);
        // }

        if (HasTravelPlugin())
            DrawLifestreamDataCenterTravelSection();
    }

    private void DrawLifestreamDataCenterTravelSection() {
        using var card = ImUi.Card("Data Center Travel", FontAwesomeIcon.Server, trailing: "Lifestream: /li <World>");

        var localPlayer = DalamudApi.PlayerState;
        var currentWorld = localPlayer.IsLoaded ? localPlayer.CurrentWorld.ValueNullable : null;

        if (currentWorld == null) {
            ImGui.TextDisabled("Not logged in");
            return;
        }

        // JP = 1, NA = 2, EU = 3, OC = 4: a tab per region the character can travel to, its data centers (display DC) as columns.
        // What is reachable depends on the home world's region, not on where the character is visiting.
        var currentRegionId = WorldCatalog.GetRegion(currentWorld.Value);
        var homeWorld = localPlayer.HomeWorld.ValueNullable;
        var homeRegionId = homeWorld != null ? WorldCatalog.GetRegion(homeWorld.Value) : currentRegionId;
        var currentDisplayDc = WorldCatalog.GetDisplayDataCenterId(currentWorld.Value);
        var regions = WorldCatalog.GetDataCenterTravelRegions(homeRegionId)
            .Where(r => WorldCatalog.GetRegionDataCenterGroups(r.Region).Count > 0)
            .ToList();

        if (regions.Count == 0) {
            ImGui.TextDisabled("No data centers to show");
            return;
        }
        // CN / KR / TW: one region, no tabs
        if (regions.Count == 1) {
            DrawDataCenterTable(regions[0].Region, WorldCatalog.GetRegionDataCenterGroups(regions[0].Region), currentWorld.Value.RowId, currentDisplayDc);
            return;
        }

        // opens on the character's region, again after a travel to another region
        var selectRegion = _shownRegion != currentRegionId;
        _shownRegion = currentRegionId;

        using var tabs = ImRaii.TabBar("##DCTravelRegions");
        if (!tabs)
            return;
        foreach (var (region, name) in regions) {
            var label = region == currentRegionId ? $"{name} (here)" : region == homeRegionId ? $"{name} (home)" : name;
            var flags = selectRegion && region == currentRegionId ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
            using var tab = ImRaii.TabItem($"{label}###region{region}", flags);
            if (tab)
                DrawDataCenterTable(region, WorldCatalog.GetRegionDataCenterGroups(region), currentWorld.Value.RowId, currentDisplayDc);
        }
    }

    private void DrawDataCenterTable(uint region, List<WorldCatalog.DataCenterGroup> datacenters, uint currentWorldId, uint currentDisplayDc) {
        using var table = ImRaii.Table($"##DCTravelTable{region}", datacenters.Count,
            ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.BordersV | ImGuiTableFlags.BordersOuter | ImGuiTableFlags.NoSavedSettings);
        if (!table)
            return;

        foreach (var dc in datacenters)
            ImGui.TableSetupColumn($"{(currentDisplayDc == dc.Id ? "> " : "")}{dc.Name}##dc{dc.Id}");
        ImGui.TableHeadersRow();
        ImGui.TableNextRow();

        foreach (var dc in datacenters) {
            ImGui.TableNextColumn();

            foreach (var world in dc.Worlds) {
                var btnText = $"{(currentWorldId == world.RowId ? "> " : "")}{world.Name}";
                if (ImGui.Button($"{btnText}##DCWorld{world.RowId}", new Vector2(ImGui.GetContentRegionAvail().X, 0)))
                    _ipcProvider.ExecuteTextCommand($"/li {world.Name}");
            }
        }
    }

    private static bool HasTravelPlugin() {
        return DalamudApi.PluginInterface.InstalledPlugins
            .Any(p => p.IsLoaded && string.Equals(p.InternalName, "Lifestream", StringComparison.OrdinalIgnoreCase));
    }
}
