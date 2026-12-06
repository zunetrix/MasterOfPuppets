using System;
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

        var (cols, btnW) = CmdGrid.Layout();

        CmdGrid.Section("HOUSE", cols, btnW, [
            new(FontAwesomeIcon.HouseCircleCheck, "Enter House", "/mop enterhouse",     Style.Components.ButtonSuccessNormal, () => _ipcProvider.ExecuteEnterHouse()),
            new(FontAwesomeIcon.HouseCircleXmark, "Exit House", "/mop exithouse", Style.Components.ButtonDangerNormal,  () => _ipcProvider.ExecuteExitHouse()),
            new(FontAwesomeIcon.DoorClosed, "Move To Front Door", "/mop movefrontdoor", Style.Components.ButtonBlueNormal,  () => _ipcProvider.ExecuteMoveToFrontDoor()),
            new(FontAwesomeIcon.DoorOpen, "Exit Inn Room", "/mop exitinn", Style.Components.ButtonDangerNormal,  () => _ipcProvider.ExecuteExitInn()),
        ]);

        CmdGrid.Section("ESTATE", cols, btnW, [
            new(FontAwesomeIcon.City, "Free Company Estate", "/mop estate \"Name\" fc",            Style.Components.ButtonBlueNormal, () => _ipcProvider.ExecuteTeleportToEstate(DalamudApi.PlayerState.CharacterName, "fc")),
            new(FontAwesomeIcon.Home, "Private Estate",       "/mop estate \"Name\" pe",           Style.Components.ButtonBlueNormal,  () => _ipcProvider.ExecuteTeleportToEstate(DalamudApi.PlayerState.CharacterName, "pe")),
            new(FontAwesomeIcon.Building, "Apartments",    "/mop estate \"Name\" ap",         Style.Components.ButtonBlueNormal, () => _ipcProvider.ExecuteTeleportToEstate(DalamudApi.PlayerState.CharacterName, "ap")),
        ]);

        ImGui.Spacing();

        using (ImUi.GroupPanel("Residential Travel")) {
            ImUi.ToolTip("/mop ward <1-30>");
            AetheryteTravelPanel.DrawResidential(_ipcProvider, 6);
        }

        ImGui.Spacing();

        using (ImUi.GroupPanel("World Visit")) {
            ImUi.ToolTip("/mop world <WorldName>");
            AetheryteTravelPanel.DrawWorldVisit(_ipcProvider);
        }

        // ImGui.Spacing();

        // using (ImUi.GroupPanel("Aethernet")) {
        //     AethernetCatalog.TryGetContext(out var ctx);
        //     AetheryteTravelPanel.DrawAethernet(_ipcProvider, ctx.Object != null ? ctx : null);
        // }

        if (HasTravelPlugin()) {
            ImGui.Spacing();
            ImGui.Spacing();
            DrawLifestreamDataCenterTravelSection();
        }
    }

    private void DrawLifestreamDataCenterTravelSection() {
        using var group = ImUi.GroupPanel("Lifestream Data Center Travel");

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
                        _ipcProvider.ExecuteTextCommand($"/li {world.Name}");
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
