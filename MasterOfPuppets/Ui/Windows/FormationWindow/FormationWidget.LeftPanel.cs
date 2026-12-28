using System;
using System.IO;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Formations;
using MasterOfPuppets.Movement;
using MasterOfPuppets.Resources;
using MasterOfPuppets.Util;

namespace MasterOfPuppets;

internal partial class FormationWidget {
    private static readonly SimpleMovementMode[] ExecuteModes = [SimpleMovementMode.Precise, SimpleMovementMode.Continuous, SimpleMovementMode.Forward, SimpleMovementMode.Natural];
    private static readonly string[] ExecuteModeLabels = ["Precise", "Continuous", "Forward", "Natural (follows the anchor)"];

    /// <summary>Collapsed list: formation numbers only, to switch formation while collapsed.</summary>
    private void DrawListStrip() {
        EditorPanels.ListExpandButton("FormationList", _config.FormationEditorLayout, _configSync.Save);

        for (var i = 0; i < _config.Formations.Count; i++) {
            using (ThemeManager.PushSelectionColors(i == _selFormation)) {
                if (ImGui.Selectable($"{i + 1}##StripFormation_{i}", i == _selFormation))
                    SelectFormation(i);
            }
            ImUi.ToolTip(_config.Formations[i].Name);
        }
    }

    private void DrawLeftPanel() {
        EditorPanels.ListHeader("FORMATIONS", _config.FormationEditorLayout, _configSync.Save);

        using (ImRaii.Group()) {
            if (ImUi.IconButtonStyled(FontAwesomeIcon.Plus, ImUiTone.Primary, "##fiadd_s", "New formation"))
                ImGui.OpenPopup("##finew");

            using (var popup = ImUi.Popup("##finew")) {
                if (popup) {
                    ImGui.Text("Name:");
                    ImGui.SameLine();
                    ImGui.SetNextItemWidth(180);
                    bool enter = ImGui.InputText("##finewname", ref _newFmName, 64, ImGuiInputTextFlags.EnterReturnsTrue);
                    bool duplicate = !string.IsNullOrWhiteSpace(_newFmName) &&
                        _config.Formations.Any(f =>
                            f.Name.Equals(_newFmName.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (duplicate) {
                        ImGui.SameLine();
                        ImGui.TextColored(Style.Colors.Yellow, "already exists");
                    }
                    if ((enter || ImGui.Button("Create")) && !string.IsNullOrWhiteSpace(_newFmName) && !duplicate) {
                        AddFormation();
                        ImGui.CloseCurrentPopup();
                    }
                }
            }

            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.FileImport, "##fiimport", "Import"))
                ImGui.OpenPopup("##fiimportpopup");

            using (var popup = ImUi.Popup("##fiimportpopup")) {
                if (popup) {
                    ImGui.TextDisabled("Formation Code");
                    ImGui.Separator();

                    if (ImGui.Button("Import from Clipboard")) {
                        ImportFormationCodeFromClipboard();
                        ImGui.CloseCurrentPopup();
                    }

                    ImGui.Spacing();
                    ImGui.Separator();
                    ImGui.Spacing();

                    ImGui.TextDisabled("BardToolbox JSON");
                    ImGui.Separator();

                    ImGui.Text("Import Mode:");
                    var importMode = _config.FormationImportMode;
                    if (ImUi.EnumCombo("##FormationImportMode", ref importMode)) {
                        _config.FormationImportMode = importMode;
                        _configSync.Save();
                    }

                    var includeCharacters = _config.IncludeBardToolboxCharactersOnFormationImport;
                    if (ImGui.Checkbox("Import characters", ref includeCharacters)) {
                        _config.IncludeBardToolboxCharactersOnFormationImport = includeCharacters;
                        _configSync.Save();
                    }

                    var backupBeforeImport = _config.BackupBeforeFormationImport;
                    if (ImGui.Checkbox("Backup first", ref backupBeforeImport)) {
                        _config.BackupBeforeFormationImport = backupBeforeImport;
                        _configSync.Save();
                    }

                    if (ImGui.Button("Import File")) {
                        _fileDialogService.FileDialogManager.OpenFileDialog(
                            title: "Import BardToolbox JSON",
                            filters: ".json",
                            startPath: Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "pluginConfigs"),
                            selectionCountMax: 1,
                            callback: (result, selectedPaths) => {
                                if (!result || selectedPaths.Count == 0) return;
                                if (!File.Exists(selectedPaths[0])) return;

                                _formationManager.ImportBardToolboxConfigFromFile(
                                    selectedPaths[0],
                                    _config.FormationImportMode,
                                    _config.IncludeBardToolboxCharactersOnFormationImport,
                                    _config.BackupBeforeFormationImport);
                            });
                        ImGui.CloseCurrentPopup();
                    }

                }
            }

            ImGui.SameLine();
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##filsrch", Language.SearchInputLabel, ref _searchFilter, 64);
            ImGui.Separator();
        }

