using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Ipc;
using MasterOfPuppets.Resources;
using MasterOfPuppets.Util.ImGuiExt;
using MasterOfPuppets.Util.ImGuiExt.AutoComplete;

namespace MasterOfPuppets;

internal partial class MacroEditorWindow : ThemedWindow {
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly IpcProvider _ipcProvider;
    private readonly MacroManager _macroManager;
    private readonly MacroHandler _macroHandler;
    private readonly WindowManager _windows;
    private WindowManager Windows { get; }
    private Macro MacroItem = new();
    private bool _skipAutoSave = false;
    // the list's macro being edited, by reference (its position changes when the list changes while editing);
    // null for a new macro. _originalName finds it again after a config sync replaced the list's objects.
    private Macro? _original;
    private string _originalName = string.Empty;
    private int SelectedCommandIndex = 0;
    private bool EditingExistingMacro = false;
    // unsaved changes: the macro as last loaded or saved, compared a few times per second
    private string _savedSnapshot = string.Empty;
    private bool _isDirty;
    private long _dirtyCheckedAtMs;
    private bool _closeConfirmed;
    // standalone macro (login macro): not in the macro list, saved through this callback; name is fixed
    private Action<Macro>? _standaloneSave;
    private string TagName = string.Empty;
    // tags created while editing: stay in the tag combo when unchecked, until the editor closes
    private readonly List<string> _createdTags = new();
    // assignments as a checklist instead of combos; every macro opens in the combos
    private bool _assignChecklist;


    private List<string> MacrosTags = new();

    private readonly ImGuiInputTextMultiline InputTextMultiline;
    private readonly ImUi.Dialog _dialog = new("##MacroEditorModalDialog");

    private void RefreshMacrosTags() {
        MacrosTags = _macroManager.GetAllTags().ToList();
    }

    private static readonly string BaseTitle = $"{Plugin.Name} {Language.MacroEditorTitle}";

    public MacroEditorWindow(Configuration config, ConfigSync configSync, IpcProvider ipcProvider, MacroManager macroManager, MacroHandler macroHandler, CompletionIndex completionIndex, WindowManager windows) : base($"{BaseTitle}###MacroEditorWindow") {
        _config = config;
        _configSync = configSync;
        _ipcProvider = ipcProvider;
        _macroManager = macroManager;
        _macroHandler = macroHandler;
        _windows = windows;
        Windows = windows;
        InputTextMultiline = new ImGuiInputTextMultiline(completionIndex);

        Size = ImGuiHelpers.ScaledVector2(980, 720);
        SizeCondition = ImGuiCond.FirstUseEver;
        // SizeCondition = ImGuiCond.Always;
        // Flags = ImGuiWindowFlags.NoResize;
    }

    /// <summary>The list's macro open in the editor (null when closed or for a new macro): the Macros page locks it.</summary>
    public Macro? EditingMacro => IsOpen ? _original : null;

    public override void PreDraw() {
        base.PreDraw();
        RefreshMacrosTags();
        UpdateDirty();
        WindowName = $"{BaseTitle}{(_isDirty ? " *" : string.Empty)}###MacroEditorWindow";
    }

    private void UpdateDirty() {
        var now = Environment.TickCount64;
        if (now - _dirtyCheckedAtMs < 300) return; // serializing every frame is wasteful; 300 ms is plenty for a "*"
        _dirtyCheckedAtMs = now;
        _isDirty = Snapshot(MacroItem) != _savedSnapshot;
    }

    private static string Snapshot(Macro macro) => macro.JsonSerialize();

    private void MarkSaved() {
        _savedSnapshot = Snapshot(MacroItem);
        _isDirty = false;
    }

    public override void OnClose() {
        if (_closeConfirmed) {
            Close();
            return;
        }

        if (!_skipAutoSave && _config.AutoSaveMacro && EditingExistingMacro) {
            if (!SaveMacro()) {
                IsOpen = true;
                return;
            }
            Close();
            return;
        }

        if (Snapshot(MacroItem) != _savedSnapshot) {
            // closed by the X, Escape or Cancel with unsaved changes: ask first
            IsOpen = true;
            _skipAutoSave = false;
            _dialog.Show("Unsaved changes", $"\"{MacroItem.Name}\" has changes that are not saved.", ImUiTone.Warning,
                new ImUi.DialogButton("Save", () => TrySave(ConfirmClose), ImUiTone.Success),
                new ImUi.DialogButton("Discard", ConfirmClose, ImUiTone.Danger),
                new ImUi.DialogButton("Keep editing"));
            return;
        }

        Close();
    }

    private void ConfirmClose() {
        _closeConfirmed = true;
        IsOpen = false;
    }

    private void Close() {
        RessetState();
        base.OnClose();
    }

    private void RessetState() {
        MacroItem = new();
        EditingExistingMacro = false;
        _standaloneSave = null;
        _skipAutoSave = false;
        _closeConfirmed = false;
        _original = null;
        _originalName = string.Empty;
        SelectedCommandIndex = 0;
        TagName = string.Empty;
        _createdTags.Clear();
        _assignChecklist = false;
        MarkSaved();
    }

    /// <summary>
    /// True (and the editor comes to the front) when the open macro has unsaved changes: opening another
    /// one would lose them.
    /// </summary>
    private bool BlockedByUnsavedChanges() {
        if (!IsOpen || Snapshot(MacroItem) == _savedSnapshot) return false;
        BringToFront();
        DalamudApi.ShowNotification($"Save or discard the changes to \"{MacroItem.Name}\" first", NotificationType.Warning, 4000);
        return true;
    }

