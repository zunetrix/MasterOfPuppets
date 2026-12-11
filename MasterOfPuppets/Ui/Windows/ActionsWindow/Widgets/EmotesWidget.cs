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

internal sealed class EmotesWidget : Widget {
    public override string? Subtitle => "Click an icon to broadcast it, right-click to copy the command";

    private readonly List<ExecutableAction> UnlockedActions = new();
    private string _searchString = string.Empty;
    private readonly List<int> ListSearchedIndexes = new();
    private bool _showGeneralEmotes = true;
    private bool _showExpressionsEmotes = true;
    private bool _showInternalEmotes = true;
    private bool _filterCommonItems = false;
    private int _seenUnlockVersion;

    private IpcProvider IpcProvider { get; }
    private Configuration Config { get; }
    private ConfigSync ConfigSync { get; }

    public EmotesWidget(IpcProvider ipcProvider, Configuration config, ConfigSync configSync) {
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

        ImGui.BeginChild("##EmotesListScrollableContent", new Vector2(-1, 0), false, ImGuiWindowFlags.NoScrollbar);
        DrawEmoteGird();
        ImGui.EndChild();
    }

    private void ReloadData() {
        UnlockedActions.Clear();
        UnlockedActions.AddRange(EmoteHelper.GetAllowedItems());
    }

    private void Search() {
        ListSearchedIndexes.Clear();

        ListSearchedIndexes.AddRange(
            UnlockedActions
                .Select((item, index) => new { item, index })
                .Where(x => {
                    var cat = x.item.Category;

                    bool isExpressions = string.Equals(cat, "Expressions", StringComparison.OrdinalIgnoreCase);
                    bool isInternalEmote = string.Equals(cat, "InternalEmote", StringComparison.OrdinalIgnoreCase);
                    bool isGeneral = !isExpressions && !isInternalEmote;

                    bool categoryAllowed =
                        (isGeneral && _showGeneralEmotes) ||
                        (isExpressions && _showExpressionsEmotes) ||
                        (isInternalEmote && _showInternalEmotes);

                    // search only on enabled categories
                    if (!categoryAllowed)
                        return false;

                    // Filter to emotes all peers have in common (using new global unlocked state).
                    // Internal emotes are hardcoded and always available on every client - skip them.
                    if (_filterCommonItems && !isInternalEmote) {
                        var common = IpcProvider.CommonEmotes;
                        if (common.Count > 0 && !common.Contains(x.item.ActionId))
                            return false;
                    }

                    if (!string.IsNullOrEmpty(_searchString)) {
                        return x.item.ActionName.Contains(_searchString, StringComparison.OrdinalIgnoreCase);
                    }
                    return true;
                })
                .Select(x => x.index)
        );
    }

    private void DrawHeader() {
        if (ImUi.IconButton(FontAwesomeIcon.Sync, $"##EmotesReloadDataBtn", "Reload")) {
            ReloadData();
        }

        ImGui.SameLine();
        if (ImUi.IconButtonStyled(
            FontAwesomeIcon.SatelliteDish,
            IpcProvider.UnlockedStateInSync ? ImUiTone.Success : ImUiTone.Danger,
            "##EmotesSyncPeersBtn",
            "Sync unlocked data with the peers: every client reads its unlocks again (emotes, facewear, fashion, items, minions, mounts).\nRed: some online peer's data is missing or out of date. Changes are fetched automatically.")) {
            IpcProvider.RequestUnlockedState();
        }

        ImGui.SameLine();
        DrawFilterButton();

        ImGui.SameLine();
        ImGui.SetNextItemWidth(400 * ImGuiHelpers.GlobalScale);
        if (ImGui.InputTextWithHint("##EmoteSearchInput", Language.SearchInputLabel, ref _searchString, 255, ImGuiInputTextFlags.AutoSelectAll)) {
            Search();
        }

        ImGui.SameLine();
        ImGui.Text("Size:");
        ImGui.SameLine();
        int emoteIconSize = (int)Config.ActionIconSize;
        ImGui.SetNextItemWidth(70 * ImGuiHelpers.GlobalScale);
        if (ImGui.DragInt("##EmoteIconSize", ref emoteIconSize, 1, 20, 150)) {
            Config.ActionIconSize = Math.Clamp(emoteIconSize, 20, 150);
            ConfigSync.Save();
        }
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) {
            Config.ActionIconSize = 48;
            ConfigSync.Save();
        }
        ImUi.ToolTip("Icon size (drag or double-click to type)");

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
    }

    private void DrawFilterButton() {
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Filter, "##btnShowEmotesFilter", "Filter")) {
            ImGui.OpenPopup("EmotesFilterPopup");
        }

        using var popUp = ImUi.Popup("EmotesFilterPopup");
        if (!popUp) return;

        ImGui.Text("Filter Emotes");
        ImGui.Separator();

        if (ImGui.Checkbox("Show General Emotes", ref _showGeneralEmotes)) {
            Search();
        }
        if (ImGui.Checkbox("Show Expressions Emotes", ref _showExpressionsEmotes)) {
            Search();
        }
        if (ImGui.Checkbox("Show Internal Emotes (sleep/sit anywhere etc)", ref _showInternalEmotes)) {
            Search();
        }

        ImGui.Separator();
        if (ImGui.Checkbox("Show only emotes all peers have in common", ref _filterCommonItems)) {
            Search();
        }
    }

    public void DrawEmoteGird() {
        float iconSize = Config.ActionIconSize * ImGuiHelpers.GlobalScale;

        if (ImGui.BeginTable("##EmoteTable", 1, ImGuiTableFlags.Resizable)) {
            ImGui.TableSetupColumn("Icons", ImGuiTableColumnFlags.WidthStretch);

            ImGui.TableNextRow();
            ImGui.TableNextColumn();

            ImGui.TableNextColumn();
            using (var child = ImRaii.Child("Search##EmoteIconList")) {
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

        if (ListSearchedIndexes.Count == 0)
            Search();

        var itemsToDraw = ListSearchedIndexes
        .Select(i => UnlockedActions[i])
        .ToList();

        ImGuiClip.ClippedDraw(itemsToDraw, (ExecutableAction emote) => {
            var tintColor = emote.Category == "InternalEmote" ? Style.Colors.Cyan : Vector4.One;
            DalamudApi.TextureProvider.DrawIcon(emote.IconId, new Vector2(iconSize), tintCol: tintColor);
            ImUi.ToolTip($"""
            {emote.ActionName} ({emote.ActionId})
            Icon: {emote.IconId}

            Command:
            {emote.TextCommand}{IpcProvider.MissingOnPeersText(UnlockCategory.Emotes, emote.ActionId)}
            """);
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) {
                ImGui.SetClipboardText(emote.TextCommand);
                DalamudApi.ShowNotification(Language.ClipboardCopyMessage, NotificationType.Info, 5000);
            } else if (ImGui.IsItemClicked(ImGuiMouseButton.Left)) {
                IpcProvider.ExecuteTextCommand(emote.TextCommand);
            }
        }, columns, lineHeight);
    }
}