        var formations = _config.Formations;
        float btnW = ImGui.GetFrameHeight();
        float spc = ImGui.GetStyle().ItemSpacing.X + 3 * ImGuiHelpers.GlobalScale;
        float actColW = btnW * 3 + spc * 2;
        float listH = ImGui.GetContentRegionAvail().Y;

        if (!ImGui.BeginTable("##filtbl", 3,
            ImGuiTableFlags.RowBg | ImGuiTableFlags.NoSavedSettings |
            ImGuiTableFlags.ScrollY | ImGuiTableFlags.BordersInnerV,
            new Vector2(-1, listH)))
            return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed, 28f * ImGuiHelpers.GlobalScale);
        ImGui.TableSetupColumn("Formation", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("##acts", ImGuiTableColumnFlags.WidthFixed, actColW);
        ImGui.TableHeadersRow();

        int moveFrom = -1, moveTo = -1;

        for (int i = 0; i < formations.Count; i++) {
            var f = formations[i];
            if (!string.IsNullOrEmpty(_searchFilter) &&
                !f.Name.Contains(_searchFilter, StringComparison.OrdinalIgnoreCase))
                continue;

            ImGui.PushID(i);
            ImGui.TableNextRow();

            // Col 0: row number, or a warning when the formation has problems
            ImGui.TableNextColumn();
            var issues = FormationValidation.Validate(f, _config.Characters, _config.CidsGroups);
            if (issues.Count > 0) {
                ImUi.TextIcon(FontAwesomeIcon.ExclamationTriangle, ImUi.ToneColor(ImUiTone.Warning));
                ImUi.ToolTip(string.Join("\n", issues.Take(8).Select(x => x.Message)) + (issues.Count > 8 ? $"\n... {issues.Count - 8} more" : string.Empty));
            } else {
                ImGui.TextDisabled($"{i + 1}");
            }

            // Col 1: name - rename InputText or Selectable with D&D + context menu
            ImGui.TableNextColumn();
            if (_renamingIdx == i) {
                if (_renamingFocusPending) {
                    ImGui.SetKeyboardFocusHere();
                    _renamingFocusPending = false;
                }
                ImGui.SetNextItemWidth(-1);
                if (ImGui.InputText("##firenin", ref _renameBuffer, 64,
                    ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll))
                    CommitRename(i);
                if (ImGui.IsItemDeactivated() && _renamingIdx == i)
                    CommitRename(i);
            } else {

                using (ThemeManager.PushSelectionColors(i == _selFormation)) {
                    bool clicked = ImGui.Selectable(
                        f.Name.Length > 0 ? f.Name : "(unnamed)",
                        i == _selFormation);
                    if (clicked)
                        SelectFormation(i);
                }

                // Drag source
                if (ImGui.BeginDragDropSource()) {
                    unsafe {
                        ImGui.SetDragDropPayload("DND_FORMATION",
                            new ReadOnlySpan<byte>(&i, sizeof(int)), ImGuiCond.None);
                    }
                    ImGui.Text(f.Name.Length > 0 ? f.Name : "(unnamed)");
                    ImGui.EndDragDropSource();
                }
                ImUi.ToolTip("Drag to reorder");

                // Drop target
                using (ImRaii.PushColor(ImGuiCol.DragDropTarget, Style.Components.DragDropTarget)) {
                    if (ImGui.BeginDragDropTarget()) {
                        var payload = ImGui.AcceptDragDropPayload("DND_FORMATION");
                        bool dropping = false;
                        unsafe { dropping = !payload.IsNull; }
                        if (dropping && payload.IsDelivery()) {
                            unsafe { moveFrom = *(int*)payload.Data; moveTo = i; }
                        }
                        ImGui.EndDragDropTarget();
                    }
                }

                // Context menu (right-click)
                using (var popup = ImUi.ContextMenu($"##ficm{i}")) {
                    if (popup) {
                        if (ImGui.MenuItem("Clone")) {
                            var clone = f.Clone();
                            clone.Name = MakeUniqueName(clone.Name);
                            _config.Formations.Insert(i + 1, clone);
                            _configSync.Save();
                        }
                    }
                }
            }

            // Col 2: actions
            ImGui.TableNextColumn();
            if (ImUi.GuardIconButton(FontAwesomeIcon.Trash, $"##fidel{i}", tone: ImUiTone.Danger)) {
                _config.Formations.RemoveAt(i);
                if (_selFormation == i) {
                    _selFormation = formations.Count > 0 ? Math.Min(i, formations.Count - 1) : -1;
                    ResetHistory();
                } else if (_selFormation > i) {
                    _selFormation--;
                }
                if (_renamingIdx == i) _renamingIdx = -1;
                else if (_renamingIdx > i) _renamingIdx--;
                _selPoint = -1;
                _configSync.Save();
                ImGui.PopID();
                break;
            }

            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Pen, $"##firnm{i}", "Rename")) {
                _renamingIdx = i;
                _renameBuffer = f.Name;
                _renamingFocusPending = true;
            }

            ImGui.SameLine();
            if (ImUi.IconButtonStyled(FontAwesomeIcon.Play, ImUiTone.Success, $"##fiexec{i}", $"{Language.ExecuteFormationBtn}\nRight click: on my target / focus target, movement mode, copy commands\nCtrl + click: at a point in the world")) {
                if (ImGui.GetIO().KeyCtrl)
                    _worldPick.Begin(f.Name, _executeMode);
                else
                    _ipcProvider.ExecuteFormation(f.Name, FormationAnchorReference.Self, _executeMode);
            }

            using (var popup = ImUi.ContextMenu($"##fiexecmenu{i}")) {
                if (popup) {
                    var formationName = ArgumentParser.EscapeQuotedArgument(f.Name);
                    if (ImGui.MenuItem("Execute on me"))
                        _ipcProvider.ExecuteFormation(f.Name, FormationAnchorReference.Self, _executeMode);
                    if (ImGui.MenuItem("Execute on my target"))
                        _ipcProvider.ExecuteFormation(f.Name, FormationAnchorReference.Target, _executeMode);
                    if (ImGui.MenuItem("Execute on my focus target"))
                        _ipcProvider.ExecuteFormation(f.Name, FormationAnchorReference.FocusTarget, _executeMode);
                    if (ImGui.MenuItem("Execute at a point in the world..."))
                        _worldPick.Begin(f.Name, _executeMode);
                    ImUi.ToolTip("Click the ground to place point 1 there. The mouse wheel rotates the formation first. Shift + click keeps picking.\nCtrl + click on the play button does the same.");
                    if (ImGui.BeginMenu("Movement mode")) {
                        for (var m = 0; m < ExecuteModes.Length; m++) {
                            if (ImGui.MenuItem(ExecuteModeLabels[m], string.Empty, _executeMode == ExecuteModes[m]))
                                _executeMode = ExecuteModes[m];
                        }
                        ImGui.EndMenu();
                    }

                    ImGui.Separator();
                    if (ImGui.MenuItem("Copy Execute Command")) {
                        ImGui.SetClipboardText($"/mop formation \"{formationName}\"");
                        DalamudApi.ShowNotification(Language.ClipboardCopyMessage, NotificationType.Info, 5000);
                    }

                    if (ImGui.MenuItem("Copy Target Execute Command")) {
                        ImGui.SetClipboardText($"/mop formation \"{formationName}\" target");
                        DalamudApi.ShowNotification(Language.ClipboardCopyMessage, NotificationType.Info, 5000);
                    }

                    ImGui.Separator();
                    if (ImGui.MenuItem("Copy Formation Code")) {
                        ImGui.SetClipboardText(FormationShareCode.Export(f, includeAssignments: true));
                        DalamudApi.ShowNotification(Language.ClipboardCopyMessage, NotificationType.Info, 5000);
                    }

                    if (ImGui.MenuItem("Copy Formation Code Without Assignments")) {
                        ImGui.SetClipboardText(FormationShareCode.Export(f, includeAssignments: false));
                        DalamudApi.ShowNotification(Language.ClipboardCopyMessage, NotificationType.Info, 5000);
                    }

                }
            }

            ImGui.PopID();
        }

        // Apply reorder after full render pass
        if (moveFrom >= 0 && moveTo >= 0 && moveFrom != moveTo) {
            var moved = formations[moveFrom];
            formations.RemoveAt(moveFrom);
            formations.Insert(moveTo, moved);
            if (_selFormation == moveFrom) _selFormation = moveTo;
            else if (_selFormation > moveFrom && _selFormation <= moveTo) _selFormation--;
            else if (_selFormation < moveFrom && _selFormation >= moveTo) _selFormation++;

            _configSync.Save();
        }

        ImGui.EndTable();
    }

    private void ImportFormationCodeFromClipboard() {
        var code = ImGui.GetClipboardText();
        if (!FormationShareCode.TryImport(code, out var formation, out var error)) {
            DalamudApi.ShowNotification(error, NotificationType.Error, 5000);
            return;
        }

        formation.Name = FormationShareCode.GetUniqueName(formation.Name, _config.Formations);
        _config.Formations.Add(formation);
        SelectFormation(_config.Formations.Count - 1);
        _configSync.Save();
        DalamudApi.ShowNotification($"Imported formation \"{formation.Name}\"", NotificationType.Success, 5000);
    }

    private void CommitRename(int i) {
        if (_renamingIdx != i) return;
        var trimmed = _renameBuffer.Trim();
        if (!string.IsNullOrEmpty(trimmed))
            _config.Formations[i].Name = trimmed;
        _renamingIdx = -1;

        _configSync.Save();
    }

    private string MakeUniqueName(string baseName) {
        if (!_config.Formations.Any(f => f.Name == baseName)) return baseName;
        int n = 2;
        while (_config.Formations.Any(f => f.Name == $"{baseName} ({n})")) n++;
        return $"{baseName} ({n})";
    }
}
