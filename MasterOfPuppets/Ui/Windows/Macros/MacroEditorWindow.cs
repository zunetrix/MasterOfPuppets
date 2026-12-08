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
    private string TagSelected = string.Empty;
    private string CharSelected = string.Empty;
    private string GroupSelected = string.Empty;
    private uint _inputLines = 15;
    private float _rightPanelWidth = 320f;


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

        Size = ImGuiHelpers.ScaledVector2(650, 730);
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
        TagSelected = string.Empty;
        CharSelected = string.Empty;
        GroupSelected = string.Empty;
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

        ImGui.BeginGroup();
        DrawHeader();
        ImGui.EndGroup();

        DrawMainArea();
    }

    private void HandleShortcuts() {
        if (_dialog.IsOpen || !ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows)) return;
        var io = ImGui.GetIO();
        if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.S, false))
            TrySave(); // keeps the editor open
    }

    private void DrawMainArea() {
        var contentAvail = ImGui.GetContentRegionAvail();
        var splitterWidth = 6f * ImGuiHelpers.GlobalScale;
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var minRightPx = 250f * ImGuiHelpers.GlobalScale;
        var maxRightPx = MathF.Max(minRightPx, contentAvail.X - 200f * ImGuiHelpers.GlobalScale);
        _rightPanelWidth = MathF.Max(minRightPx, MathF.Min(_rightPanelWidth, maxRightPx));
        var leftPanelWidth = contentAvail.X - _rightPanelWidth - splitterWidth - spacing * 2f;

        using (ImRaii.Child("##MacroEditorMain", new Vector2(0, 0), false)) {

            using (ImRaii.Child("##MacroEditorLeftPanel", new Vector2(leftPanelWidth, 0), false)) {
                DrawCommandList();
            }

            ImGui.SameLine();
            using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, new Vector2(0, 0))) {
                ImGui.InvisibleButton("##MacroEditorSplitter", new Vector2(splitterWidth, -1));
                if (ImGui.IsItemHovered())
                    ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);

                if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) {
                    _rightPanelWidth -= ImGui.GetIO().MouseDelta.X;
                    _rightPanelWidth = MathF.Max(minRightPx, MathF.Min(_rightPanelWidth, maxRightPx));
                }
            }

            ImGui.SameLine();
            using (ImRaii.Child("##MacroEditorRightPanel", new Vector2(_rightPanelWidth, 0), true)) {
                DrawDetailsPanel();
            }
        }
    }

    private void DrawDetailsPanel() {
        ImGui.Text("Details");
        ImGui.Separator();

        var hasValidCommand = MacroItem.Commands != null && MacroItem.Commands.IndexExists(SelectedCommandIndex);

        var command = hasValidCommand ? MacroItem.Commands![SelectedCommandIndex] : null;

        var charsOpen = ImUi.Section("Character Assignments##MacroEditorChars", command?.Cids.Count, defaultOpen: false);
        ImUi.ToolTip("Assign characters to perform this command's actions");
        if (charsOpen) {
            if (hasValidCommand)
                DrawCharacterAssignList(SelectedCommandIndex);
            else
                ImUi.TextMuted("Select a command");
        }

        var groupsOpen = ImUi.Section("Group Assignments##MacroEditorGroups", command?.GroupIds.Count, defaultOpen: false);
        ImUi.ToolTip("Assign a group of characters to execute this command's actions. Group assignment is more flexible, adding or removing a character updates all macros bound to that group");
        if (groupsOpen) {
            if (hasValidCommand)
                DrawGroupAssignList(SelectedCommandIndex);
            else
                ImUi.TextMuted("Select a command");
        }

        if (ImUi.Section("Appearance##MacroEditorAppearance", defaultOpen: false)) {
            DrawIconColorPicker();
        }

        if (_standaloneSave == null && ImUi.Section("Tags##MacroEditorTags", MacroItem.Tags.Count, defaultOpen: false)) {
            DrawTagsSelector();
        }

        if (ImUi.Section("Macro Variables##MacroEditorVariables", defaultOpen: false)) {
            DrawMacroVariables();
        }
    }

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

    private void DrawTagsSelector() {
        ImGui.BeginGroup();
        {
            ImGui.Text("Tag Name");
            ImGui.InputText("##TagNameInput", ref TagName);

            ImGui.SameLine();
            if (ImGui.Button("Add Tag##AddTagBtn")) {
                if (!string.IsNullOrWhiteSpace(TagName)) {
                    MacroItem.Tags.AddUnique(TagName.Trim());
                    TagName = string.Empty;
                    RefreshMacrosTags();
                }
            }

            ImGui.Spacing();
            ImGui.Spacing();

            using (ImRaii.PushColor(ImGuiCol.Border, Style.Components.TooltipBorderColor)) {
                using (ImRaii.PushStyle(ImGuiStyleVar.PopupBorderSize, 1)) {
                    ImGui.SetNextItemWidth(-1);
                    var availableTags = MacrosTags.Except(MacroItem.Tags).ToList();
                    if (ImUi.SearchCombo("##MacroTagsSelectList", availableTags, ref TagSelected)) {
                        MacroItem.Tags.AddUnique(TagSelected);
                        TagSelected = string.Empty;
                        RefreshMacrosTags();
                    }
                }
            }
        }
        ImGui.EndGroup();

        ImGuiHelpers.ScaledDummy(0, 10);

        {
            float deleteColWidth = ImGui.GetFrameHeight();
            int deleteTagIndex = -1;

            if (ImGui.BeginTable("##MacroTagsTable", 2,
                ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.NoSavedSettings,
                new Vector2(-1, 150))) {
                ImGui.TableSetupScrollFreeze(0, 1);
                ImGui.TableSetupColumn("Tag", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn("", ImGuiTableColumnFlags.WidthFixed, deleteColWidth);
                ImGui.TableHeadersRow();

                for (var i = 0; i < MacroItem.Tags.Count; i++) {
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    ImGui.Text(MacroItem.Tags[i]);
                    ImGui.TableNextColumn();
                    if (ImUi.IconButtonStyled(FontAwesomeIcon.Trash, ImUiTone.Danger, $"##DeleteTag_{i}", Language.CtrlGuardProceedInstructionTooltip) && ImGui.GetIO().KeyCtrl)
                        deleteTagIndex = i;
                }

                ImGui.EndTable();
            }

            if (deleteTagIndex >= 0) {
                MacroItem.Tags.RemoveAt(deleteTagIndex);
                RefreshMacrosTags();
            }
        }
        ImGui.Spacing();
        ImGui.Spacing();
    }

    private void DrawHeader() {
        ImGui.Text(Language.MacroNameLabel);
        using (ImRaii.Disabled(_standaloneSave != null))
            ImGui.InputText("##MacroNameInput", ref MacroItem.Name);

        ImGui.SameLine();
        using (ImRaii.PushColor(ImGuiCol.Button, Style.Components.ButtonSuccessNormal)
        .Push(ImGuiCol.ButtonHovered, Style.Components.ButtonSuccessHovered)
        .Push(ImGuiCol.ButtonActive, Style.Components.ButtonSuccessActive)) {
            if (ImUi.IconButton(FontAwesomeIcon.Save, $"##SaveMacroBtn", $"{Language.SaveMacroBtn} and close (Ctrl+S saves and keeps editing)")) {
                TrySave(ConfirmClose); // ConfirmClose: already saved, OnClose must not save (and notify) again
            }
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

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        if (ImUi.IconButton(FontAwesomeIcon.Plus, $"##AddCommandBtn", "Add Command")) {
            AddCommand();
        }

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.PersonWalkingArrowRight, $"##GenerateCommandsBtn", "Generate Commands")) {
            ImGui.OpenPopup("Generate Commands##MacroCommandGenerator");
        }
        DrawMacroCommandGeneratorModal();

        ImGui.SameLine();
        ImGui.Text("Commands");
        ImUi.HelpMarker("""
        Start by adding characters to the list, then add commands and assign them to the characters or groups.
        After that, set the actions they should perform
        """);

        // align right
        float spacing = ImGui.GetStyle().ItemSpacing.X;
        float buttonWidth = ImGui.GetFrameHeight();
        int buttonCount = 2;
        float marginRight = 15f * ImGuiHelpers.GlobalScale;
        float totalButtonsWidth = (buttonWidth * buttonCount) + (spacing * (buttonCount - 1)) + marginRight;

        ImGui.SameLine(ImGui.GetWindowContentRegionMax().X - totalButtonsWidth);
        if (ImUi.IconButton(FontAwesomeIcon.Question, $"##ShowHelpWindowBtn", Language.ShowMacroHelpBtn)) {
            _windows.OpenPage(Pages.Help);
        }

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Users, $"##ShowCharactersBtn", Language.ShowCharactersBtn)) {
            _windows.OpenPage(Pages.Characters);
        }

        ImGui.Spacing();
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.Spacing();
    }

    private unsafe void DrawCommandList() {
        // https://github.com/ocornut/imgui/blob/master/imgui_demo.cpp

        // new macro: nothing to edit yet
        if (MacroItem.Commands == null || MacroItem.Commands.Count == 0) {
            ImGui.Spacing();
            ImUi.TextMuted("This macro has no command yet.");
            ImUi.TextMuted("A command is a list of actions run by the characters or groups assigned to it.");
            ImGui.Spacing();
            if (ImUi.ButtonStyled("Add a command##EmptyAddCommand", ImUiTone.Success))
                AddCommand();
            ImUi.TextMuted("Or generate several from a formation with the walking-person button above.");
            return;
        }

        // removals and duplicates wait for the end of the loop: changing the list mid-loop skipped the next item
        int removeIndex = -1, duplicateIndex = -1;

        // left pane
        ImGui.BeginChild("##CommandList", ImGuiHelpers.ScaledVector2(170, 0), true);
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
                // DalamudApi.PluginLog.Warning($"Drag start [{commandIndex}]: {commandIndex}");
                ImGui.EndDragDropSource();
            }

            using (ImRaii.PushColor(ImGuiCol.DragDropTarget, Style.Components.DragDropTarget)) {
                if (ImGui.BeginDragDropTarget()) {
                    ImGuiPayloadPtr dragDropPayload = ImGui.AcceptDragDropPayload("DND_COMMAND_LIST");
                    bool isDropping = false;
                    isDropping = !dragDropPayload.IsNull;

                    if (isDropping && dragDropPayload.IsDelivery()) {
                        int originalIndex = *(int*)dragDropPayload.Data;

                        int offset = commandIndex - originalIndex;
                        if (offset != 0 && originalIndex + offset >= 0) {
                            int targetIndex = originalIndex + offset;
                            // DalamudApi.PluginLog.Warning($"Drag end [{commandIndex}]: [{originalIndex}, {targetIndex}] {offset}");
                            MacroItem.Commands.MoveItemToIndex(originalIndex, targetIndex);
                        }
                    }
                    ImGui.EndDragDropTarget();
                }
            }
        }
        ImGui.EndChild();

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

        // prevent render if all commands removed
        if (!MacroItem.Commands.IndexExists(SelectedCommandIndex)) return;
        ImGui.SameLine();
        DrawCommandEditor(SelectedCommandIndex);
    }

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

    private void DrawCharacterAssignList(int commandIndex) {
        var usedCids = MacroItem.Commands
            .SelectMany(c => c.Cids)
            .ToHashSet();

        var availableCharacters = _config.Characters
            .Where(c => !usedCids.Contains(c.Cid))
            .ToList();
        var charNames = availableCharacters.Select(c => c.Name).ToList();

        float removeAllBtnWidth = ImGui.CalcTextSize(Language.RemoveAllBtn).X + ImGui.GetStyle().FramePadding.X * 2;

        using (ImRaii.Disabled(charNames.Count == 0)) {
            ImGui.SetNextItemWidth(-removeAllBtnWidth - ImGui.GetStyle().ItemSpacing.X);
            if (ImUi.SearchCombo($"##CharSearch_{commandIndex}", charNames, ref CharSelected, "Add character...")) {
                var found = availableCharacters.FirstOrDefault(c => c.Name == CharSelected);
                if (found != null) {
                    MacroItem.Commands[commandIndex].Cids.AddUnique(found.Cid);
                    CharSelected = string.Empty;
                }
            }
        }

        ImGui.SameLine();
        using (ImRaii.PushColor(ImGuiCol.Button, Style.Components.ButtonDangerNormal)
            .Push(ImGuiCol.ButtonHovered, Style.Components.ButtonDangerHovered)
            .Push(ImGuiCol.ButtonActive, Style.Components.ButtonDangerActive)) {
            if (ImGui.Button($"{Language.RemoveAllBtn}##RemoveAllChars_{commandIndex}") && ImGui.GetIO().KeyCtrl)
                MacroItem.Commands[commandIndex].Cids = new();
        }
        ImUi.ToolTip(Language.CtrlGuardProceedInstructionTooltip);

        ImGui.Separator();

        float deleteColWidth = ImGui.GetFrameHeight();
        int deleteIndex = -1;

        if (ImGui.BeginTable($"##CidsTable_cmd_{commandIndex}", 2,
            ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.NoSavedSettings,
            new Vector2(-1, 120))) {
            ImGui.TableSetupScrollFreeze(0, 0);
            ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("", ImGuiTableColumnFlags.WidthFixed, deleteColWidth);

            for (var i = 0; i < MacroItem.Commands[commandIndex].Cids.Count; i++) {
                var targetCid = MacroItem.Commands[commandIndex].Cids[i];
                var character = _config.Characters.FirstOrDefault(c => c.Cid == targetCid)
                    ?? new Character { Cid = targetCid, Name = $"Unknown ({targetCid})" };

                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.Text(character.Name);

                ImGui.TableNextColumn();
                if (ImUi.IconButtonStyled(
                    FontAwesomeIcon.Trash,
                    ImUiTone.Danger,
                    $"##DeleteChar_{commandIndex}_{i}",
                    Language.CtrlGuardProceedInstructionTooltip) && ImGui.GetIO().KeyCtrl)
                    deleteIndex = i;
            }

            ImGui.EndTable();
        }

        if (deleteIndex >= 0)
            MacroItem.Commands[commandIndex].Cids.RemoveAt(deleteIndex);

        ImGui.Spacing();
    }

    private void DrawGroupAssignList(int commandIndex) {
        var assignedGroupIds = MacroItem.Commands[commandIndex].GroupIds;
        var allGroups = _config.CidsGroups;

        var availableGroups = allGroups
            .Where(g => !assignedGroupIds.Contains(g.Name))
            .ToList();
        var groupNames = availableGroups.Select(g => g.Name).ToList();

        float removeAllBtnWidth = ImGui.CalcTextSize(Language.RemoveAllBtn).X + ImGui.GetStyle().FramePadding.X * 2;

        using (ImRaii.Disabled(groupNames.Count == 0)) {
            ImGui.SetNextItemWidth(-removeAllBtnWidth - ImGui.GetStyle().ItemSpacing.X);
            if (ImUi.SearchCombo($"##GroupSearch_{commandIndex}", groupNames, ref GroupSelected, "Add group...")) {
                if (!string.IsNullOrEmpty(GroupSelected)) {
                    assignedGroupIds.AddUnique(GroupSelected);
                    GroupSelected = string.Empty;
                }
            }
        }

        ImGui.SameLine();
        using (ImRaii.PushColor(ImGuiCol.Button, Style.Components.ButtonDangerNormal)
            .Push(ImGuiCol.ButtonHovered, Style.Components.ButtonDangerHovered)
            .Push(ImGuiCol.ButtonActive, Style.Components.ButtonDangerActive)) {
            if (ImGui.Button($"{Language.RemoveAllBtn}##RemoveAllGroups_{commandIndex}") && ImGui.GetIO().KeyCtrl)
                MacroItem.Commands[commandIndex].GroupIds = new();
        }
        ImUi.ToolTip(Language.CtrlGuardProceedInstructionTooltip);

        ImGui.Separator();

        float deleteColWidth = ImGui.GetFrameHeight();
        int deleteIndex = -1;

        if (ImGui.BeginTable($"##GroupsTable_cmd_{commandIndex}", 2,
            ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.NoSavedSettings,
            new Vector2(-1, 120))) {
            ImGui.TableSetupScrollFreeze(0, 0);
            ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("", ImGuiTableColumnFlags.WidthFixed, deleteColWidth);

            for (var i = 0; i < assignedGroupIds.Count; i++) {
                var groupName = assignedGroupIds[i];
                var displayName = allGroups.FirstOrDefault(g => g.Name == groupName)?.Name ?? $"Unknown ({groupName})";

                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.Text(displayName);

                ImGui.TableNextColumn();
                if (ImUi.IconButtonStyled(FontAwesomeIcon.Trash, ImUiTone.Danger, $"##DeleteGroup_{commandIndex}_{i}", Language.CtrlGuardProceedInstructionTooltip) && ImGui.GetIO().KeyCtrl)
                    deleteIndex = i;
            }

            ImGui.EndTable();
        }

        if (deleteIndex >= 0)
            assignedGroupIds.RemoveAt(deleteIndex);

        ImGui.Spacing();
    }

    private void DrawCommandEditor(int commandIndex) {
        using (ImRaii.Group()) {
            using (ImRaii.Child("##CommandEditor", new Vector2(0, -ImGui.GetFrameHeightWithSpacing()))) {
                ImUi.DrawColoredBanner($"COMMAND {SelectedCommandIndex + 1}", ThemeManager.Resolve(ImGuiCol.Header, Style.Components.ButtonBlueHovered));
                ImGui.Spacing();

                ImGui.Spacing();
                ImGui.Spacing();
                ImGui.Spacing();

                using (ImRaii.Group()) {
                    ImGui.Text(Language.ActionsTitle);
                    ImUi.HelpMarker("""
                    Press TAB to autocomplete
                    Use # for line comment (macro ignore line)
                """);

                    ImGui.SameLine();
                    ImGuiHelpers.ScaledDummy(20, 0);

                    ImGui.SameLine();
                    if (ImUi.IconButton(FontAwesomeIcon.Crosshairs, $"##CopyTargetNameBtn", "Copy Target Name")) {
                        ImGui.SetClipboardText($"\"{GameTargetManager.GetTargetName()}\"");
                    }
                    ImGui.SameLine();
                    if (ImUi.IconButton(FontAwesomeIcon.PersonArrowDownToLine, $"##CopyTargetPositionBtn", "Copy Target Offset Position")) {
                        var offset = GameTargetManager.GetTargetOffsetFromMe();
                        string commandPosition = $"{offset.X.ToString(CultureInfo.InvariantCulture)} {offset.Y.ToString(CultureInfo.InvariantCulture)} {offset.Z.ToString(CultureInfo.InvariantCulture)}";
                        ImGui.SetClipboardText(commandPosition);
                    }

                    ImGui.SameLine();
                    if (ImUi.IconButton(FontAwesomeIcon.Play, $"##RunCommandHereBtn", "Run this command on this client (test). Stop it in the Macro Queue window"))
                        RunCommandHere(commandIndex);

                    ImGui.SameLine();
                    ImGuiHelpers.ScaledDummy(20, 0);
                    ImGui.SameLine();
                    ImGui.SetNextItemWidth(100);
                    if (ImGui.InputUInt("Lines##InputLines", ref _inputLines, 1, 1)) {
                        _inputLines = Math.Max(11u, _inputLines);
                    }

                    ImGui.Spacing();

                    if (InputTextMultiline.Draw(
                        $"##InputActionCommand_{commandIndex}",
                        ref MacroItem.Commands[commandIndex].Actions,
                        ushort.MaxValue,
                        new Vector2(
                            ImGui.GetContentRegionAvail().X,
                            ImGui.GetTextLineHeight() * _inputLines
                        ),
                        ImGuiInputTextFlags.None
                    )) {
                        // DalamudApi.PluginLog.Debug($"{_inputTextContent}");
                    }
                }

                ImGui.Spacing();
                ImGui.Spacing();
            }
        }
    }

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
