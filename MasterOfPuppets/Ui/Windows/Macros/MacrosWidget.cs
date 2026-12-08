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
using MasterOfPuppets.Movement;
using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

/// <summary>
/// Macros page: toolbar, search (name, optionally actions), tag filter panel and the macro table
/// (select, number, icon, name, tags, delete / edit / run). The filter runs every frame, so the table always
/// matches the list; the selection is kept by <see cref="MacroManager"/> per macro, not per row.
/// </summary>
internal partial class MacrosWidget : Widget {
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly IpcProvider _ipcProvider;
    private readonly MacroManager _macroManager;
    private readonly MovementControl _movementControl;
    private WindowManager Windows { get; }

    private readonly ImUi.Dialog _dialog = new("##MacrosPageDialog");

    private string _macroSearchString = string.Empty;
    private bool _searchInActions;
    // display only: the list order (macro numbers, /mop run N) never changes
    private bool _sortByName;
    private readonly HashSet<string> _selectedTags = new(StringComparer.OrdinalIgnoreCase);
    private bool _tagMatchAny; // false: a macro needs every selected tag; true: any of them
    private bool _filterNoTags = false;
    private float _leftPanelWidth = 200f;

    // a macro just added, cloned or saved: scrolled into view once, highlighted for a moment
    private Macro? _highlighted;
    private DateTime _highlightUntil;
    private bool _scrollToHighlighted;

    public MacrosWidget(Configuration config, ConfigSync configSync, IpcProvider ipcProvider, MacroManager macroManager, MovementControl movementControl, WindowManager windows) {
        _config = config;
        _configSync = configSync;
        _ipcProvider = ipcProvider;
        _macroManager = macroManager;
        _movementControl = movementControl;
        Windows = windows;
    }

    private MacroEditorWindow Editor => Windows.Get<MacroEditorWindow>();

    public override void Draw() {
        _dialog.Draw();

        DrawMacroToolbar();

        if (_config.Macros.Count == 0) {
            DrawEmptyState();
            return;
        }

        DrawMacroHeader();

        ImGui.BeginChild("##MopMacroListScrollableContent", new Vector2(-1, 0), false, ImGuiWindowFlags.HorizontalScrollbar);
        DrawMacroPanels();
        ImGui.EndChild();
    }

    private void DrawEmptyState() {
        ImGui.Spacing();
        using var card = ImUi.Card("No macros yet", FontAwesomeIcon.Scroll);
        ImUi.TextMuted("Create your first macro, or import macros shared with you.");
        ImGui.Spacing();
        if (ImUi.ButtonStyled("Create a macro##EmptyCreate", ImUiTone.Success))
            Editor.AddNewMacro();
        ImGui.SameLine();
        if (ImGui.Button("Import from clipboard##EmptyClipboard"))
            ImportMacroFromClipboard();
        ImGui.SameLine();
        if (ImGui.Button("Import a file...##EmptyFile"))
            Windows.Toggle<MacroImportExportWindow>();
    }

    private void ImportMacroFromClipboard() {
        try {
            var count = _macroManager.ImportMacroFromString(ImGui.GetClipboardText());
            _configSync.Save();
            DalamudApi.ShowNotification(count == 1 ? "Macro imported" : $"{count} macros imported", NotificationType.Success, 5000);
        } catch {
            DalamudApi.ShowNotification("The clipboard does not hold a valid macro", NotificationType.Error, 5000);
        }
    }

