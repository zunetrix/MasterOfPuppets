using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Extensions.Dalamud;
using MasterOfPuppets.Resources;
namespace MasterOfPuppets;

internal partial class CharactersWidget {
    private void DrawCharactersTab() {
        using var tabItem = ImRaii.TabItem($"Characters###CharactersTab");
        if (!tabItem) return;
        using (ImRaii.Group()) {
            DrawCharactersHeader();
        }

        using var scroll = ImRaii.Child("##CharactersScrollArea", new Vector2(-1, -1), false);
        if (scroll) DrawCharactersTable();
    }

    private void DrawCharactersHeader() {
        var availablePartyMembers = GetAvailablePartyMembers();

        // row 1: search filter + reset copied
        float resetBtnWidth = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.X;
        ImGui.SetNextItemWidth(-resetBtnWidth);
        ImGui.InputTextWithHint("##CharSearchFilter", "Search...", ref _charSearchFilter, 128);
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Undo, "##ResetCopiedCidsBtn", "Reset Copied"))
            ResetCopiedCids();

        // row 2: add party member combo + add target button + help marker
        ImGui.Text("Add From Party:");
        float targetBtnWidth = ImUi.GetIconButtonWidth(FontAwesomeIcon.Crosshairs) + ImGui.GetStyle().ItemSpacing.X;
        using (ImRaii.Disabled(availablePartyMembers.Count == 0)) {
            float helpBtnWidth = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.X;
            ImGui.SetNextItemWidth(-helpBtnWidth - targetBtnWidth);
            var partyNames = availablePartyMembers.Select(pm => pm.Name).ToList();
            if (ImUi.SearchCombo("##PartyMemberSelectList", partyNames, ref _addCharSelected, "Select a party member...")) {
                var found = availablePartyMembers.FirstOrDefault(pm => pm.Name == _addCharSelected);
                if (found != null) {
                    _config.AddCharacter(found);
                    _configSync.Save();
                    _addCharSelected = string.Empty;
                }
            }
        }

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Crosshairs, "##AddFromTargetBtn", "Add the targeted player"))
            AddTargetedCharacter();

        ImGui.SameLine();
        ImUi.HelpMarker(
        """
        Added characters are used for assigning macro actions; once they're in the list, they don't need to be in the party to be used in macros
        """);

        ImGui.Spacing();
        ImGui.Separator();
        ImGuiHelpers.ScaledDummy(0, 5);
    }

    private void AddTargetedCharacter() {
        if (GameTargetManager.GetTargetPlayerInfo() is not { } target) {
            DalamudApi.ShowNotification("Target a player first", NotificationType.Warning, 4000);
            return;
        }
        if (_config.Characters.Any(c => c.Cid == target.Cid)) {
            DalamudApi.ShowNotification($"{target.FullName} is already in the list", NotificationType.Info, 4000);
            return;
        }

        _config.AddCharacter(new Character { Cid = target.Cid, Name = target.FullName });
        _configSync.Save();
        DalamudApi.ShowNotification($"{target.FullName} added", NotificationType.Success, 4000);
    }

    private List<Character> GetAvailablePartyMembers() {
        var usedCids = _config.Characters
            .Select(c => c.Cid)
            .ToHashSet();

        return DalamudApi.PartyList
            .Select(pm => pm.GetPartyMemberData())
            .Where(pm => !usedCids.Contains(pm.Cid))
            .Select(pm => new Character { Cid = pm.Cid, Name = $"{pm.Name}@{pm.World}" })
            .ToList();
    }

    private void DrawCharactersTable() {
        var allCharacters = _config.Characters.ToList();
        var filteredIndices = Enumerable.Range(0, allCharacters.Count)
            .Where(i => string.IsNullOrEmpty(_charSearchFilter) ||
                        allCharacters[i].Name.Contains(_charSearchFilter, StringComparison.OrdinalIgnoreCase))
            .ToList();

        float actionsColWidth = ImGui.GetFrameHeight() * 2 + ImGui.GetStyle().ItemSpacing.X;
        // checkbox columns fit their header text (min = checkbox size); checkboxes are centered in the cell
        static float CheckColWidth(string header) => Math.Max(ImGui.GetFrameHeight(), ImGui.CalcTextSize(header).X);

        if (!ImGui.BeginTable("##CharactersTable", 8,
            ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX |
            ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.BordersInnerV))
            return;

        ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed, 28 * ImGuiHelpers.GlobalScale);
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Login", ImGuiTableColumnFlags.WidthFixed, CheckColWidth("Login"));
        ImGui.TableSetupColumn("Broadcast", ImGuiTableColumnFlags.WidthFixed, CheckColWidth("Broadcast"));
        ImGui.TableSetupColumn("Party", ImGuiTableColumnFlags.WidthFixed, CheckColWidth("Party"));
        ImGui.TableSetupColumn("Teleport", ImGuiTableColumnFlags.WidthFixed, CheckColWidth("Teleport"));
        ImGui.TableSetupColumn("Overlay", ImGuiTableColumnFlags.WidthFixed, CheckColWidth("Overlay"));
        ImGui.TableSetupColumn("Actions", ImGuiTableColumnFlags.WidthFixed, actionsColWidth);
        ImGui.TableHeadersRow();

        DrawToggleAllRow(filteredIndices.Select(i => allCharacters[i]).ToList());

        for (int fi = 0; fi < filteredIndices.Count; fi++) {
            int i = filteredIndices[fi];
            ImGui.PushID(i);
            ImGui.TableNextRow();

            // col 0: index
            ImGui.TableNextColumn();
            ImGui.Text($"{i + 1:00}");

            // col 1: name + drag-drop
            ImGui.TableNextColumn();
            ImGui.Selectable($"{allCharacters[i].Name}");
            ImUi.ToolTip("Drag to reorder");

            if (ImGui.BeginDragDropSource()) {
                unsafe {
                    ImGui.SetDragDropPayload("DND_CHARACTER_LIST", new ReadOnlySpan<byte>(&i, sizeof(int)), ImGuiCond.None);
                    ImGui.Button($"({i + 1}) {allCharacters[i].Name}");
                }
                ImGui.EndDragDropSource();
            }

            using (ImRaii.PushColor(ImGuiCol.DragDropTarget, Style.Components.DragDropTarget)) {
                if (ImGui.BeginDragDropTarget()) {
                    var dragDropPayload = ImGui.AcceptDragDropPayload("DND_CHARACTER_LIST");
                    bool isDropping = false;
                    unsafe { isDropping = !dragDropPayload.IsNull; }
                    if (isDropping && dragDropPayload.IsDelivery()) {
                        unsafe {
                            int originalIndex = *(int*)dragDropPayload.Data;
                            int offset = i - originalIndex;
                            if (offset != 0 && originalIndex + offset >= 0) {
                                _config.MoveCharacterToIndex(originalIndex, originalIndex + offset);
                                _configSync.Save();
                            }
                        }
                    }
                    ImGui.EndDragDropTarget();
                }
            }

            // col 2: auto-login toggle
            ImGui.TableNextColumn();
            bool loginEnabled = allCharacters[i].AutoLoginEnabled;
            CenterCheckboxInCell();
            if (ImGui.Checkbox($"##Login_{allCharacters[i].Cid}", ref loginEnabled)) {
                allCharacters[i].AutoLoginEnabled = loginEnabled;
                _configSync.Save();
                OnAutoLoginChanged(loginEnabled);
            }
            ImUi.ToolTip("Use this character for title-screen auto-login.");

            // col 3: keyboard broadcast toggle
            ImGui.TableNextColumn();
            bool kbEnabled = allCharacters[i].KeyboardBroadcastEnabled;
            CenterCheckboxInCell();
            if (ImGui.Checkbox($"##KB_{allCharacters[i].Cid}", ref kbEnabled)) {
                allCharacters[i].KeyboardBroadcastEnabled = kbEnabled;
                _configSync.Save();
            }
            ImUi.ToolTip("Allow this character to receive keyboard broadcast from the master client");

            // col 4: auto accept party invite toggle
            ImGui.TableNextColumn();
            bool partyEnabled = allCharacters[i].AutoAcceptPartyInvite;
            CenterCheckboxInCell();
            if (ImGui.Checkbox($"##Party_{allCharacters[i].Cid}", ref partyEnabled)) {
                allCharacters[i].AutoAcceptPartyInvite = partyEnabled;
                _configSync.Save();
            }
            ImUi.ToolTip("Allow this character to auto-accept party invites (requires global toggle in Settings)");

            // col 5: auto accept teleport toggle
            ImGui.TableNextColumn();
            bool tpEnabled = allCharacters[i].AutoAcceptTeleport;
            CenterCheckboxInCell();
            if (ImGui.Checkbox($"##TP_{allCharacters[i].Cid}", ref tpEnabled)) {
                allCharacters[i].AutoAcceptTeleport = tpEnabled;
                _configSync.Save();
            }
            ImUi.ToolTip("Allow this character to auto-accept teleport requests (requires global toggle in Settings)");

            // col 6: aetheryte overlay toggle
            ImGui.TableNextColumn();
            bool overlayEnabled = allCharacters[i].ShowTeleportOverlay;
            CenterCheckboxInCell();
            if (ImGui.Checkbox($"##Overlay_{allCharacters[i].Cid}", ref overlayEnabled)) {
                allCharacters[i].ShowTeleportOverlay = overlayEnabled;
                _configSync.Save();
            }
            ImUi.ToolTip("Show the aetheryte travel and housing overlays on this character (requires global toggles in Settings > Interface)");

            // col 7: action buttons (right-aligned by column sizing)
            ImGui.TableNextColumn();
            bool alreadyCopied = _copiedCids.Contains(allCharacters[i].Cid);
            var copyColor = alreadyCopied ? Style.Colors.Green : Style.Colors.White;
            if (ImUi.IconButton(FontAwesomeIcon.Copy, $"##CopyCharacterName_{allCharacters[i].Cid}", "Copy Name", copyColor)) {
                ImGui.SetClipboardText(allCharacters[i].Name);
                _copiedCids.Add(allCharacters[i].Cid);
                DalamudApi.ShowNotification(Language.ClipboardCopyMessage, NotificationType.Info, 5000);
            }
            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Trash, $"##RemoveCharacter_{allCharacters[i].Cid}", Language.CtrlGuardProceedInstructionTooltip)) {
                if (ImGui.GetIO().KeyCtrl) {
                    _config.RemoveCharacter(allCharacters[i].Cid);
                    _configSync.Save();
                }
            }

            ImGui.PopID();
        }

        ImGui.EndTable();
        ImGui.Spacing();
        ImGui.Spacing();
    }

    private void OnAutoLoginChanged(bool enabled) {
        if (enabled && !DalamudApi.ClientState.IsLoggedIn)
            _autoLoginManager.Start();
        else if (!AutoLoginPlanner.HasEnabledCandidates(_config.Characters))
            _autoLoginManager.Stop();
    }

    /// <summary>
    /// First row of the table: one checkbox per toggle column that turns the whole column on or off, for the rows
    /// the search shows. It is checked when every shown row is on.
    /// </summary>
    private void DrawToggleAllRow(List<Character> shown) {
        ImGui.TableNextRow();
        ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, ImGui.GetColorU32(ImGuiCol.TableHeaderBg, 0.5f));

        ImGui.TableNextColumn();
        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImUi.TextMuted(string.IsNullOrEmpty(_charSearchFilter) ? "All" : "All shown");

        if (DrawColumnToggle("Login", "auto-login", shown, c => c.AutoLoginEnabled, (c, v) => c.AutoLoginEnabled = v, out var login))
            OnAutoLoginChanged(login);
        DrawColumnToggle("KB", "keyboard broadcast", shown, c => c.KeyboardBroadcastEnabled, (c, v) => c.KeyboardBroadcastEnabled = v, out _);
        DrawColumnToggle("Party", "auto-accept party invites", shown, c => c.AutoAcceptPartyInvite, (c, v) => c.AutoAcceptPartyInvite = v, out _);
        DrawColumnToggle("TP", "auto-accept teleport", shown, c => c.AutoAcceptTeleport, (c, v) => c.AutoAcceptTeleport = v, out _);
        DrawColumnToggle("Overlay", "travel overlays", shown, c => c.ShowTeleportOverlay, (c, v) => c.ShowTeleportOverlay = v, out _);

        ImGui.TableNextColumn();
    }

    private bool DrawColumnToggle(string id, string what, List<Character> shown,
        Func<Character, bool> get, Action<Character, bool> set, out bool value) {
        ImGui.TableNextColumn();
        var on = shown.Count(get);
        value = shown.Count > 0 && on == shown.Count;

        CenterCheckboxInCell();
        bool changed;
        using (ImRaii.Disabled(shown.Count == 0))
            changed = ImGui.Checkbox($"##All_{id}", ref value);
        ImUi.ToolTip($"{on}/{shown.Count} on. {(value ? "Turn off" : "Turn on")} {what} for every {(string.IsNullOrEmpty(_charSearchFilter) ? "" : "shown ")}character");

        if (!changed) return false;
        foreach (var character in shown)
            set(character, value);
        _configSync.Save();
        return true;
    }

    private static void CenterCheckboxInCell() {
        var offset = (ImGui.GetContentRegionAvail().X - ImGui.GetFrameHeight()) * 0.5f;
        if (offset > 0) ImGui.SetCursorPosX(ImGui.GetCursorPosX() + offset);
    }

    private void ResetCopiedCids() {
        _copiedCids = new();
    }
}
