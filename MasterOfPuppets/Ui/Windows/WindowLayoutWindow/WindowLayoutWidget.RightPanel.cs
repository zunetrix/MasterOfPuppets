using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.WindowLayouts;

namespace MasterOfPuppets;

/// <summary>
/// Details panel: the selected slot (position, size, who it is for), the slot list, tools for the whole layout
/// (assign, shift, monitor) and the layout's problems.
/// </summary>
internal partial class WindowLayoutWidget {
    private string _fillGroup = string.Empty;
    private int _moveToMonitor;

    /// <summary>Collapsed details: slot numbers only, to select a slot while collapsed.</summary>
    private void DrawDetailsStrip() {
        EditorPanels.DetailsExpandButton("WindowLayoutDetails", PanelLayout, _configSync.Save);
        if (SelectedLayout is not { } layout) return;
        for (var i = 0; i < layout.Slots.Count; i++) {
            using (ThemeManager.PushSelectionColors(i == _selSlot)) {
                if (ImGui.Selectable($"{i + 1}##StripSlot_{i}", i == _selSlot))
                    _selSlot = i;
            }
            ImUi.ToolTip(SlotLabel(layout, i));
        }
    }

    private void DrawRightPanel() {
        EditorPanels.DetailsHeader("LAYOUT", PanelLayout, _configSync.Save);
        if (SelectedLayout is not { } layout) {
            ImUi.TextMuted("No layout selected");
            return;
        }

        using var scroll = ImRaii.Child("##WindowLayoutDetailsScroll", Vector2.Zero);
        if (!scroll) return;

        DrawSlotSection(layout);
        ImGui.Spacing();
        DrawSlotsSection(layout);
        ImGui.Spacing();
        DrawToolsSection(layout);
        ImGui.Spacing();
        DrawMonitorSection(layout);
        ImGui.Spacing();
        DrawChecksSection(layout);
    }

    #region Selected slot

    private void DrawSlotSection(WindowLayout layout) {
        var slot = SelectedSlot;
        if (!ImUi.Section(slot == null ? "Slot##wlslotsection" : $"Slot {_selSlot + 1}##wlslotsection"))
            return;
        if (slot == null) {
            ImUi.TextMuted("Select a slot on the canvas or in the list below.");
            return;
        }

        var labelWidth = ImGui.CalcTextSize("Height").X + ImGui.GetStyle().ItemSpacing.X * 2;
        var x = slot.X;
        if (SlotDrag("X", labelWidth, ref x, -20000, 20000, _monitors.FirstOrDefault()?.Work.X ?? 0)) slot.X = x;
        var y = slot.Y;
        if (SlotDrag("Y", labelWidth, ref y, -20000, 20000, _monitors.FirstOrDefault()?.Work.Y ?? 0)) slot.Y = y;
        var w = slot.Width;
        if (SlotDrag("Width", labelWidth, ref w, WindowLayoutGenerator.MinWidth, 20000, 1280)) slot.Width = w;
        var h = slot.Height;
        if (SlotDrag("Height", labelWidth, ref h, 8, 20000, 720)) slot.Height = h;

        var monitor = MonitorOf(slot);
        ImUi.TextMuted(monitor >= 0 ? $"On monitor {monitor + 1}" : "Outside every monitor");
        if (_lastCapture.Count > 0 && slot.GetEffectiveCids(_config.CidsGroups).FirstOrDefault(_lastCapture.ContainsKey) is var cid and not 0) {
            ImGui.SameLine();
            if (ImGui.SmallButton("Use its current position##wlslotcurrent")) {
                WindowLayoutTransforms.SetRect(slot, _lastCapture[cid]);
                _configSync.Save();
            }
            ImUi.ToolTip($"Where {CharacterName(cid)}'s window was at the last capture");
        }

        ImGui.Spacing();
        var (characters, groups) = TakenElsewhere(layout, _selSlot);
        if (_slotAssignment.Draw($"Slot{_selSlot}", slot.Cids, slot.GroupIds, _config.Characters, _config.CidsGroups, characters, groups,
                new AssignmentEditor.Texts("Nobody on this slot",
                    "Characters whose window goes here. More than one: the first one running takes it",
                    "Groups whose characters' windows go here")))
            _configSync.Save();
    }

