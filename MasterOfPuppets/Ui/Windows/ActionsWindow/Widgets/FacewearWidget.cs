
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Ipc;
using MasterOfPuppets.Resources;

namespace MasterOfPuppets.Actions;

internal class FacewearWidget : Widget {
    public override string? Subtitle => "Click an icon to broadcast it, right-click to copy the command";

    private readonly List<ExecutableAction> UnlockedActions = new();
    private string _searchString = string.Empty;
    private readonly List<int> ListSearchedIndexes = new();
    private bool _filterCommonItems = false;
    private int _seenUnlockVersion;

    private IpcProvider IpcProvider { get; }
    private Configuration Config { get; }
    private ConfigSync ConfigSync { get; }

    public FacewearWidget(IpcProvider ipcProvider, Configuration config, ConfigSync configSync) {
        IpcProvider = ipcProvider;
        Config = config;
        ConfigSync = configSync;
    }

    public override void OnShow() {
        ReloadData();
        base.OnShow();
    }

    public override void OnHide() {
        ListSearchedIndexes.Clear();
        _searchString = string.Empty;
        base.OnHide();
    }

    public override void Draw() {
        // peer unlocked data arrived: filter again
        if (_filterCommonItems && _seenUnlockVersion != IpcProvider.UnlockedStateVersion) {
            _seenUnlockVersion = IpcProvider.UnlockedStateVersion;
            Search();
        }

        using (ImRaii.Group()) {
            DrawHeader();
        }

        ImGui.BeginChild("##FacewerarListScrollableContent", new Vector2(-1, 0), false, ImGuiWindowFlags.NoScrollbar);
        DrawFacewearGird();
        ImGui.EndChild();
    }

    private void ReloadData() {
        UnlockedActions.Clear();
        UnlockedActions.AddRange(FacewearHelper.GetAllowedItems());
    }

    private void Search() {
        ListSearchedIndexes.Clear();
        ListSearchedIndexes.AddRange(
            UnlockedActions
            .Select((item, index) => new { item, index })
            .Where(x => {
                if (!string.IsNullOrEmpty(_searchString) &&
                    !x.item.ActionName.Contains(_searchString, StringComparison.OrdinalIgnoreCase))
                    return false;

                if (_filterCommonItems) {
                    var common = IpcProvider.CommonFaceWear;

                    if (common.Count > 0 && !common.Contains(x.item.ActionId))
                        return false;
                }

                return true;
            })
            .Select(x => x.index)
        );
    }

    private void DrawHeader() {
        if (ImUi.IconButton(FontAwesomeIcon.Sync, $"##FacewearReloadDataBtn", "Reload")) {
            ReloadData();
        }

        ImGui.SameLine();
        if (ImUi.IconButtonStyled(
            FontAwesomeIcon.SatelliteDish,
            IpcProvider.UnlockedStateInSync ? ImUiTone.Success : ImUiTone.Danger,
            "##FacewearSyncPeersBtn",
            "Sync unlocked data with the peers: every client reads its unlocks again (emotes, facewear, fashion, items, minions, mounts).\nRed: some online peer's data is missing or out of date. Changes are fetched automatically.")) {
            IpcProvider.RequestUnlockedState();
        }

        ImGui.SameLine();
        DrawFilterButton();

        ImGui.SameLine();
        ImGui.SetNextItemWidth(400 * ImGuiHelpers.GlobalScale);
        if (ImGui.InputTextWithHint("##FacewearSearchInput", Language.SearchInputLabel, ref _searchString, 255, ImGuiInputTextFlags.AutoSelectAll)) {
            Search();
        }

        ImGui.SameLine();
        ImGui.Text("Size:");
        ImGui.SameLine();
        int facewearIconSize = (int)Config.ActionIconSize;
        ImGui.SetNextItemWidth(70 * ImGuiHelpers.GlobalScale);
        if (ImGui.DragInt("##FacewearIconSize", ref facewearIconSize, 1, 20, 150)) {
            Config.ActionIconSize = Math.Clamp(facewearIconSize, 20, 150);
            ConfigSync.Save();
        }
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) {
            Config.ActionIconSize = 48;
            ConfigSync.Save();
        }
        ImUi.ToolTip("Icon size (drag or double-click to type)");

        ImGui.SameLine();
        if (ImGui.Button(Language.UnequipBtn)) {
            IpcProvider.ExecuteUnequipGlasses();
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
    }

    private void DrawFilterButton() {
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Filter, "##btnShowFacewearFilter", "Filter")) {
            ImGui.OpenPopup("FacewearFilterPopup");
        }

        using var popUp = ImUi.Popup("FacewearFilterPopup");
        if (!popUp) return;

        ImGui.Text("Filter Facewear");
        ImGui.Separator();
        if (ImGui.Checkbox("Show only facewear all peers have in common", ref _filterCommonItems)) {
            Search();
        }
    }

    public void DrawFacewearGird() {
        float iconSize = Config.ActionIconSize * ImGuiHelpers.GlobalScale;

        if (ImGui.BeginTable("##FacewearTable", 1, ImGuiTableFlags.Resizable)) {
            ImGui.TableSetupColumn("Icons", ImGuiTableColumnFlags.WidthStretch);

            ImGui.TableNextRow();
            ImGui.TableNextColumn();

            ImGui.TableNextColumn();
            using (var child = ImRaii.Child("Search##FacewearIconList")) {
                if (child) {
                    var columns = (int)((ImGui.GetContentRegionAvail().X - ImGui.GetStyle().WindowPadding.X) / (iconSize + ImGui.GetStyle().ItemSpacing.X));
                    DrawIconGrid(iconSize, columns);
                }
            }

            ImGui.EndTable();
        }
    }

    private void DrawIconGrid(float iconSize, int columns) {
        var lineHeight = iconSize + ImGui.GetStyle().ItemSpacing.Y;

        if (ListSearchedIndexes.Count == 0 && UnlockedActions.Count > 0)
            Search();

        var itemsToDraw = ListSearchedIndexes
            .Where(i => i >= 0 && i < UnlockedActions.Count)
            .Select(i => UnlockedActions[i])
            .ToList();

        ImGuiClip.ClippedDraw(itemsToDraw, (ExecutableAction facewear) => {
            DalamudApi.TextureProvider.DrawIcon(facewear.IconId, new Vector2(iconSize));
            ImUi.ToolTip($"""
            {facewear.ActionName} ({facewear.ActionId})
            Icon: {facewear.IconId}

            Command:
            {facewear.TextCommand}{IpcProvider.MissingOnPeersText(UnlockCategory.FaceWear, facewear.ActionId)}
            """);
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) {
                ImGui.SetClipboardText(facewear.TextCommand);
                DalamudApi.ShowNotification(Language.ClipboardCopyMessage, NotificationType.Info, 5000);
            } else if (ImGui.IsItemClicked(ImGuiMouseButton.Left)) {
                IpcProvider.ExecuteTextCommand(facewear.TextCommand);
            }
        }, columns, lineHeight);
    }
}