    private void DrawMacroHeader() {
        if (ImUi.IconButton(FontAwesomeIcon.Tags, "##ToggleMacroTagsPanelBtn", Language.TogglePanelBtn)) {
            _config.ShowPanelMacroTags = !_config.ShowPanelMacroTags;
            _configSync.Save();
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(260 * ImGuiHelpers.GlobalScale);
        ImGui.InputTextWithHint("##MacroSearchInput", _searchInActions ? "Search names and actions" : Language.MacroSearchInputLabel,
            ref _macroSearchString, 255, ImGuiInputTextFlags.AutoSelectAll);

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Code, "##SearchInActions",
                _searchInActions ? "Searching names and actions (click: names only)" : "Searching names only (click: also actions)",
                _searchInActions ? Style.Colors.Green : null))
            _searchInActions = !_searchInActions;

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.SortAlphaDown, "##SortByName",
                _sortByName
                    ? "Showing A-Z (display only). Click: list order. Drag to reorder works in list order"
                    : "Showing list order. Click: A-Z (display only, the list and macro numbers stay as they are)",
                _sortByName ? Style.Colors.Green : null))
            _sortByName = !_sortByName;

        var selectedCount = _macroManager.SelectedCount;
        if (selectedCount > 0) {
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImUi.Badge($"{selectedCount} selected", ImUiTone.Primary, FontAwesomeIcon.CheckSquare);
            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Eraser, "##ClearMacroSelection", "Clear the selection"))
                _macroManager.ClearMacroSelection();
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
    }

    #region Filter

    /// <summary>Positions of the macros the search and the tag filter let through, in list order.</summary>
    private List<int> VisibleIndexes() {
        var search = _macroSearchString.Trim();
        var visible = new List<int>(_config.Macros.Count);
        for (var i = 0; i < _config.Macros.Count; i++) {
            var macro = _config.Macros[i];
            if (search.Length > 0 && !MatchesSearch(macro, search)) continue;
            if (!MatchesTags(macro)) continue;
            visible.Add(i);
        }
        if (_sortByName)
            visible.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(_config.Macros[a].Name, _config.Macros[b].Name));
        return visible;
    }

    private bool MatchesSearch(Macro macro, string search) =>
        macro.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
        (_searchInActions && macro.Commands.Any(c => c.Actions?.Contains(search, StringComparison.OrdinalIgnoreCase) == true));

    private bool MatchesTags(Macro macro) {
        var tags = macro.Tags;
        if (_filterNoTags) return tags == null || tags.Count == 0;
        if (_selectedTags.Count == 0) return true;
        if (tags == null || tags.Count == 0) return false;

        bool Has(string sel) => tags.Any(t => string.Equals(t?.Trim(), sel, StringComparison.OrdinalIgnoreCase));
        return _tagMatchAny ? _selectedTags.Any(Has) : _selectedTags.All(Has);
    }

    #endregion

    private void DrawMacroEntry(int macroIdx) {
        var macro = _config.Macros[macroIdx];
        var isEditing = ReferenceEquals(Editor.EditingMacro, macro);

        ImGui.PushID(macroIdx);
        ImGui.TableNextRow();
        if (ReferenceEquals(macro, _highlighted)) {
            if (DateTime.UtcNow < _highlightUntil)
                ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1, ImGui.GetColorU32(ImGuiCol.HeaderActive));
            else
                _highlighted = null;
            if (_scrollToHighlighted)
                ImGui.SetScrollHereY(0.5f);
        }
        ImGui.TableSetColumnIndex(0);
        bool isChecked = _macroManager.IsSelected(macro);
        if (ImGui.Checkbox("##SelectedMacroCheckbox", ref isChecked))
            _macroManager.SetSelected(macro, isChecked);

        ImGui.TableNextColumn();
        ImGui.Text($"{macroIdx + 1:000}");

        ImGui.TableNextColumn();
        DalamudApi.TextureProvider.DrawIcon(macro.IconId, ImGuiHelpers.ScaledVector2(30, 30));

        ImGui.TableNextColumn();
        using (ImRaii.PushColor(ImGuiCol.Text, macro.Color)) {
            ImGui.Selectable(isEditing ? $"{macro.Name}  (editing)" : macro.Name);
        }
        if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
            Editor.EditMacro(macroIdx);

        ImGui.OpenPopupOnItemClick("ContextMenuMacro", ImGuiPopupFlags.MouseButtonRight);
        DrawMacroContextMenu(macroIdx, macro);

        ImUi.ToolTip("""
        Double click to edit
        Right click for more options
        Drag to reorder (in list order)
        """);

        DrawReorderDragDrop(macroIdx, macro);

        ImGui.TableNextColumn();
        DrawTagBadges(macro);

        ImGui.TableNextColumn();
        using (ImRaii.Disabled(isEditing)) {
            if (ImUi.IconButton(FontAwesomeIcon.Trash, "##DeleteMacro", isEditing ? "Open in the editor" : "Delete"))
                ConfirmDelete(macro);
        }

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Edit, "##EditMacro", Language.EditMacroBtn))
            Editor.EditMacro(macroIdx);

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Play, "##RunMacro", Language.RunMacroBtn))
            _ipcProvider.RunMacro(macroIdx);
        ImGui.OpenPopupOnItemClick("ContextMenuRunMacro", ImGuiPopupFlags.MouseButtonRight);
        DrawRunContextMenu(macro);

        ImGui.PopID();
    }

    private static void DrawTagBadges(Macro macro) {
        if (macro.Tags.Count == 0) return;
        for (var i = 0; i < macro.Tags.Count; i++) {
            if (i > 0) ImGui.SameLine(0, 4f * ImGuiHelpers.GlobalScale);
            ImUi.Badge(macro.Tags[i]);
        }
    }

    private void ConfirmDelete(Macro macro) {
        _dialog.Confirm("Delete macro", $"Delete \"{macro.Name}\"?", "Delete", () => {
            var index = _macroManager.IndexOf(macro);
            if (index < 0) return; // already gone (another client, an import...)
            _macroManager.DeleteMacro(index);
            _configSync.Save();
            DalamudApi.ShowNotification($"\"{macro.Name}\" deleted", NotificationType.Info, 4000);
        }, ImUiTone.Danger);
    }

    private void DrawMacroContextMenu(int macroIdx, Macro macro) {
        using var color = ImRaii.PushColor(ImGuiCol.Border, Style.Components.TooltipBorderColor);
        using var style = ImRaii.PushStyle(ImGuiStyleVar.PopupBorderSize, 1);
        using var popup = ImRaii.Popup("ContextMenuMacro");
        if (!popup) return;

        if (ImGui.MenuItem(Language.EditMacroBtn))
            Editor.EditMacro(macroIdx);

        if (ImGui.MenuItem(Language.CloneMacroBtn)) {
            _macroManager.CloneMacro(macroIdx);
            _configSync.Save();
            DalamudApi.ShowNotification("Macro cloned (added at the end of the list)", NotificationType.Info, 5000);
        }

        if (ImGui.MenuItem(Language.ExportMacroBtn)) {
            ImGui.SetClipboardText(_macroManager.ExportMacroToString(macroIdx, includeCids: false));
            DalamudApi.ShowNotification(Language.ClipboardCopyMessage, NotificationType.Info, 5000);
        }

        if (ImGui.MenuItem($"{Language.ExportMacroBtn} (include CIDs)")) {
            ImGui.SetClipboardText(_macroManager.ExportMacroToString(macroIdx, includeCids: true));
            DalamudApi.ShowNotification(Language.ClipboardCopyMessage, NotificationType.Info, 5000);
        }

        ImGui.Separator();
        if (ImGui.MenuItem("Delete...", false, !ReferenceEquals(Editor.EditingMacro, macro)))
            ConfirmDelete(macro);
    }

    private void DrawRunContextMenu(Macro macro) {
        using var color = ImRaii.PushColor(ImGuiCol.Border, Style.Components.TooltipBorderColor);
        using var style = ImRaii.PushStyle(ImGuiStyleVar.PopupBorderSize, 1);
        using var popup = ImRaii.Popup("ContextMenuRunMacro");
        if (!popup) return;

        if (ImGui.MenuItem("Copy Run Command")) {
            ImGui.SetClipboardText($"/mop run \"{macro.Name}\"");
            DalamudApi.ShowNotification(Language.ClipboardCopyMessage, NotificationType.Info, 5000);
        }

        if (ImGui.MenuItem("Copy Chat Sync Command")) {
            ImGui.SetClipboardText($"{_config.DefaultChatSyncPrefix} moprun \"{macro.Name}\"");
            DalamudApi.ShowNotification(Language.ClipboardCopyMessage, NotificationType.Info, 5000);
        }

        if (ImGui.MenuItem("Run Chat Sync Command"))
            Chat.SendMessage($"{_config.DefaultChatSyncPrefix} moprun \"{macro.Name}\"");
    }

    private unsafe void DrawReorderDragDrop(int macroIdx, Macro macro) {
        // dropping into an A-Z view would put the macro somewhere else in the real list
        if (_sortByName) return;

        if (ImGui.BeginDragDropSource()) {
            ImGui.SetDragDropPayload("DND_MACROS_TABLE", new ReadOnlySpan<byte>(&macroIdx, sizeof(int)), ImGuiCond.None);
            using (ImRaii.PushColor(ImGuiCol.Text, macro.Color))
                ImGui.Button($"({macroIdx + 1}) {macro.Name}");
            ImGui.EndDragDropSource();
        }

        using var color = ImRaii.PushColor(ImGuiCol.DragDropTarget, Style.Components.DragDropTarget);
        if (!ImGui.BeginDragDropTarget()) return;

        var payload = ImGui.AcceptDragDropPayload("DND_MACROS_TABLE");
        if (!payload.IsNull && payload.IsDelivery()) {
            int originalIndex = *(int*)payload.Data;
            if (originalIndex != macroIdx && macroIdx >= 0) {
                // the selection follows the macros (it is kept by reference), no need to clear it
                _macroManager.MoveMacroToIndex(originalIndex, macroIdx);
                _configSync.Save();
            }
        }
        ImGui.EndDragDropTarget();
    }

    private void DrawMacrosTableFiltered() {
        var visibleIndexes = VisibleIndexes();

        if (_macroManager.TakeRevealRequest() is { } reveal && _macroManager.IndexOf(reveal) is var revealIndex and >= 0) {
            _highlighted = reveal;
            _highlightUntil = DateTime.UtcNow.AddSeconds(2.5);
            _scrollToHighlighted = true;
            if (!visibleIndexes.Contains(revealIndex)) {
                // hidden by the search or the tag filter: clear them so the macro shows
                _macroSearchString = string.Empty;
                _selectedTags.Clear();
                _filterNoTags = false;
                visibleIndexes = VisibleIndexes();
            }
        }
        var isFiltered = _macroSearchString.Trim().Length > 0 || _filterNoTags || _selectedTags.Count > 0;

        if (isFiltered && visibleIndexes.Count == 0) {
            ImUi.DrawColoredBanner("No macro matches the search and tag filter", Style.Colors.Red);
            return;
        }

        var tableFlags = ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX |
                ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.BordersInnerV;

        if (!ImGui.BeginTable("##MacrosTableFiltered", 6, tableFlags)) return;

        ImGui.TableSetupColumn("##CheckMacro", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("Icon", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("Macro", ImGuiTableColumnFlags.WidthStretch, 2f);
        ImGui.TableSetupColumn("Tags", ImGuiTableColumnFlags.WidthStretch, 1f);
        ImGui.TableSetupColumn("Options", ImGuiTableColumnFlags.WidthFixed);

        ImGui.TableNextRow();

        // select / unselect what the filter shows (not the hidden macros)
        ImGui.TableSetColumnIndex(0);
        var visibleMacros = visibleIndexes.Select(i => _config.Macros[i]).ToList();
        var allVisibleSelected = visibleMacros.Count > 0 && visibleMacros.All(_macroManager.IsSelected);
        if (ImGui.Checkbox("##GlobalMacroCheckbox", ref allVisibleSelected)) {
            if (allVisibleSelected) _macroManager.SelectMacros(visibleMacros);
            else _macroManager.UnselectMacros(visibleMacros);
        }
        ImUi.ToolTip(isFiltered ? "Select / unselect the macros shown" : "Select / unselect all");

        ImGui.TableSetColumnIndex(1);
        ImGui.TableHeader("#");
        ImGui.TableSetColumnIndex(2);
        ImGui.TableHeader("Icon");
        ImGui.TableSetColumnIndex(3);
        ImGui.TableHeader(isFiltered ? $"{Language.MacroNameLabel} ({visibleIndexes.Count}/{_config.Macros.Count})" : Language.MacroNameLabel);
        ImGui.TableSetColumnIndex(4);
        ImGui.TableHeader("Tags");
        ImGui.TableSetColumnIndex(5);
        ImGui.TableHeader("Options");

        if (_scrollToHighlighted) {
            // one frame without the clipper: it skips rows out of view, and the row to scroll to may be one of them
            foreach (var realIndex in visibleIndexes) {
                if (realIndex >= _config.Macros.Count) continue;
                DrawMacroEntry(realIndex);
            }
            _scrollToHighlighted = false; // also when the row was not drawn (removed meanwhile)
        } else {
            ImGuiListClipperPtr clipper;
            unsafe {
                clipper = new ImGuiListClipperPtr(ImGuiNative.ImGuiListClipper());
            }

            clipper.Begin(visibleIndexes.Count);
            while (clipper.Step()) {
                for (int i = clipper.DisplayStart; i < clipper.DisplayEnd && i < visibleIndexes.Count; i++) {
                    var realIndex = visibleIndexes[i];
                    // a click in the previous row may have removed a macro this frame
                    if (realIndex >= _config.Macros.Count) continue;
                    DrawMacroEntry(realIndex);
                }
            }
            clipper.End();
            unsafe {
                clipper.Destroy();
            }
        }
        ImGui.EndTable();

        ImGui.Spacing();
        ImGui.Spacing();
        ImGui.Spacing();
    }

    private void DrawMacroPanels() {
        if (_config.ShowPanelMacroTags) {
            DrawLeftPanel();
        }

        ImGui.SameLine();

        DrawRightPanel();
    }

    private void DrawLeftPanel() {
        var allTags = _macroManager.GetAllTags();
        // one pass over the macros for every tag count (was tags × macros per frame)
        var tagCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int noTagCount = 0;
        foreach (var macro in _config.Macros) {
            if (macro.Tags == null || macro.Tags.Count == 0) {
                noTagCount++;
                continue;
            }
            foreach (var tag in macro.Tags.Select(t => (t ?? string.Empty).Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
                tagCounts[tag] = tagCounts.GetValueOrDefault(tag) + 1;
        }

        var totalAvail = ImGui.GetContentRegionAvail().X;
        var minPanelPx = 120f * ImGuiHelpers.GlobalScale;
        var maxPanelPx = Math.Max(minPanelPx, totalAvail - minPanelPx);
        _leftPanelWidth = MathF.Max(minPanelPx, MathF.Min(_leftPanelWidth, maxPanelPx));

        ImGui.BeginChild("##MacroTags", ImGuiHelpers.ScaledVector2(_leftPanelWidth, -1), true);
        ImGui.AlignTextToFramePadding();
        ImGui.Text(Language.MacroTagsLabel);

        const int buttonFilterCount = 2;
        float buttonWidth = ImGui.GetFrameHeight();
        float spacing = ImGui.GetStyle().ItemSpacing.X;
        float totalButtonsWidth = (buttonWidth * buttonFilterCount) + (spacing * (buttonFilterCount - 1));
        ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX(), ImGui.GetWindowContentRegionMax().X - totalButtonsWidth));

        ImGui.BeginGroup();
        {
            if (ImUi.IconButton(_tagMatchAny ? FontAwesomeIcon.ObjectUngroup : FontAwesomeIcon.ObjectGroup, "##TagMatchMode",
                    _tagMatchAny
                        ? "Showing macros with ANY selected tag (click: with ALL of them)"
                        : "Showing macros with ALL selected tags (click: with ANY of them)"))
                _tagMatchAny = !_tagMatchAny;


            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Eraser, "##ClearAllTagsBtn", "Clear filter")) {
                _selectedTags.Clear();
                _filterNoTags = false;
            }
        }
        ImGui.EndGroup();

        ImGui.Separator();
        ImGui.Spacing();

        using (ThemeManager.PushSelectionColors()) {
            if (ImGui.Selectable($"No Tags ({noTagCount})##tag_notag", _filterNoTags)) {
                _selectedTags.Clear();
                _filterNoTags = !_filterNoTags;
            }

            ImGui.Separator();

            for (int i = 0; i < allTags.Count; i++) {
                var tag = allTags[i];
                var isSelected = _selectedTags.Contains(tag);

                if (ImGui.Selectable($"{tag} ({tagCounts.GetValueOrDefault(tag)})##tag_{i}", isSelected, ImGuiSelectableFlags.SpanAllColumns)) {
                    _filterNoTags = false;
                    if (isSelected) _selectedTags.Remove(tag);
                    else _selectedTags.Add(tag);
                }
            }
        }
        ImGui.EndChild();

        ImGui.SameLine();

        var splitterWidth = 6f * ImGuiHelpers.GlobalScale;
        using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, new Vector2(0, 0))) {
            ImGui.InvisibleButton("##MacroTagsSplitter", new Vector2(splitterWidth, -1));
            if (ImGui.IsItemHovered())
                ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);

            if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) {
                _leftPanelWidth += ImGui.GetIO().MouseDelta.X;
                _leftPanelWidth = MathF.Max(minPanelPx, MathF.Min(_leftPanelWidth, maxPanelPx));
            }
        }
    }

    private void DrawRightPanel() {
        ImGui.BeginChild("##MacroList", new Vector2(0, -1), false, ImGuiWindowFlags.HorizontalScrollbar);
        DrawMacrosTableFiltered();
        ImGui.EndChild();
    }
}