    private bool SlotDrag(string label, float labelWidth, ref int value, int min, int max, int reset) {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);
        ImGui.SameLine(labelWidth);
        ImGui.SetNextItemWidth(-1);
        var changed = ImGui.DragInt($"##wlslot{label}", ref value, 1f, min, max, "%d px");
        if (ImGui.IsItemDeactivatedAfterEdit()) _configSync.Save();
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) {
            value = reset;
            changed = true;
            _configSync.Save();
        }
        ImUi.ToolTip("Drag or Ctrl+click to type. Right click to reset");
        return changed;
    }

    private (Dictionary<ulong, string> Characters, Dictionary<string, string> Groups) TakenElsewhere(WindowLayout layout, int slotIndex) {
        var characters = new Dictionary<ulong, string>();
        var groups = new Dictionary<string, string>();
        for (var i = 0; i < layout.Slots.Count; i++) {
            if (i == slotIndex) continue;
            foreach (var cid in layout.Slots[i].GetEffectiveCids(_config.CidsGroups))
                characters.TryAdd(cid, $"In slot {i + 1}");
            foreach (var name in layout.Slots[i].GroupIds)
                groups.TryAdd(name, $"In slot {i + 1}");
        }
        return (characters, groups);
    }

    #endregion

    #region Slot list

    private void DrawSlotsSection(WindowLayout layout) {
        if (!ImUi.Section("Slots##wlslotssection", layout.Slots.Count))
            return;
        if (layout.Slots.Count == 0) {
            ImUi.TextMuted("Add a slot, capture the windows or generate a pattern (toolbar).");
            return;
        }

        var height = Math.Min(layout.Slots.Count, 10) * ImGui.GetFrameHeightWithSpacing() + ImGui.GetStyle().WindowPadding.Y;
        int deleteIndex = -1, moveFrom = -1, moveTo = -1;
        if (ImGui.BeginTable("##wlslotlist", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.NoSavedSettings, new Vector2(-1, height))) {
            ImGui.TableSetupColumn("Slot", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("##del", ImGuiTableColumnFlags.WidthFixed, ImGui.GetFrameHeight());
            for (var i = 0; i < layout.Slots.Count; i++) {
                using var id = ImRaii.PushId(i);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                var slot = layout.Slots[i];
                using (ImRaii.PushColor(ImGuiCol.Text, ImUi.MutedTextColor, !SlotOnline(slot))) {
                    using (ThemeManager.PushSelectionColors(i == _selSlot)) {
                        if (ImGui.Selectable(SlotLabel(layout, i), i == _selSlot))
                            _selSlot = i;
                    }
                }
                ImUi.ToolTip($"{slot.X}, {slot.Y}{(SlotOnline(slot) ? string.Empty : "\nclient not running")}\nDrag to reorder");

                if (ImGui.BeginDragDropSource()) {
                    unsafe {
                        var index = i;
                        ImGui.SetDragDropPayload("DND_LAYOUT_WINDOW", new ReadOnlySpan<byte>(&index, sizeof(int)), ImGuiCond.None);
                    }
                    ImGui.Text($"#{i + 1}");
                    ImGui.EndDragDropSource();
                }
                using (ImRaii.PushColor(ImGuiCol.DragDropTarget, Style.Components.DragDropTarget)) {
                    if (ImGui.BeginDragDropTarget()) {
                        var payload = ImGui.AcceptDragDropPayload("DND_LAYOUT_WINDOW");
                        unsafe {
                            if (!payload.IsNull && payload.IsDelivery()) {
                                moveFrom = *(int*)payload.Data;
                                moveTo = i;
                            }
                        }
                        ImGui.EndDragDropTarget();
                    }
                }

                ImGui.TableNextColumn();
                if (ImUi.GuardIconButton(FontAwesomeIcon.Trash, "##wlslotdel", "Delete slot", ImUiTone.Danger))
                    deleteIndex = i;
            }
            ImGui.EndTable();
        }

        if (moveFrom >= 0 && moveFrom != moveTo) {
            var moved = layout.Slots[moveFrom];
            layout.Slots.RemoveAt(moveFrom);
            layout.Slots.Insert(moveTo, moved);
            if (_selSlot == moveFrom) _selSlot = moveTo;
            _configSync.Save();
        }
        if (deleteIndex >= 0) {
            layout.Slots.RemoveAt(deleteIndex);
            _selSlot = Math.Min(_selSlot, layout.Slots.Count - 1);
            _configSync.Save();
        }

        if (ImUi.GuardButton("Clear all##wlclearslots", "Delete every slot (Ctrl+Z undoes it)", ImUiTone.Danger, new Vector2(-1, 0))) {
            layout.Slots.Clear();
            _selSlot = -1;
            _configSync.Save();
        }
    }

    #endregion

    #region Tools

    private void DrawToolsSection(WindowLayout layout) {
        if (!ImUi.Section("Assign##wltoolssection", defaultOpen: false))
            return;

        using var disabled = ImRaii.Disabled(layout.Slots.Count == 0);
        var spacing = ImGui.GetStyle().ItemSpacing.X;

        // fill from a group
        var buttonWidth = ImGui.CalcTextSize("Fill in order").X + ImGui.GetStyle().FramePadding.X * 2;
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - buttonWidth - spacing);
        ImUi.SearchCombo("##wlfillgroup", _config.CidsGroups.Select(g => g.Name).ToList(), ref _fillGroup, "Choose a group");
        ImGui.SameLine();
        using (ImRaii.Disabled(_config.CidsGroups.All(g => g.Name != _fillGroup))) {
            if (ImGui.Button("Fill in order##wlfillapply")) {
                WindowLayoutTransforms.AssignInOrder(layout, _config.CidsGroups.First(g => g.Name == _fillGroup).Cids);
                _configSync.Save();
            }
        }
        ImUi.ToolTip("Slot 1 gets the group's first character, slot 2 the second... (replaces every assignment; Ctrl+Z undoes it)");

        // by current position
        using (ImRaii.Disabled(_lastCapture.Count == 0)) {
            if (ImGui.Button("By where the windows are##wlassignpos", new Vector2(-1, 0))) {
                var assigned = WindowLayoutTransforms.AssignByPosition(layout, _lastCapture);
                DalamudApi.ShowNotification($"Assigned {assigned} character(s) to the closest slot.", NotificationType.Success, 3000);
                _configSync.Save();
            }
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(_lastCapture.Count == 0
                ? "Capture first (camera button, any option): it records where every window is"
                : "Each window gets the slot closest to where it was at the last capture, so the fewest windows move far (replaces every assignment)");

        if (ImUi.IconButton(FontAwesomeIcon.ArrowCircleLeft, "##wlshiftback", "Everyone one slot back")) {
            WindowLayoutTransforms.ShiftAssignments(layout, forward: false);
            _configSync.Save();
        }
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.ArrowCircleRight, "##wlshiftfwd", "Everyone one slot forward")) {
            WindowLayoutTransforms.ShiftAssignments(layout, forward: true);
            _configSync.Save();
        }
        ImGui.SameLine();
        ImUi.TextMuted("Shift the assignments");
    }

    private void DrawMonitorSection(WindowLayout layout) {
        if (!ImUi.Section("Monitor##wlmonitorsection", defaultOpen: false))
            return;

        var relative = layout.RelativeToMonitor;
        if (ImGui.Checkbox("Follow the monitor's resolution##wlrelative", ref relative)) {
            layout.RelativeToMonitor = relative;
            if (relative) {
                // the monitor the slots are on now becomes the reference
                var index = Math.Clamp(layout.Slots.Count > 0 ? MonitorOf(layout.Slots[0]) : _selectedMonitorTab, 0, _monitors.Count - 1);
                layout.ReferenceMonitorIndex = index;
                layout.ReferenceMonitor = _monitors[index].Area.Clone();
            }
            _configSync.Save();
        }
        ImUi.HelpMarker("On: when applied, the slots are moved and scaled from the monitor they were made on to that monitor's current resolution (or the primary monitor when it is gone). Off: the exact pixels as saved.");
        if (layout.RelativeToMonitor && layout.ReferenceMonitor is { } reference)
            ImUi.TextMuted($"Made on monitor {layout.ReferenceMonitorIndex + 1} at {reference.Width}x{reference.Height}");

        if (_monitors.Count > 0) {
            var labels = _monitors.Select((m, n) => $"Monitor {n + 1}  {m.Area.Width}x{m.Area.Height}").ToArray();
            _moveToMonitor = Math.Clamp(_moveToMonitor, 0, labels.Length - 1);
            var buttonWidth = ImGui.CalcTextSize("Move").X + ImGui.GetStyle().FramePadding.X * 2;
            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - buttonWidth - ImGui.GetStyle().ItemSpacing.X);
            ImGui.Combo("##wlmovemonitor", ref _moveToMonitor, labels, labels.Length);
            ImGui.SameLine();
            var from = layout.Slots.Count > 0 ? MonitorOf(layout.Slots[0]) : -1;
            using (ImRaii.Disabled(from < 0 || from == _moveToMonitor && !layout.RelativeToMonitor)) {
                if (ImGui.Button("Move##wlmovemonitorapply")) {
                    var source = layout.RelativeToMonitor && layout.ReferenceMonitor != null ? layout.ReferenceMonitor : _monitors[from].Area;
                    WindowLayoutTransforms.MapToMonitor(layout, source, _monitors[_moveToMonitor].Area);
                    layout.ReferenceMonitorIndex = _moveToMonitor;
                    _configSync.Save();
                }
            }
            ImUi.ToolTip("Moves and scales every slot to this monitor, keeping their proportions (for a layout made at another resolution)");
        }
    }

    #endregion

    #region Checks

    private void DrawChecksSection(WindowLayout layout) {
        var issues = Validate(layout);
        var warnings = issues.Count(i => i.IsWarning);
        if (!ImUi.Section("Checks##wlchecks", warnings, defaultOpen: warnings > 0))
            return;

        if (issues.Count == 0)
            ImUi.TextMuted("No problem found.");
        foreach (var issue in issues) {
            if (issue.IsWarning)
                ImUi.TextIcon(FontAwesomeIcon.ExclamationTriangle, ImUi.ToneColor(ImUiTone.Warning));
            else
                ImUi.TextIcon(FontAwesomeIcon.InfoCircle, ImUi.MutedTextColor);
            ImGui.SameLine();
            if (ImGui.Selectable($"{issue.Message}##wlissue{issue.GetHashCode()}") && issue.SlotIndex >= 0)
                _selSlot = issue.SlotIndex;
        }
    }

    #endregion
}
