using System;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Resources;
using MasterOfPuppets.Util;
using MasterOfPuppets.WindowLayouts;

namespace MasterOfPuppets;

internal partial class WindowLayoutWidget {
    /// <summary>Collapsed list: layout numbers only, to switch layout while collapsed.</summary>
    private void DrawListStrip() {
        EditorPanels.ListExpandButton("WindowLayoutList", PanelLayout, _configSync.Save);
        for (var i = 0; i < _config.WindowLayouts.Count; i++) {
            using (ThemeManager.PushSelectionColors(i == _selLayout)) {
                if (ImGui.Selectable($"{i + 1}##StripLayout_{i}", i == _selLayout))
                    SelectLayout(i);
            }
            ImUi.ToolTip(_config.WindowLayouts[i].Name);
        }
    }

    private void DrawLeftPanel() {
        EditorPanels.ListHeader("LAYOUTS", PanelLayout, _configSync.Save);

        if (ImUi.IconButtonStyled(FontAwesomeIcon.Plus, ImUiTone.Primary, "##wladd", "New layout"))
            ImGui.OpenPopup("##wlnew");

        using (var popup = ImUi.Popup("##wlnew")) {
            if (popup) {
                ImGui.Text("Name:");
                ImGui.SameLine();
                ImGui.SetNextItemWidth(180 * Scale);
                var enter = ImGui.InputText("##wlnewname", ref _newLayoutName, 64, ImGuiInputTextFlags.EnterReturnsTrue);
                var dupName = !string.IsNullOrWhiteSpace(_newLayoutName)
                              && _config.WindowLayouts.Any(l => l.Name.Equals(_newLayoutName.Trim(), StringComparison.OrdinalIgnoreCase));
                if (dupName) {
                    ImGui.SameLine();
                    ImGui.TextColored(Style.Colors.Yellow, "already exists");
                }
                if ((enter || ImGui.Button("Create")) && !string.IsNullOrWhiteSpace(_newLayoutName) && !dupName) {
                    AddLayout();
                    ImGui.CloseCurrentPopup();
                }
            }
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##wlsrch", Language.SearchInputLabel, ref _searchFilter, 64);
        ImGui.Separator();

        var layouts = _config.WindowLayouts;
        var buttonWidth = ImGui.GetFrameHeight();
        var actionsWidth = buttonWidth * 3 + ImGui.GetStyle().ItemSpacing.X * 2 + 6 * Scale;

        if (!ImGui.BeginTable("##wlltbl", 3,
                ImGuiTableFlags.RowBg | ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.ScrollY | ImGuiTableFlags.BordersInnerV,
                new Vector2(-1, ImGui.GetContentRegionAvail().Y)))
            return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed, 28f * Scale);
        ImGui.TableSetupColumn("Layout", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("##wlacts", ImGuiTableColumnFlags.WidthFixed, actionsWidth);
        ImGui.TableHeadersRow();

        int moveFrom = -1, moveTo = -1;
        var monitorAreas = _monitors.Select(m => m.Area).ToList();

        for (var i = 0; i < layouts.Count; i++) {
            var layout = layouts[i];
            if (!string.IsNullOrEmpty(_searchFilter) && !layout.Name.Contains(_searchFilter, StringComparison.OrdinalIgnoreCase))
                continue;

            using var id = ImRaii.PushId(i);
            ImGui.TableNextRow();

            // number, or a warning when the layout has problems
            ImGui.TableNextColumn();
            var warnings = WindowLayoutValidation.Validate(layout, _config.Characters, _config.CidsGroups, monitorAreas).Where(x => x.IsWarning).ToList();
            if (warnings.Count > 0) {
                ImUi.TextIcon(FontAwesomeIcon.ExclamationTriangle, ImUi.ToneColor(ImUiTone.Warning));
                ImUi.ToolTip(string.Join("\n", warnings.Take(8).Select(x => x.Message)) + (warnings.Count > 8 ? $"\n... {warnings.Count - 8} more" : string.Empty));
            } else {
                ImGui.TextDisabled($"{i + 1}");
            }

            ImGui.TableNextColumn();
            if (_renamingIdx == i) {
                if (_renamingFocusPending) {
                    ImGui.SetKeyboardFocusHere();
                    _renamingFocusPending = false;
                }
                ImGui.SetNextItemWidth(-1);
                if (ImGui.InputText("##wlrenin", ref _renameBuffer, 64, ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll))
                    CommitRename(i);
                if (ImGui.IsItemDeactivated() && _renamingIdx == i)
                    CommitRename(i);
            } else {
                using (ThemeManager.PushSelectionColors(i == _selLayout)) {
                    if (ImGui.Selectable(layout.Name.Length > 0 ? layout.Name : "(unnamed)", i == _selLayout))
                        SelectLayout(i);
                }
                ImUi.ToolTip($"{layout.Slots.Count} slot(s){(layout.RelativeToMonitor ? ", follows the monitor's resolution" : string.Empty)}");

                if (ImGui.BeginDragDropSource()) {
                    unsafe {
                        var index = i;
                        ImGui.SetDragDropPayload("DND_WLAYOUT", new ReadOnlySpan<byte>(&index, sizeof(int)), ImGuiCond.None);
                    }
                    ImGui.Text(layout.Name.Length > 0 ? layout.Name : "(unnamed)");
                    ImGui.EndDragDropSource();
                }
                using (ImRaii.PushColor(ImGuiCol.DragDropTarget, Style.Components.DragDropTarget)) {
                    if (ImGui.BeginDragDropTarget()) {
                        var payload = ImGui.AcceptDragDropPayload("DND_WLAYOUT");
                        unsafe {
                            if (!payload.IsNull && payload.IsDelivery()) {
                                moveFrom = *(int*)payload.Data;
                                moveTo = i;
                            }
                        }
                        ImGui.EndDragDropTarget();
                    }
                }

                using (var popup = ImUi.ContextMenu($"##wlcm{i}")) {
                    if (popup && ImGui.MenuItem("Clone")) {
                        var clone = layout.Clone();
                        clone.Name = MakeUniqueName(clone.Name);
                        _config.WindowLayouts.Insert(i + 1, clone);
                        _configSync.Save();
                    }
                }
            }

            // actions: delete | rename | apply
            ImGui.TableNextColumn();
            if (ImUi.GuardIconButton(FontAwesomeIcon.Trash, $"##wldel{i}", tone: ImUiTone.Danger)) {
                _config.WindowLayouts.RemoveAt(i);
                if (_selLayout == i) {
                    _selLayout = layouts.Count > 0 ? Math.Min(i, layouts.Count - 1) : -1;
                    _selSlot = -1;
                } else if (_selLayout > i) {
                    _selLayout--;
                }
                if (_renamingIdx == i) _renamingIdx = -1;
                else if (_renamingIdx > i) _renamingIdx--;
                _configSync.Save();
                break;
            }

            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Pen, $"##wlrnm{i}", "Rename")) {
                _renamingIdx = i;
                _renameBuffer = layout.Name;
                _renamingFocusPending = true;
            }

            ImGui.SameLine();
            using (ImRaii.Disabled(_ipcProvider.IsDiscoveringInstances)) {
                if (ImUi.IconButtonStyled(FontAwesomeIcon.Play, ImUiTone.Success, $"##wlexec{i}",
                        "Apply layout to all clients.\nClients not logged in fill the slots whose characters aren't online, in launch order.\nRight click: apply to a group or one slot, identify, copy the command."))
                    _ipcProvider.ApplyWindowLayout(layout.Name);
            }
            using (var popup = ImUi.ContextMenu($"##wlexecmenu{i}")) {
                if (popup) DrawApplyMenu(layout, i);
            }
        }

        ImGui.EndTable();

        if (moveFrom >= 0 && moveTo >= 0 && moveFrom != moveTo) {
            var moved = layouts[moveFrom];
            layouts.RemoveAt(moveFrom);
            layouts.Insert(moveTo, moved);
            if (_selLayout == moveFrom) _selLayout = moveTo;
            else if (_selLayout > moveFrom && _selLayout <= moveTo) _selLayout--;
            else if (_selLayout < moveFrom && _selLayout >= moveTo) _selLayout++;
            _configSync.Save();
        }
    }