    /// <summary>Opens the macro at <paramref name="macroIndex"/>, unless the open one has unsaved changes.</summary>
    public void EditMacro(int macroIndex) {
        if (BlockedByUnsavedChanges()) return;
        RessetState();

        _original = _macroManager.GetMacroByIndex(macroIndex);
        _originalName = _original.Name;
        MacroItem = _original.Clone();
        EditingExistingMacro = true;
        MarkSaved();

        IsOpen = true;
        BringToFront();
    }

    /// <summary>Edits a macro that is not part of the macro list (e.g. the login macro). Saving calls <paramref name="onSave"/> with a copy.</summary>
    public void EditStandaloneMacro(Macro macro, Action<Macro> onSave) {
        RessetState();

        MacroItem = macro.Clone();
        _standaloneSave = onSave;
        EditingExistingMacro = true;
        MarkSaved();

        IsOpen = true;
        BringToFront();
    }

    public void AddNewMacro() {
        if (BlockedByUnsavedChanges()) return;
        RessetState();
        IsOpen = true;
        BringToFront();
    }

    /// <summary>
    /// Saves after checking the macro (<see cref="MacroValidator"/>). With problems, asks first; runs
    /// <paramref name="onSaved"/> once saved.
    /// </summary>
    private void TrySave(Action? onSaved = null) {
        var problems = MacroValidator.Validate(MacroItem, IsKnownCommand);
        if (problems.Count == 0) {
            if (SaveMacro()) onSaved?.Invoke();
            return;
        }

        var shown = string.Join("\n", problems.Take(10)) + (problems.Count > 10 ? $"\n... and {problems.Count - 10} more" : string.Empty);
        _dialog.Show("Check the macro", shown, ImUiTone.Warning,
            new ImUi.DialogButton("Save anyway", () => { if (SaveMacro()) onSaved?.Invoke(); }, ImUiTone.Warning),
            new ImUi.DialogButton("Keep editing"));
    }

    private bool IsKnownCommand(string name) =>
        _macroHandler.IsMacroCommand(name) || DalamudApi.CommandManager.Commands.ContainsKey($"/{name}");

    private bool SaveMacro() {
        if (_standaloneSave != null) {
            MacroItem.SanitizeMacroVariablesText();
            _standaloneSave(MacroItem.Clone());
            DalamudApi.ShowNotification($"{MacroItem.Name} macro saved", NotificationType.Success, 5000);
            MarkSaved();
            return true;
        }

        // find the macro again: by reference, or by its name if a config sync replaced the list's objects
        var index = _original == null ? -1 : _macroManager.IndexOf(_original);
        if (index < 0 && _original != null) {
            index = _macroManager.ContainsMacroName(_originalName) ? _macroManager.FindMacroIndex(_originalName) : -1;
        }

        try {
            if (index < 0) {
                _macroManager.AddMacro(MacroItem);
                DalamudApi.ShowNotification(_original == null ? "Macro saved" : "The macro was deleted meanwhile: saved as a new macro",
                    _original == null ? NotificationType.Success : NotificationType.Warning, 5000);
            } else {
                _macroManager.UpdateMacro(index, MacroItem);
                DalamudApi.ShowNotification("Macro updated", NotificationType.Success, 5000);
            }
        } catch (Exception error) {
            _dialog.Show("Error", error.Message, ImUiTone.Danger);
            return false;
        }

        // the saved object now lives in the list: keep editing a copy of it
        _original = MacroItem;
        _originalName = MacroItem.Name;
        MacroItem = _original.Clone();
        EditingExistingMacro = true;
        MarkSaved();
        return true;
    }

    public override void Draw() {
        _dialog.Draw();
        HandleShortcuts();

        DrawHeader();
        DrawMainArea();

        // opened from the sidebar or the empty state (child windows): the popup must open in this ID scope
        if (_openGenerator) {
            ImGui.OpenPopup("Generate Commands##MacroCommandGenerator");
            _openGenerator = false;
        }
        DrawMacroCommandGeneratorModal();
    }

