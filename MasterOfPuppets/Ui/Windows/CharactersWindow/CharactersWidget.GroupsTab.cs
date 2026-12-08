using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

internal partial class CharactersWidget {
    private void DrawCidsGroupsTab() {
        using var tabItem = ImRaii.TabItem($"Groups###CidsGroupsTab");
        if (!tabItem) return;
        DrawCidsGroupsSplitView();
    }

    private void DrawCidsGroupsSplitView() {
        var groups = _config.CidsGroups;

        float splitterW = 6f * ImGuiHelpers.GlobalScale;
        float minLeftW = 250f * ImGuiHelpers.GlobalScale;

        if (_groupLeftPanelWidth <= 0f) _groupLeftPanelWidth = 180f * ImGuiHelpers.GlobalScale;

        var avail = ImGui.GetContentRegionAvail();
        float spacing = ImGui.GetStyle().ItemSpacing.X;
        float maxLeftW = MathF.Max(avail.X - splitterW - 200f * ImGuiHelpers.GlobalScale - spacing * 2, minLeftW);
        _groupLeftPanelWidth = Math.Clamp(_groupLeftPanelWidth, minLeftW, maxLeftW);
        float h = avail.Y;

        // Left panel
        ImGui.BeginChild("##GroupsList", new Vector2(_groupLeftPanelWidth, h), true);
        DrawGroupsLeftPanel(groups);
        ImGui.EndChild();
        ImGui.SameLine();

        // Splitter
        using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, Vector2.Zero)) {
            ImGui.InvisibleButton("##grpsplit", new Vector2(splitterW, h));
            if (ImGui.IsItemHovered()) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);
            if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) {
                _groupLeftPanelWidth += ImGui.GetIO().MouseDelta.X;
                _groupLeftPanelWidth = Math.Clamp(_groupLeftPanelWidth, minLeftW, maxLeftW);
            }
        }
        ImGui.SameLine();

        // Right panel
        using (var right = ImRaii.Child("##GroupContent", new Vector2(-1, -1), false)) {
            if (!right) return;
            if (!IsValidGroup()) {
                ImGui.TextDisabled("Select a group");
                return;
            }
            DrawGroupContentPanel(groups[_selectedCidGroupIndex]);
        }
    }

    private void DrawGroupsLeftPanel(List<CidGroup> groups) {
        using (ImRaii.Group()) {
            // + button
            if (ImUi.IconButtonStyled(FontAwesomeIcon.Plus, ImUiTone.Primary, "##grpadd", "New group"))
                ImGui.OpenPopup("##grpnew");

            using (ImRaii.PushColor(ImGuiCol.Border, Style.Components.TooltipBorderColor)) {
                using (ImRaii.PushStyle(ImGuiStyleVar.PopupBorderSize, 1)) {
                    if (ImGui.BeginPopup("##grpnew")) {
                        ImGui.Text("Name:");
                        ImGui.SameLine();
                        ImGui.SetNextItemWidth(180);
                        bool enter = ImGui.InputText("##grpnewname", ref _newGroupName, 64, ImGuiInputTextFlags.EnterReturnsTrue);
                        bool duplicate = !string.IsNullOrWhiteSpace(_newGroupName) &&
                            groups.Any(g => g.Name.Equals(_newGroupName.Trim(), StringComparison.OrdinalIgnoreCase));
                        if (duplicate) {
                            ImGui.SameLine();
                            ImGui.TextColored(Style.Colors.Yellow, "already exists");
                        }
                        if ((enter || ImGui.Button("Create")) && !string.IsNullOrWhiteSpace(_newGroupName) && !duplicate) {
                            groups.Add(new CidGroup { Name = _newGroupName.Trim(), Cids = new() });
                            _selectedCidGroupIndex = groups.Count - 1;
                            _newGroupName = string.Empty;
                            _configSync.Save();
                            ImGui.CloseCurrentPopup();
                        }
                        ImGui.EndPopup();
                    }
                }
            }

            ImGui.SameLine();
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##grpsrch", "Search...", ref _groupSearchFilter, 64);
            ImGui.Separator();
        }

        float btnW = ImGui.GetFrameHeight();
        float spc = ImGui.GetStyle().ItemSpacing.X + 3 * ImGuiHelpers.GlobalScale;
        float actColW = btnW * 2 + spc;
        float listH = ImGui.GetContentRegionAvail().Y;

        if (!ImGui.BeginTable("##grptbl", 3,
            ImGuiTableFlags.RowBg | ImGuiTableFlags.NoSavedSettings |
            ImGuiTableFlags.ScrollY | ImGuiTableFlags.BordersInnerV,
            new Vector2(-1, listH)))
            return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed, 24f * ImGuiHelpers.GlobalScale);
        ImGui.TableSetupColumn("Group", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("##acts", ImGuiTableColumnFlags.WidthFixed, actColW);
        ImGui.TableHeadersRow();

        int moveFrom = -1, moveTo = -1;

        for (int i = 0; i < groups.Count; i++) {
            var g = groups[i];
            if (!string.IsNullOrEmpty(_groupSearchFilter) &&
                !g.Name.Contains(_groupSearchFilter, StringComparison.OrdinalIgnoreCase))
                continue;

            ImGui.PushID(i);
            ImGui.TableNextRow();

            // Col 0: row number
            ImGui.TableNextColumn();
            ImGui.TextDisabled($"{i + 1}");

            // Col 1: name (rename input or selectable with D&D + context menu)
            ImGui.TableNextColumn();
            if (_groupRenamingIdx == i) {
                if (_groupRenamingFocusPending) {
                    ImGui.SetKeyboardFocusHere();
                    _groupRenamingFocusPending = false;
                }
                ImGui.SetNextItemWidth(-1);
                if (ImGui.InputText("##grprenin", ref _groupRenameBuffer, 64,
                    ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll))
                    CommitGroupRename(i);
                if (ImGui.IsItemDeactivated() && _groupRenamingIdx == i)
                    CommitGroupRename(i);
            } else {
                using (ThemeManager.PushSelectionColors(i == _selectedCidGroupIndex)) {
                    bool clicked = ImGui.Selectable(
                        g.Name.Length > 0 ? g.Name : "(unnamed)",
                        i == _selectedCidGroupIndex);
                    if (clicked && _selectedCidGroupIndex != i)
                        _selectedCidGroupIndex = i;
                }

                // Drag source
                if (ImGui.BeginDragDropSource()) {
                    unsafe {
                        ImGui.SetDragDropPayload("DND_CIDGROUP",
                            new ReadOnlySpan<byte>(&i, sizeof(int)), ImGuiCond.None);
                    }
                    ImGui.Text(g.Name.Length > 0 ? g.Name : "(unnamed)");
                    ImGui.EndDragDropSource();
                }
                ImUi.ToolTip("Drag to reorder");

                // Drop target
                using (ImRaii.PushColor(ImGuiCol.DragDropTarget, Style.Components.DragDropTarget)) {
                    if (ImGui.BeginDragDropTarget()) {
                        var payload = ImGui.AcceptDragDropPayload("DND_CIDGROUP");
                        bool dropping = false;
                        unsafe { dropping = !payload.IsNull; }
                        if (dropping && payload.IsDelivery()) {
                            unsafe { moveFrom = *(int*)payload.Data; moveTo = i; }
                        }
                        ImGui.EndDragDropTarget();
                    }
                }

                // Context menu
                using (ImRaii.PushColor(ImGuiCol.Border, Style.Components.TooltipBorderColor)) {
                    using (ImRaii.PushStyle(ImGuiStyleVar.PopupBorderSize, 1)) {
                        if (ImGui.BeginPopupContextItem($"##grpcm{i}")) {
                            if (ImGui.MenuItem("Clone")) {
                                var clone = new CidGroup { Name = MakeUniqueGroupName(g.Name), Cids = new(g.Cids) };
                                groups.Insert(i + 1, clone);
                                _configSync.Save();
                            }
                            ImGui.EndPopup();
                        }
                    }
                }
            }

            // Col 2: actions
            ImGui.TableNextColumn();
            if (ImUi.IconButtonStyled(FontAwesomeIcon.Trash, ImUiTone.Danger, $"##grpdel{i}", Language.CtrlGuardProceedInstructionTooltip)
                && ImGui.GetIO().KeyCtrl) {
                DeleteGroupAt(i);
                ImGui.PopID();
                break;
            }

            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Pen, $"##grprnm{i}", "Rename")) {
                _groupRenamingIdx = i;
                _groupRenameBuffer = g.Name;
                _groupRenamingFocusPending = true;
            }

            ImGui.PopID();
        }

        // Apply reorder after full render pass
        if (moveFrom >= 0 && moveTo >= 0 && moveFrom != moveTo) {
            var moved = groups[moveFrom];
            groups.RemoveAt(moveFrom);
            groups.Insert(moveTo, moved);
            if (_selectedCidGroupIndex == moveFrom) _selectedCidGroupIndex = moveTo;
            else if (_selectedCidGroupIndex > moveFrom && _selectedCidGroupIndex <= moveTo) _selectedCidGroupIndex--;
            else if (_selectedCidGroupIndex < moveFrom && _selectedCidGroupIndex >= moveTo) _selectedCidGroupIndex++;
            _configSync.Save();
        }

        ImGui.EndTable();
    }

    private void DrawGroupContentPanel(CidGroup cidGroup) {
        // sync edit buffer when selection changes
        if (_editGroupNameLastIndex != _selectedCidGroupIndex) {
            _editGroupName = cidGroup.Name;
            _editGroupNameLastIndex = _selectedCidGroupIndex;
        }

        ImGui.Spacing();

        DrawGroupMembersTable(cidGroup);
    }

    /// <summary>
    /// One table of every character, checked when it is in the group, with its position in the group. Rows keep the
    /// character list order, so checking does not move them; "Members first" shows the members on top in the group's
    /// order, where they can be dragged to reorder. Checking adds a character to the end of the group, unchecking
    /// removes it.
    /// The checkbox in the header checks or unchecks every shown character. The filter hides rows; reordering works on
    /// the shown members.
    /// </summary>
    private void DrawGroupMembersTable(CidGroup cidGroup) {
        var scale = ImGuiHelpers.GlobalScale;

        ImGui.SetNextItemWidth(MathF.Min(240 * scale, ImGui.GetContentRegionAvail().X));
        ImGui.InputTextWithHint("##GroupMembersFilter", "Filter characters", ref _groupMembersFilter, 64);
        ImGui.SameLine();
        ImGui.Checkbox("Members first##GroupMembersFirst", ref _groupMembersFirst);
        ImUi.ToolTip("Show the group's members on top, in the group's order. Drag them to change the order");
        ImGui.Spacing();

        var filter = _groupMembersFilter.Trim();
        bool Shown(string name) => filter.Length == 0 || name.Contains(filter, StringComparison.OrdinalIgnoreCase);

        var rows = new List<(ulong Cid, string Name, int Position)>();
        if (_groupMembersFirst) {
            // members in group order (unknown CIDs included, so they can be removed), then everyone else
            for (var i = 0; i < cidGroup.Cids.Count; i++) {
                var cid = cidGroup.Cids[i];
                var name = _config.Characters.FirstOrDefault(c => c.Cid == cid)?.Name ?? $"Unknown ({cid})";
                if (Shown(name)) rows.Add((cid, name, i));
            }
            foreach (var character in _config.Characters) {
                if (!cidGroup.Cids.Contains(character.Cid) && Shown(character.Name))
                    rows.Add((character.Cid, character.Name, -1));
            }
        } else {
            // character list order, so rows stay put when checked; unknown CIDs at the end
            foreach (var character in _config.Characters) {
                if (Shown(character.Name))
                    rows.Add((character.Cid, character.Name, cidGroup.Cids.IndexOf(character.Cid)));
            }
            for (var i = 0; i < cidGroup.Cids.Count; i++) {
                var cid = cidGroup.Cids[i];
                var name = $"Unknown ({cid})";
                if (_config.Characters.All(c => c.Cid != cid) && Shown(name)) rows.Add((cid, name, i));
            }
        }

        if (rows.Count == 0) {
            ImUi.TextMuted(filter.Length > 0 ? "No match" : "No character yet");
            return;
        }

        if (!ImGui.BeginTable($"##GroupMembersTable_{_selectedCidGroupIndex}", 3,
            ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX | ImGuiTableFlags.ScrollY |
            ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.BordersInnerV))
            return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("##in", ImGuiTableColumnFlags.WidthFixed, ImGui.GetFrameHeight());
        ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed, 28 * scale);
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch);

        // header row with a checkbox that checks every shown character, or unchecks them when they all are
        var shownMembers = rows.Count(r => r.Position >= 0);
        bool? checkAll = null;
        ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
        ImGui.TableNextColumn();
        var allOn = shownMembers == rows.Count;
        if (ImGui.Checkbox("##GroupMembersAll", ref allOn))
            checkAll = allOn;
        ImUi.ToolTip(allOn ? "Uncheck all shown characters" : "Check all shown characters");
        ImGui.TableNextColumn();
        ImGui.TableHeader("#");
        ImGui.TableNextColumn();
        ImGui.TableHeader($"Name ({shownMembers}/{rows.Count})");

        ulong? toggleCid = null;
        int moveFrom = -1, moveTo = -1;

        foreach (var (cid, name, position) in rows) {
            var isMember = position >= 0;
            ImGui.PushID(cid.ToString());
            ImGui.TableNextRow();

            // col 0: in the group
            ImGui.TableNextColumn();
            var on = isMember;
            if (ImGui.Checkbox("##in", ref on))
                toggleCid = cid;

            // col 1: position in the group
            ImGui.TableNextColumn();
            if (isMember) ImGui.Text($"{position + 1:00}");

            // col 2: name; with "Members first", members can be dragged to reorder
            ImGui.TableNextColumn();
            if (!isMember) {
                ImUi.TextMuted(name);
            } else if (!_groupMembersFirst) {
                ImGui.Text(name);
            } else {
                ImGui.Selectable($"{name}##cgsel");
                ImUi.ToolTip("Drag to reorder");

                if (ImGui.BeginDragDropSource()) {
                    unsafe {
                        var from = position;
                        ImGui.SetDragDropPayload("DND_CIDGROUP_CHARS", new ReadOnlySpan<byte>(&from, sizeof(int)), ImGuiCond.None);
                    }
                    ImGui.Text($"({position + 1}) {name}");
                    ImGui.EndDragDropSource();
                }

                using (ImRaii.PushColor(ImGuiCol.DragDropTarget, Style.Components.DragDropTarget)) {
                    if (ImGui.BeginDragDropTarget()) {
                        var payload = ImGui.AcceptDragDropPayload("DND_CIDGROUP_CHARS");
                        bool isDropping;
                        unsafe { isDropping = !payload.IsNull; }
                        if (isDropping && payload.IsDelivery()) {
                            unsafe { moveFrom = *(int*)payload.Data; }
                            moveTo = position;
                        }
                        ImGui.EndDragDropTarget();
                    }
                }
            }

            ImGui.PopID();
        }

        ImGui.EndTable();

        // deferred changes, so the list is not modified mid-loop
        if (checkAll is { } check) {
            foreach (var row in rows) {
                if (check && row.Position < 0) cidGroup.Cids.Add(row.Cid);
                else if (!check && row.Position >= 0) cidGroup.Cids.Remove(row.Cid);
            }
            _configSync.Save();
        } else if (toggleCid is { } toggled) {
            if (!cidGroup.Cids.Remove(toggled)) cidGroup.Cids.Add(toggled);
            _configSync.Save();
        } else if (moveFrom >= 0 && moveTo >= 0 && moveFrom != moveTo && moveFrom < cidGroup.Cids.Count) {
            var moved = cidGroup.Cids[moveFrom];
            cidGroup.Cids.RemoveAt(moveFrom);
            cidGroup.Cids.Insert(moveTo, moved);
            _configSync.Save();
        }
    }

    private void CommitGroupRename(int i) {
        if (_groupRenamingIdx != i) return;
        var groups = _config.CidsGroups;
        var trimmed = _groupRenameBuffer.Trim();
        if (!string.IsNullOrEmpty(trimmed) && trimmed != groups[i].Name)
            ApplyGroupRename(groups[i], trimmed);
        _groupRenamingIdx = -1;
    }

    private void DeleteGroupAt(int i) {
        var groups = _config.CidsGroups;
        var deletedName = groups[i].Name;

        groups.RemoveAt(i);

        // remove references from macros
        foreach (var macro in _config.Macros)
            foreach (var command in macro.Commands)
                command.GroupIds.RemoveAll(n => n == deletedName);

        // remove references from formations
        foreach (var formation in _config.Formations)
            foreach (var point in formation.Points)
                point.GroupIds.RemoveAll(n => n.Equals(deletedName, StringComparison.OrdinalIgnoreCase));

        // remove references from window layouts
        foreach (var windowLayout in _config.WindowLayouts)
            foreach (var slot in windowLayout.Slots)
                slot.GroupIds.RemoveAll(n => n.Equals(deletedName, StringComparison.OrdinalIgnoreCase));

        // adjust selection index
        if (_selectedCidGroupIndex == i)
            _selectedCidGroupIndex = groups.Count > 0 ? Math.Min(i, groups.Count - 1) : 0;
        else if (_selectedCidGroupIndex > i)
            _selectedCidGroupIndex--;

        // adjust rename index
        if (_groupRenamingIdx == i) _groupRenamingIdx = -1;
        else if (_groupRenamingIdx > i) _groupRenamingIdx--;

        _configSync.Save();
    }

    private string MakeUniqueGroupName(string baseName) {
        var groups = _config.CidsGroups;
        if (!groups.Any(g => g.Name == baseName)) return baseName;
        int n = 2;
        while (groups.Any(g => g.Name == $"{baseName} ({n})")) n++;
        return $"{baseName} ({n})";
    }

    private void ApplyGroupRename(CidGroup group, string newName) {
        newName = newName.Trim();

        if (string.IsNullOrEmpty(newName) || newName == group.Name) {
            _editGroupName = group.Name;
            return;
        }

        var nameExists = _config.CidsGroups.Any(g => g != group && g.Name.Equals(newName, StringComparison.OrdinalIgnoreCase));
        if (nameExists) {
            DalamudApi.ShowNotification($"A group named \"{newName}\" already exists", NotificationType.Warning, 3000);
            _editGroupName = group.Name;
            return;
        }

        var oldName = group.Name;
        group.Name = newName;
        _editGroupName = newName;

        _macroManager.RenameMacrosGroupIds(oldName, newName);
        RenameFromationsGroupIds(oldName, newName);
        RenameWindowsLayoutGroupIds(oldName, newName);

        _configSync.Save();
    }

    public void RenameFromationsGroupIds(string oldName, string newName) {
        foreach (var formation in _config.Formations) {
            foreach (var formationPoint in formation.Points) {
                for (int i = 0; i < formationPoint.GroupIds.Count; i++)
                    if (formationPoint.GroupIds[i].Equals(oldName, StringComparison.OrdinalIgnoreCase))
                        formationPoint.GroupIds[i] = newName;
            }
        }
    }

    public void RenameWindowsLayoutGroupIds(string oldName, string newName) {
        foreach (var windowLayout in _config.WindowLayouts) {
            foreach (var windowLayoutSlotslot in windowLayout.Slots) {
                for (int i = 0; i < windowLayoutSlotslot.GroupIds.Count; i++)
                    if (windowLayoutSlotslot.GroupIds[i].Equals(oldName, StringComparison.OrdinalIgnoreCase))
                        windowLayoutSlotslot.GroupIds[i] = newName;
            }
        }
    }
}