    private void DrawApplyMenu(WindowLayout layout, int layoutIndex) {
        if (ImGui.MenuItem("Apply to all clients"))
            _ipcProvider.ApplyWindowLayout(layout.Name);

        if (ImGui.BeginMenu("Apply to a group", _config.CidsGroups.Count > 0)) {
            foreach (var group in _config.CidsGroups) {
                if (ImGui.MenuItem($"{group.Name} ({group.Cids.Count})##applygroup_{group.Name}"))
                    _ipcProvider.ApplyWindowLayout(layout.Name, group.Cids.ToHashSet());
            }
            ImGui.EndMenu();
        }

        var slot = layoutIndex == _selLayout ? SelectedSlot : null;
        if (ImGui.MenuItem(slot != null ? $"Apply slot {_selSlot + 1} only ({SlotWho(slot)})" : "Apply the selected slot only", string.Empty, false, slot != null))
            _ipcProvider.ApplyWindowLayout(layout.Name, layout.CidsGoingTo(_selSlot, _config.CidsGroups));

        ImGui.Separator();
        if (ImGui.MenuItem("Identify windows"))
            Identify(layout);
        if (ImGui.MenuItem("Copy command")) {
            ImGui.SetClipboardText($"/mop layout \"{ArgumentParser.EscapeQuotedArgument(layout.Name)}\"");
            DalamudApi.ShowNotification("Command copied", Dalamud.Interface.ImGuiNotification.NotificationType.Success, 2000);
        }
        ImUi.ToolTip("In a macro, every client runs it and moves its own window");
    }

    private void CommitRename(int i) {
        if (_renamingIdx != i) return;
        var trimmed = _renameBuffer.Trim();
        if (!string.IsNullOrEmpty(trimmed))
            _config.WindowLayouts[i].Name = trimmed;
        _renamingIdx = -1;
        _configSync.Save();
    }
}