    private void HandleShortcuts() {
        if (_dialog.IsOpen || !ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows)) return;
        var io = ImGui.GetIO();
        if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.S, false))
            TrySave(); // keeps the editor open
    }

    // Layout: [commands sidebar] | [selected command] | [macro sidebar]. Both sidebars resize with a
    // splitter and collapse to a narrow strip; widths and collapsed state are this client's (NoSync).
    private const float MinCommandsWidth = 140f, MinDetailsWidth = 220f, MinCenterWidth = 260f;

    private static float Scale => ImGuiHelpers.GlobalScale;

    private static float CollapsedStripWidth => ImGui.GetFrameHeight() * 1.4f + ImGui.GetStyle().WindowPadding.X * 2;

    private void DrawMainArea() {
        var avail = ImGui.GetContentRegionAvail();
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var splitterWidth = 6f * Scale;

        var leftCollapsed = _config.MacroEditorCommandsCollapsed;
        var rightCollapsed = _config.MacroEditorDetailsCollapsed;
        var leftWidth = leftCollapsed ? CollapsedStripWidth : _config.MacroEditorCommandsWidth * Scale;
        var rightWidth = rightCollapsed ? CollapsedStripWidth : _config.MacroEditorDetailsWidth * Scale;

        // keep room for the center on a narrow window: shrink the sidebars, not below their minimum
        var fixedParts = (leftCollapsed ? 0 : splitterWidth + spacing) + (rightCollapsed ? 0 : splitterWidth + spacing) + spacing * 2;
        var overflow = leftWidth + rightWidth + MinCenterWidth * Scale + fixedParts - avail.X;
        if (overflow > 0 && !rightCollapsed) {
            var cut = MathF.Max(0, MathF.Min(overflow, rightWidth - MinDetailsWidth * Scale));
            rightWidth -= cut;
            overflow -= cut;
        }
        if (overflow > 0 && !leftCollapsed)
            leftWidth -= MathF.Max(0, MathF.Min(overflow, leftWidth - MinCommandsWidth * Scale));

        using (ImRaii.Child("##MacroEditorCommands", new Vector2(leftWidth, 0), true)) {
            if (leftCollapsed) DrawCommandsStrip();
            else DrawCommandsSidebar();
        }

        ImGui.SameLine();
        if (!leftCollapsed) {
            if (Splitter("##CommandsSplitter", splitterWidth, ImGui.GetIO().MouseDelta.X, out var delta))
                _config.MacroEditorCommandsWidth = MathF.Max(MinCommandsWidth, leftWidth / Scale + delta / Scale);
            ImGui.SameLine();
        }

        var centerWidth = ImGui.GetContentRegionAvail().X - rightWidth - (rightCollapsed ? 0 : splitterWidth + spacing) - spacing;
        using (ImRaii.Child("##MacroEditorCommand", new Vector2(MathF.Max(1, centerWidth), 0), false)) {
            DrawSelectedCommand();
        }

        ImGui.SameLine();
        if (!rightCollapsed) {
            if (Splitter("##DetailsSplitter", splitterWidth, -ImGui.GetIO().MouseDelta.X, out var delta))
                _config.MacroEditorDetailsWidth = MathF.Max(MinDetailsWidth, rightWidth / Scale + delta / Scale);
            ImGui.SameLine();
        }

        using (ImRaii.Child("##MacroEditorMacro", new Vector2(rightWidth, 0), true)) {
            if (rightCollapsed) DrawDetailsStrip();
            else DrawDetailsSidebar();
        }
    }

    /// <summary>Vertical drag handle. True while dragged (<paramref name="delta"/> = width change); saves the layout on release.</summary>
    private bool Splitter(string id, float width, float dragDelta, out float delta) {
        delta = 0;
        using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, Vector2.Zero))
            ImGui.InvisibleButton(id, new Vector2(width, -1));
        if (ImGui.IsItemHovered() || ImGui.IsItemActive())
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);
        if (ImGui.IsItemDeactivated())
            _configSync.Save(); // once per drag, not every frame
        if (!ImGui.IsItemActive() || !ImGui.IsMouseDragging(ImGuiMouseButton.Left)) return false;
        delta = dragDelta;
        return delta != 0;
    }

    private void SetCommandsCollapsed(bool collapsed) {
        _config.MacroEditorCommandsCollapsed = collapsed;
        _configSync.Save();
    }

    private void SetDetailsCollapsed(bool collapsed) {
        _config.MacroEditorDetailsCollapsed = collapsed;
        _configSync.Save();
    }

    /// <summary>Muted upper-case title with a button aligned to the right of the panel.</summary>
    private static bool PanelHeader(string title, FontAwesomeIcon icon, string id, string tooltip) {
        ImGui.AlignTextToFramePadding();
        ImUi.TextMuted(title);
        ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX(), ImGui.GetContentRegionMax().X - ImUi.GetIconButtonWidth(icon)));
        return ImUi.IconButton(icon, id, tooltip);
    }

    #region Macro sidebar (right)

    private void DrawDetailsStrip() {
        if (ImUi.IconButton(FontAwesomeIcon.ChevronLeft, "##ExpandDetails", "Show the macro panel (appearance, tags, variables)"))
            SetDetailsCollapsed(false);
    }

    private void DrawDetailsSidebar() {
        if (PanelHeader("MACRO", FontAwesomeIcon.ChevronRight, "##CollapseDetails", "Hide this panel"))
            SetDetailsCollapsed(true);
        ImGui.Separator();

        if (ImUi.Section("Appearance##MacroEditorAppearance", defaultOpen: true)) {
            DrawIconColorPicker();
        }

        if (_standaloneSave == null && ImUi.Section("Tags##MacroEditorTags", MacroItem.Tags.Count, defaultOpen: true)) {
            DrawTagsSelector();
        }

        if (ImUi.Section("Macro Variables##MacroEditorVariables", defaultOpen: false)) {
            DrawMacroVariables();
        }
    }

    #endregion

    private void DrawMacroVariables() {
        ImGui.Text(Language.MacroVariablesLabel);
        ImGui.SameLine();
        ImUi.HelpMarker("""
            * Macro variables can be overridden by action variables
            Variables usage:
            $name = "Character Name"
            $time = 0.5
            /moptarget "$name"
            /mopwait $time
            """);
        ImGui.InputTextMultiline("##MacroVariablesInput", ref MacroItem.Variables, size: new Vector2(-1, 250));
        if (ImGui.Button("Apply to Running Macro##ApplyLiveMacroVariables")) {
            var variables = Command.ExtractVariables(Command.PreprocessLines(MacroItem.Variables));
            if (variables.Count == 0) {
                DalamudApi.ShowNotification("No valid macro variables to apply", NotificationType.Warning, 3000);
            } else {
                _ipcProvider.UpdateMacroVariables(variables);
                DalamudApi.ShowNotification("Macro variables sent to running macros", NotificationType.Success, 3000);
            }
        }
        ImUi.ToolTip("Updates the active macro and loop macro on all connected clients. The next action uses the new values.");
        ImGui.Spacing();
        ImGui.Spacing();
    }

    private void DrawIconColorPicker() {
        // color / icon
        ImGui.BeginGroup();
        {
            ImGui.Spacing();
            ImGui.Text(Language.MacroColorLabel);
            ImGui.PushItemWidth(250);

            MacroItem.Color = ImGuiComponents.ColorPickerWithPalette(1, "##MacroColorInput", MacroItem.Color);
            // ImGui.ColorEdit4("##MacroColorInput", ref MacroItem.Color, ImGuiColorEditFlags.NoAlpha | ImGuiColorEditFlags.NoLabel);
            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Undo, "##ResetMacroColorBtn", "Reset")) {
                MacroItem.Color = Style.Colors.White;
            }
            ImGui.PopItemWidth();
        }
        ImGui.EndGroup();

        ImGui.SameLine();
        ImGuiHelpers.ScaledDummy(10);
        ImGui.SameLine();

        ImGui.BeginGroup();
        {
            DrawMacroIconPicker();
            ImUi.ToolTip($"Click to select icon");
        }
        ImGui.EndGroup();
        ImGui.Spacing();
        ImGui.Spacing();
    }

    /// <summary>
    /// Create a tag with the name field (Enter or the button; it is checked right away), and check or uncheck any
    /// tag with the multi-select combo: the tags of every macro, the ones created here and the macro's own.
    /// </summary>
    private void DrawTagsSelector() {
        ImGui.SetNextItemWidth(-ImGui.CalcTextSize("Add").X - ImGui.GetStyle().FramePadding.X * 2 - ImGui.GetStyle().ItemSpacing.X);
        var enter = ImGui.InputTextWithHint("##TagNameInput", "New tag", ref TagName, 64, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.SameLine();
        using (ImRaii.Disabled(string.IsNullOrWhiteSpace(TagName))) {
            if ((ImGui.Button("Add##AddTagBtn") || enter) && !string.IsNullOrWhiteSpace(TagName)) {
                var tag = TagName.Trim();
                MacroItem.Tags.AddUnique(tag);
                if (!MacrosTags.Contains(tag)) _createdTags.AddUnique(tag);
                TagName = string.Empty;
                if (enter) ImGui.SetKeyboardFocusHere(-1);
            }
        }
        ImUi.ToolTip("Create a tag and add it to this macro");

        var tags = MacrosTags.Concat(_createdTags).Concat(MacroItem.Tags).Distinct().ToList();
        var options = tags.Select(tag => new ImUi.MultiComboOption(tag, MacroItem.Tags.Contains(tag))).ToList();
        ImGui.SetNextItemWidth(-1);
        foreach (var index in ImUi.MultiSearchCombo("##MacroTagsSelectList", options,
                     tags.Count == 0 ? "No tag yet" : "No tag", searchHint: "Search tags...", showAll: false)) {
            if (options[index].Checked) MacroItem.Tags.Remove(tags[index]);
            else MacroItem.Tags.AddUnique(tags[index]);
        }
        ImGui.Spacing();
    }

    private void DrawHeader() {
        ImGui.AlignTextToFramePadding();
        ImGui.Text(Language.MacroNameLabel);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(260 * Scale);
        using (ImRaii.Disabled(_standaloneSave != null))
            ImGui.InputText("##MacroNameInput", ref MacroItem.Name);

        ImGui.SameLine();
        if (ImUi.IconButtonStyled(FontAwesomeIcon.Save, ImUiTone.Success, "##SaveMacroBtn", $"{Language.SaveMacroBtn} and close (Ctrl+S saves and keeps editing)")) {
            TrySave(ConfirmClose); // ConfirmClose: already saved, OnClose must not save (and notify) again
        }

        ImGui.SameLine();
        if (ImUi.ButtonStyled("Cancel##CancelSaveBtn", ImUiTone.Danger)) {
            _skipAutoSave = true; // no auto save: OnClose asks when there are unsaved changes
            this.IsOpen = false;
        }
        ImUi.ToolTip("Close without saving (asks when there are unsaved changes)");

        ImGui.SameLine();
        var autoSaveMacro = _config.AutoSaveMacro;
        if (ImGui.Checkbox(Language.SettingsWindowAutoSaveMacro, ref autoSaveMacro)) {
            _config.AutoSaveMacro = autoSaveMacro;
            _configSync.Save();
        }

        // right: help and characters pages
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var rightWidth = ImUi.GetIconButtonWidth(FontAwesomeIcon.Question) + ImUi.GetIconButtonWidth(FontAwesomeIcon.Users) + spacing;
        ImGui.SameLine();
        ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX(), ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - rightWidth));
        if (ImUi.IconButton(FontAwesomeIcon.Question, "##ShowHelpWindowBtn", Language.ShowMacroHelpBtn)) {
            _windows.OpenPage(Pages.Help);
        }
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Users, "##ShowCharactersBtn", Language.ShowCharactersBtn)) {
            _windows.OpenPage(Pages.Characters);
        }

        ImGui.Spacing();
    }

    #region Commands sidebar (left)

    // the generator modal lives in the window's ID scope (Draw); the sidebar is a child window, so it only asks
    private bool _openGenerator;

    private void DrawCommandsStrip() {
        if (ImUi.IconButton(FontAwesomeIcon.ChevronRight, "##ExpandCommands", "Show the command list"))
            SetCommandsCollapsed(false);

        // command numbers only, to switch command while collapsed
        for (var i = 0; i < MacroItem.Commands.Count; i++) {
            using (ThemeManager.PushSelectionColors(i == SelectedCommandIndex)) {
                if (ImGui.Selectable($"{i + 1}##StripCommand_{i}", i == SelectedCommandIndex))
                    SelectedCommandIndex = i;
            }
            ImUi.ToolTip(CommandLabel(i));
        }
    }

    private unsafe void DrawCommandsSidebar() {
        if (PanelHeader("COMMANDS", FontAwesomeIcon.ChevronLeft, "##CollapseCommands", "Hide this panel"))
            SetCommandsCollapsed(true);

        if (ImUi.IconButtonStyled(FontAwesomeIcon.Plus, ImUiTone.Success, "##AddCommandBtn", "Add Command"))
            AddCommand();
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.PersonWalkingArrowRight, "##GenerateCommandsBtn", "Generate Commands"))
            _openGenerator = true;
        ImGui.SameLine();
        ImUi.HelpMarker("""
        Start by adding characters to the list, then add commands and assign them to the characters or groups.
        After that, set the actions they should perform.
        Drag to reorder, right click a command for more.
        """);
        ImGui.Separator();

        // new macro: nothing to edit yet
        if (MacroItem.Commands == null || MacroItem.Commands.Count == 0) {
            ImUi.TextMuted("No command yet.");
            return;
        }

        // removals and duplicates wait for the end of the loop: changing the list mid-loop skipped the next item
        int removeIndex = -1, duplicateIndex = -1;

        for (var commandIndex = 0; commandIndex < MacroItem.Commands.Count; commandIndex++) {
            if (ImUi.IconButton(FontAwesomeIcon.Trash, $"##RemoveCommand_{commandIndex}", Language.CtrlGuardProceedInstructionTooltip)) {
                if (ImGui.GetIO().KeyCtrl)
                    removeIndex = commandIndex;
            }

            ImGui.SameLine();

            bool isSelected = SelectedCommandIndex == commandIndex;

            string label = CommandLabel(commandIndex);
            using (ThemeManager.PushSelectionColors(isSelected)) {
                if (ImGui.Selectable($"{label}##Command_{commandIndex}", isSelected)) {
                    SelectedCommandIndex = commandIndex;
                }
                ImUi.ToolTip($"{CommandTooltip(commandIndex)}\n\nDrag to reorder, right click for more");
            }

            // same bordered look as the other context menus (Macros page)
            using (ImRaii.PushColor(ImGuiCol.Border, Style.Components.TooltipBorderColor))
            using (ImRaii.PushStyle(ImGuiStyleVar.PopupBorderSize, 1)) {
                if (ImGui.BeginPopupContextItem($"##CommandContext_{commandIndex}")) {
                    if (ImGui.MenuItem("Duplicate")) duplicateIndex = commandIndex;
                    if (ImGui.MenuItem("Run on this client")) RunCommandHere(commandIndex);
                    ImGui.EndPopup();
                }
            }

            if (ImGui.BeginDragDropSource()) {
                ImGui.SetDragDropPayload("DND_COMMAND_LIST", new ReadOnlySpan<byte>(&commandIndex, sizeof(int)), ImGuiCond.None);
                ImGui.Button(label);
                ImGui.EndDragDropSource();
            }

            using (ImRaii.PushColor(ImGuiCol.DragDropTarget, Style.Components.DragDropTarget)) {
                if (ImGui.BeginDragDropTarget()) {
                    ImGuiPayloadPtr dragDropPayload = ImGui.AcceptDragDropPayload("DND_COMMAND_LIST");
                    if (!dragDropPayload.IsNull && dragDropPayload.IsDelivery()) {
                        int originalIndex = *(int*)dragDropPayload.Data;
                        if (originalIndex != commandIndex) {
                            MacroItem.Commands.MoveItemToIndex(originalIndex, commandIndex);
                            SelectedCommandIndex = commandIndex;
                        }
                    }
                    ImGui.EndDragDropTarget();
                }
            }
        }

        if (duplicateIndex >= 0) {
            MacroItem.Commands.Insert(duplicateIndex + 1, MacroItem.Commands[duplicateIndex].Clone());
            SelectedCommandIndex = duplicateIndex + 1;
        }
        if (removeIndex >= 0) {
            MacroItem.Commands.RemoveAt(removeIndex);
            // keep the same command selected, or the one now at its place
            if (SelectedCommandIndex > removeIndex || SelectedCommandIndex >= MacroItem.Commands.Count)
                SelectedCommandIndex = Math.Max(0, SelectedCommandIndex - 1);
        }
    }

    #endregion

    private void AddCommand() {
        MacroItem.Commands.Add(new Command { Cids = new(), Actions = "" });
        SelectedCommandIndex = MacroItem.Commands.Count - 1;
    }

    /// <summary>"1 · Name", "2 · Group", "3 · Name +2" or "4 · (nobody)": who runs the command.</summary>
    private string CommandLabel(int commandIndex) {
        var command = MacroItem.Commands[commandIndex];
        var names = command.Cids
            .Select(cid => _config.Characters.FirstOrDefault(c => c.Cid == cid)?.Name ?? "?")
            .Concat(command.GroupIds)
            .ToList();
        var who = names.Count switch {
            0 => "(nobody)",
            1 => names[0],
            _ => $"{names[0]} +{names.Count - 1}",
        };
        return $"{commandIndex + 1} · {who}";
    }

    private string CommandTooltip(int commandIndex) {
        var command = MacroItem.Commands[commandIndex];
        var lines = Command.PreprocessLines(command.Actions ?? string.Empty);
        var actions = lines.Count == 0
            ? "(no actions)"
            : string.Join("\n", lines.Take(5)) + (lines.Count > 5 ? $"\n... {lines.Count - 5} more" : string.Empty);
        return $"Characters: {command.Cids.Count}, groups: {command.GroupIds.Count}\n{actions}";
    }

    /// <summary>Runs one command of the macro being edited on this client only, as this character, with the macro's variables.</summary>
    private void RunCommandHere(int commandIndex) {
        var command = MacroItem.Commands[commandIndex].Clone();
        command.Cids = [DalamudApi.PlayerState.ContentId];
        command.GroupIds = [];
        var test = new Macro {
            Name = $"{MacroItem.Name} · command {commandIndex + 1} (test)",
            Variables = MacroItem.Variables,
            Commands = [command],
        };
        if (!_macroHandler.ExecuteMacro(test))
            DalamudApi.ShowNotification("This command has no actions to run", NotificationType.Warning, 4000);
    }

    #region Selected command (center)

    private void DrawSelectedCommand() {
        if (MacroItem.Commands == null || MacroItem.Commands.Count == 0) {
            ImGui.Spacing();
            ImUi.TextMuted("This macro has no command yet.");
            ImUi.TextMuted("A command is a list of actions run by the characters or groups assigned to it.");
            ImGui.Spacing();
            if (ImUi.ButtonStyled("Add a command##EmptyAddCommand", ImUiTone.Success))
                AddCommand();
            ImGui.SameLine();
            if (ImGui.Button("Generate commands...##EmptyGenerate"))
                _openGenerator = true;
            return;
        }

        if (!MacroItem.Commands.IndexExists(SelectedCommandIndex))
            SelectedCommandIndex = MacroItem.Commands.Count - 1;
        var commandIndex = SelectedCommandIndex;

        ImUi.DrawColoredBanner($"COMMAND {CommandLabel(commandIndex)}", ThemeManager.Resolve(ImGuiCol.Header, Style.Components.ButtonBlueHovered));
        ImGui.Spacing();

        DrawAssignments(commandIndex);

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        DrawCommandEditor(commandIndex);
    }

    private const ImUiTone CharacterTone = ImUiTone.Info;  // blue
    private const ImUiTone GroupTone = ImUiTone.Success;   // green: Primary follows the theme header color and looked washed out
    private string _assignFilter = string.Empty;

    /// <summary>
    /// Who runs the command, in a collapsible section. Two views: two multi-select combos (compact) or a
    /// checklist of every character and group (everything visible at once). Collapsed, a one-line summary stays visible.
    /// </summary>
    private void DrawAssignments(int commandIndex) {
        var command = MacroItem.Commands[commandIndex];
        var open = ImUi.Section("Assignments##MacroEditorAssignments", command.Cids.Count + command.GroupIds.Count);
        if (!open) {
            ImUi.TextMuted(AssignmentSummary(command));
            return;
        }

        // view switch, right-aligned
        var checklist = _assignChecklist;
        var icon = checklist ? FontAwesomeIcon.CaretSquareDown : FontAwesomeIcon.ListUl;
        ImGui.AlignTextToFramePadding();
        ImUi.TextMuted($"{command.Cids.Count} character(s), {command.GroupIds.Count} group(s)");
        ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX(), ImGui.GetContentRegionMax().X - ImUi.GetIconButtonWidth(icon)));
        if (ImUi.IconButton(icon, "##AssignView", checklist ? "Show as combos" : "Show as a checklist of every character and group")) {
            _assignChecklist = !checklist;
        }

        if (checklist)
            DrawAssignChecklist(commandIndex);
        else
            DrawAssignCombos(commandIndex);
    }

    /// <summary>"Ana, Bia +3 · Healers": who runs the command, on one line.</summary>
    private string AssignmentSummary(Command command) {
        static string Few(List<string> names) => names.Count switch {
            0 => string.Empty,
            <= 3 => string.Join(", ", names),
            _ => $"{string.Join(", ", names.Take(3))} +{names.Count - 3}",
        };
        var chars = Few(command.Cids.Select(cid => _config.Characters.FirstOrDefault(c => c.Cid == cid)?.Name ?? "?").ToList());
        var groups = Few(command.GroupIds);
        var parts = new[] { chars, groups }.Where(p => p.Length > 0).ToList();
        return parts.Count == 0 ? "Nobody runs this command yet" : string.Join("  ·  ", parts);
    }

    /// <summary>
    /// Characters a character runs, by command number, for the commands other than <paramref name="commandIndex"/>
    /// (a character runs one command of a macro).
    /// </summary>
    private Dictionary<ulong, int> CharactersUsedElsewhere(int commandIndex) {
        var usedBy = new Dictionary<ulong, int>();
        for (var c = 0; c < MacroItem.Commands.Count; c++) {
            if (c == commandIndex) continue;
            foreach (var cid in MacroItem.Commands[c].Cids)
                usedBy.TryAdd(cid, c + 1);
        }
        return usedBy;
    }

    #region Combos view

    private void DrawAssignCombos(int commandIndex) {
        var command = MacroItem.Commands[commandIndex];
        var usedBy = CharactersUsedElsewhere(commandIndex);
        var labelWidth = MathF.Max(ImGui.CalcTextSize("CHARACTERS").X, ImGui.CalcTextSize("GROUPS").X) + ImGui.GetStyle().ItemSpacing.X * 2;

        // characters: every character, then assigned CIDs no longer in the list (checked, so they can be removed)
        var characterCids = new List<ulong>();
        var characterOptions = new List<ImUi.MultiComboOption>();
        foreach (var character in _config.Characters) {
            var on = command.Cids.Contains(character.Cid);
            var reason = !on && usedBy.TryGetValue(character.Cid, out var n) ? $"Runs command {n} of this macro" : null;
            characterCids.Add(character.Cid);
            characterOptions.Add(new ImUi.MultiComboOption(character.Name, on, reason));
        }
        foreach (var cid in command.Cids.Where(cid => _config.Characters.All(c => c.Cid != cid))) {
            characterCids.Add(cid);
            characterOptions.Add(new ImUi.MultiComboOption($"Unknown ({cid})", true,
                Tooltip: "Not in the character list anymore. Uncheck to remove it"));
        }

        DrawAssignComboLabel("CHARACTERS", "Characters that run this command's actions", CharacterTone, labelWidth);
        ImGui.SetNextItemWidth(-1);
        var toggled = ImUi.MultiSearchCombo($"##AssignChars_{commandIndex}", characterOptions,
            _config.Characters.Count == 0 ? "No character yet" : "Nobody", searchHint: "Search characters...");
        foreach (var index in toggled) {
            var cid = characterCids[index];
            if (characterOptions[index].Checked) command.Cids.Remove(cid);
            else command.Cids.AddUnique(cid);
        }

        // groups: every group, then assigned names that no longer exist
        var groupNames = new List<string>();
        var groupOptions = new List<ImUi.MultiComboOption>();
        foreach (var group in _config.CidsGroups) {
            groupNames.Add(group.Name);
            groupOptions.Add(new ImUi.MultiComboOption(group.Name, command.GroupIds.Contains(group.Name),
                Tooltip: $"{group.Cids.Count} character(s)"));
        }
        foreach (var name in command.GroupIds.Where(name => _config.CidsGroups.All(g => g.Name != name))) {
            groupNames.Add(name);
            groupOptions.Add(new ImUi.MultiComboOption($"Unknown ({name})", true,
                Tooltip: "This group does not exist anymore. Uncheck to remove it"));
        }

        DrawAssignComboLabel("GROUPS",
            "Groups of characters that run this command's actions. Adding or removing a character in a group updates every macro using it",
            GroupTone, labelWidth);
        ImGui.SetNextItemWidth(-1);
        toggled = ImUi.MultiSearchCombo($"##AssignGroups_{commandIndex}", groupOptions,
            _config.CidsGroups.Count == 0 ? "No group yet (create groups on the Characters page)" : "None", searchHint: "Search groups...");
        foreach (var index in toggled) {
            var name = groupNames[index];
            if (groupOptions[index].Checked) command.GroupIds.Remove(name);
            else command.GroupIds.AddUnique(name);
        }
    }

    private static void DrawAssignComboLabel(string text, string tooltip, ImUiTone tone, float width) {
        ImGui.AlignTextToFramePadding();
        using (ImRaii.PushColor(ImGuiCol.Text, ImUi.ToneColor(tone)))
            ImGui.Text(text);
        ImUi.ToolTip(tooltip);
        ImGui.SameLine(width);
    }

    #endregion

    #region Checklist view

    /// <summary>
    /// Every character and group as a checkbox, in columns, with a filter. A character used by another command
    /// is shown disabled with that command's number (a character runs one command of a macro).
    /// </summary>
    private void DrawAssignChecklist(int commandIndex) {
        var command = MacroItem.Commands[commandIndex];
        var usedBy = CharactersUsedElsewhere(commandIndex);

        ImGui.SetNextItemWidth(MathF.Min(240 * Scale, ImGui.GetContentRegionAvail().X));
        ImGui.InputTextWithHint("##AssignFilter", "Filter characters and groups", ref _assignFilter, 64);
        var filter = _assignFilter.Trim();
        bool Shown(string name) => filter.Length == 0 || name.Contains(filter, StringComparison.OrdinalIgnoreCase);

        var characters = _config.Characters.Where(c => Shown(c.Name)).ToList();
        // assigned CIDs that are no longer in the character list stay visible, so they can be removed
        var unknown = command.Cids.Where(cid => _config.Characters.All(c => c.Cid != cid)).ToList();
        var groups = _config.CidsGroups.Where(g => Shown(g.Name)).ToList();
        var unknownGroups = command.GroupIds.Where(name => _config.CidsGroups.All(g => g.Name != name)).ToList();

        var columns = Math.Max(1, (int)(ImGui.GetContentRegionAvail().X / (170 * Scale)));
        var rows = (characters.Count + unknown.Count + columns - 1) / columns + (groups.Count + unknownGroups.Count + columns - 1) / columns + 2;
        var rowHeight = ImGui.GetFrameHeightWithSpacing();
        var height = Math.Min(rows, 8) * rowHeight + ImGui.GetStyle().WindowPadding.Y * 2;

        using var box = ImRaii.Child("##AssignChecklist", new Vector2(-1, height), true);
        if (!box) return;

        ImUi.SectionLabel($"Characters {command.Cids.Count}", CharacterTone);
        if (characters.Count + unknown.Count == 0) {
            ImUi.TextMuted(filter.Length > 0 ? "No match" : "No character yet");
        } else if (ImGui.BeginTable("##AssignChars", columns, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoSavedSettings)) {
            foreach (var character in characters) {
                ImGui.TableNextColumn();
                var on = command.Cids.Contains(character.Cid);
                var otherCommand = !on && usedBy.TryGetValue(character.Cid, out var n) ? n : 0;
                using (ImRaii.Disabled(otherCommand > 0)) {
                    if (ImGui.Checkbox($"{character.Name}##AssignChar_{character.Cid}", ref on)) {
                        if (on) command.Cids.AddUnique(character.Cid);
                        else command.Cids.Remove(character.Cid);
                    }
                }
                if (otherCommand > 0)
                    ImUi.ToolTip($"Runs command {otherCommand} of this macro");
            }
            foreach (var cid in unknown) {
                ImGui.TableNextColumn();
                var on = true;
                if (ImGui.Checkbox($"Unknown ({cid})##AssignChar_{cid}", ref on) && !on)
                    command.Cids.Remove(cid);
                ImUi.ToolTip("Not in the character list anymore. Uncheck to remove it");
            }
            ImGui.EndTable();
        }

        ImGui.Spacing();
        ImUi.SectionLabel($"Groups {command.GroupIds.Count}", GroupTone);
        if (groups.Count + unknownGroups.Count == 0) {
            ImUi.TextMuted(filter.Length > 0 ? "No match" : "No group yet (create groups on the Characters page)");
        } else if (ImGui.BeginTable("##AssignGroups", columns, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoSavedSettings)) {
            foreach (var group in groups) {
                ImGui.TableNextColumn();
                var on = command.GroupIds.Contains(group.Name);
                if (ImGui.Checkbox($"{group.Name}##AssignGroup_{group.Name}", ref on)) {
                    if (on) command.GroupIds.AddUnique(group.Name);
                    else command.GroupIds.Remove(group.Name);
                }
                ImUi.ToolTip($"{group.Cids.Count} character(s)");
            }
            foreach (var name in unknownGroups) {
                ImGui.TableNextColumn();
                var on = true;
                if (ImGui.Checkbox($"Unknown ({name})##AssignGroup_{name}", ref on) && !on)
                    command.GroupIds.Remove(name);
                ImUi.ToolTip("This group does not exist anymore. Uncheck to remove it");
            }
            ImGui.EndTable();
        }
    }

    #endregion

    private void DrawCommandEditor(int commandIndex) {
        ImGui.AlignTextToFramePadding();
        ImGui.Text(Language.ActionsTitle);
        ImUi.HelpMarker("""
            Press TAB to autocomplete
            Use # for line comment (macro ignore line)
            """);

        ImGui.SameLine();
        ImGuiHelpers.ScaledDummy(12, 0);
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Crosshairs, "##CopyTargetNameBtn", "Copy Target Name")) {
            ImGui.SetClipboardText($"\"{GameTargetManager.GetTargetName()}\"");
        }
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.PersonArrowDownToLine, "##CopyTargetPositionBtn", "Copy Target Offset Position")) {
            var offset = GameTargetManager.GetTargetOffsetFromMe();
            string commandPosition = $"{offset.X.ToString(CultureInfo.InvariantCulture)} {offset.Y.ToString(CultureInfo.InvariantCulture)} {offset.Z.ToString(CultureInfo.InvariantCulture)}";
            ImGui.SetClipboardText(commandPosition);
        }
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Play, "##RunCommandHereBtn", "Run this command on this client (test). Stop it in the Macro Queue window"))
            RunCommandHere(commandIndex);

        // the actions fill the rest of the height (at least a few lines on a short window)
        var size = new Vector2(
            ImGui.GetContentRegionAvail().X,
            MathF.Max(ImGui.GetTextLineHeight() * 6, ImGui.GetContentRegionAvail().Y - ImGui.GetStyle().ItemSpacing.Y));
        InputTextMultiline.Draw(
            $"##InputActionCommand_{commandIndex}",
            ref MacroItem.Commands[commandIndex].Actions,
            ushort.MaxValue,
            size,
            ImGuiInputTextFlags.None);
    }

    #endregion

    private void DrawMacroIconPicker() {
        ImGui.Text(Language.MacroIconLabel);
        var iconSize = ImGuiHelpers.ScaledVector2(30, 30);

        var drawList = ImGui.GetWindowDrawList();
        Vector2 pos = ImGui.GetCursorScreenPos();

        DalamudApi.TextureProvider.DrawIcon(MacroItem.IconId, iconSize);
        uint borderColor = ImGui.ColorConvertFloat4ToU32(Style.Components.TooltipBorderColor);
        float thickness = 1f;
        drawList.AddRect(pos, pos + iconSize, borderColor, 0f, ImDrawFlags.None, thickness);

        if (ImGui.IsItemClicked()) {
            Windows.Get<IconPickerDialogWindow>().Open(MacroItem.IconId, (selectedIconId) => {
                MacroItem.IconId = selectedIconId;
                // DalamudApi.PluginLog.Debug($"selectedIconId: {selectedIconId}");
            });
        }
    }
}
