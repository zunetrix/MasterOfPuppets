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
using MasterOfPuppets.Util;

namespace MasterOfPuppets;

internal partial class GameSettingsWidget {

    private void DrawProfilesTab() {
        // a profile deleted while it was being edited: nothing to save, only put the old settings back
        if (_editing != null && !_config.GameSettingsProfiles.Contains(_editing)) CancelEdit();
        if (IsEditing) DrawEditBanner();

        float splitterW = 10f * ImGuiHelpers.GlobalScale;
        float minLeftW = 350f * ImGuiHelpers.GlobalScale;
        float minRightW = 300f * ImGuiHelpers.GlobalScale;

        var avail = ImGui.GetContentRegionAvail();

        if (_leftPanelWidth <= 0f) _leftPanelWidth = 300f * ImGuiHelpers.GlobalScale;
        if (_rightPanelWidth <= 0f) _rightPanelWidth = avail.X - _leftPanelWidth - splitterW;

        float maxLeftW = MathF.Max(avail.X - splitterW - minRightW, minLeftW);
        _leftPanelWidth = Math.Clamp(_leftPanelWidth, minLeftW, maxLeftW);
        _rightPanelWidth = MathF.Max(avail.X - _leftPanelWidth - splitterW, minRightW);

        float h = avail.Y;

        // Left: profile list
        using (ImRaii.Child("##GscLeft", new Vector2(_leftPanelWidth, h), true)) {
            DrawProfileListPanel();
        }

        ImGui.SameLine(0, 0);

        // Splitter
        using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, Vector2.Zero)) {
            ImGui.InvisibleButton("##GscSplit", new Vector2(splitterW, h));
            if (ImGui.IsItemHovered()) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);
            if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) {
                _leftPanelWidth += ImGui.GetIO().MouseDelta.X;
                _leftPanelWidth = Math.Clamp(_leftPanelWidth, minLeftW, maxLeftW);
            }
        }

        ImGui.SameLine(0, 0);

        // Right: keys view for selected profile
        using (ImRaii.Child("##GscRight", new Vector2(_rightPanelWidth, h), true)) {
            DrawProfileKeysPanel();
        }
    }

    // Edit in game banner

    private void DrawEditBanner() {
        var profile = _editing!;
        var changed = ChangedKeys(profile).Count;
        var color = ImUi.ToneColor(ImUiTone.Warning);

        using (ImRaii.PushColor(ImGuiCol.Border, color)) {
            using var child = ImRaii.Child("##GscEditBanner",
                new Vector2(-1, ImGui.GetFrameHeightWithSpacing() * 2 + ImGui.GetStyle().WindowPadding.Y * 2), true);

            ImUi.TextIcon(FontAwesomeIcon.Edit, color);
            ImGui.SameLine();
            ImGui.TextColored(color, $"Editing \"{profile.Name}\"");
            ImGui.SameLine();
            ImUi.TextMuted(changed == 0
                ? "the profile is applied: change what you want in the game's configuration windows"
                : $"{changed} setting{(changed == 1 ? string.Empty : "s")} changed so far (highlighted on the right)");

            if (ImUi.ButtonStyled("Save##GscEditSave", ImUiTone.Success))
                SaveEdit(restore: false);
            ImUi.ToolTip("Saves the game's current settings in the profile and keeps them in the game.");

            ImGui.SameLine();
            if (ImUi.ButtonStyled("Save and restore##GscEditSaveRestore", ImUiTone.Success))
                SaveEdit(restore: true);
            ImUi.ToolTip("Saves the game's current settings in the profile, then puts back the settings the game had before the edit started.");

            ImGui.SameLine();
            if (ImUi.ButtonStyled("Cancel##GscEditCancel", ImUiTone.Danger))
                CancelEdit();
            ImUi.ToolTip("Leaves the profile as it was and puts back the settings the game had before the edit started.");

            ImGui.SameLine();
            ImGui.Dummy(new Vector2(12f * ImGuiHelpers.GlobalScale, 0));
            ImGui.SameLine();
            DrawOpenGameWindowButtons("##GscEditOpen");
        }
    }

    private static void DrawOpenGameWindowButtons(string id) {
        if (ImUi.IconButton(FontAwesomeIcon.Cog, $"{id}Sys",
                "Open the game's System Configuration (graphics, display, sound, input...)"))
            GameSettingsManager.OpenConfigWindow(GameSettingsSource.System);
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.UserCog, $"{id}Chara",
                "Open the game's Character Configuration (camera, targeting, hotbars, nameplates, chat log, interface...)"))
            GameSettingsManager.OpenConfigWindow(GameSettingsSource.UiControl);
    }

    /// <summary>Keys the profile stores and applies whose value in the game is different now.</summary>
    private List<string> ChangedKeys(GameSettingsProfile profile) {
        var current = CurrentValues();
        return profile.Values()
            .Where(kv => _config.GameSettingsProfileKeys.Contains(kv.Key) &&
                current.TryGetValue(kv.Key, out var now) && now.Value != kv.Value.Value)
            .Select(kv => kv.Key)
            .ToList();
    }

    // Left panel - profile list

    private void DrawProfileListPanel() {
        var profiles = _config.GameSettingsProfiles;

        // Toolbar
        using (ImRaii.Group()) {
            using (ImRaii.Disabled(IsEditing)) {
                if (ImUi.IconButtonStyled(FontAwesomeIcon.Plus, ImUiTone.Primary,
                        "##GscPAdd", "New profile from the game's current settings"))
                    ImGui.OpenPopup("##GscPNew");
            }

            DrawNewProfilePopup(profiles);

            ImGui.SameLine();
            DrawLoginMacroButton();

            ImGui.SameLine();
            ImUi.HelpMarker("""
            A profile is a snapshot of the game's settings that can be applied at any time with
            /mop settingsprofile "name". Only the keys checked in the Profile Settings Keys tab are saved and applied.
            The values are not edited here: the game's own configuration windows only offer values that are safe.

            Create a profile:
              1. Set the game the way you want in its System Configuration / Character Configuration.
              2. Click + and give it a name. The current settings are saved in it.

            Edit a profile:
              1. Click the edit button (pencil): the profile is applied and the game's System Configuration opens.
              2. Change what you want in the game. The right panel highlights what changed.
              3. Click Save (keep these settings), Save and restore (go back to the settings you had before)
                 or Cancel (the profile is not changed and your settings come back).

            Use it on login: right-click a profile > Use on login, and pick the login macro command
            (usually command 1 for the main client and command 2 for the other clients).

            Suggested setup for multiboxing:
              "normal-graphics": your usual settings, for the main client.
              "low-graphics": everything at the lowest (graphics, resolution scale, shadows, physics,
              object limit, sound off) to save resources on the other clients.
            """);

            ImGui.SameLine();
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##GscPSearch", Language.SearchInputLabel,
                ref _profileSearchFilter, 64);
        }

        ImGui.Separator();

        float btnW = ImGui.GetFrameHeight();
        float spc = ImGui.GetStyle().ItemSpacing.X + 3 * ImGuiHelpers.GlobalScale;
        float actColW = btnW * 5 + spc * 4;

        float listH = ImGui.GetContentRegionAvail().Y;

        if (!ImGui.BeginTable("##GscPTbl", 3,
                ImGuiTableFlags.RowBg | ImGuiTableFlags.NoSavedSettings |
                ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.ScrollY,
                new Vector2(-1, listH)))
            return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed, 28f);
        ImGui.TableSetupColumn("Profile", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("##GscPActs", ImGuiTableColumnFlags.WidthFixed, actColW);
        ImGui.TableHeadersRow();

        if (profiles.Count == 0) {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TableNextColumn();
            ImUi.TextMuted("No profiles yet: click + to save the current settings");
        }

        for (int i = 0; i < profiles.Count; i++) {
            var profile = profiles[i];
            if (!string.IsNullOrEmpty(_profileSearchFilter) &&
                !profile.Name.Contains(_profileSearchFilter, StringComparison.OrdinalIgnoreCase))
                continue;

            ImGui.PushID($"gsc_p_{i}");
            ImGui.TableNextRow();

            // Col 0: index
            ImGui.TableNextColumn();
            ImGui.TextDisabled($"{i + 1}");

            // Col 1: name / rename input
            ImGui.TableNextColumn();
            if (_renamingProfileIdx == i) {
                if (_renamingProfileFocusPending) {
                    ImGui.SetKeyboardFocusHere();
                    _renamingProfileFocusPending = false;
                }
                ImGui.SetNextItemWidth(-1);
                if (ImGui.InputText("##GscPRenIn", ref _renameProfileBuffer, 64,
                        ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll))
                    CommitProfileRename(i);
                if (ImGui.IsItemDeactivated() && _renamingProfileIdx == i)
                    CommitProfileRename(i);
            } else {
                bool isSelected = _selectedProfileIdx == i;
                using (ThemeManager.PushSelectionColors(isSelected, accentHover: true)) {
                    if (ImGui.Selectable($"{profile.Name}##GscPSel", isSelected)) {
                        _selectedProfileIdx = isSelected ? -1 : i;
                    }
                }
                if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) {
                    _renamingProfileIdx = i;
                    _renameProfileBuffer = profile.Name;
                    _renamingProfileFocusPending = true;
                }

                DrawProfileContextMenu(profile, i);
                DragDropProfile(profiles, profile, i);
                DrawProfileBadges(profile);
            }

            // Col 2: action buttons
            ImGui.TableNextColumn();
            if (DrawProfileActions(profiles, profile, i)) {
                ImGui.PopID();
                break;
            }

            ImGui.PopID();
        }

        ImGui.EndTable();
    }

    /// <returns>True when the profile was deleted (the list changed).</returns>
    private bool DrawProfileActions(List<GameSettingsProfile> profiles, GameSettingsProfile profile, int i) {
        var editingThis = _editing == profile;

        using (ImRaii.Disabled(IsEditing)) {
            if (ImUi.IconButton(FontAwesomeIcon.Edit, "##GscPEdit",
                    IsEditing
                        ? $"Finish editing \"{_editing!.Name}\" first"
                        : "Edit in game: applies this profile and opens the game's System Configuration.\n" +
                          "Change what you want there, then Save (or Cancel to get your settings back)."))
                StartEdit(profile);
        }

        ImGui.SameLine();
        using (ImRaii.Disabled(IsEditing)) {
            if (ImUi.GuardIconButton(FontAwesomeIcon.Save, "##GscPSave",
                    "Update snapshot: replaces the stored values with the game's current settings.\n" +
                    "Use it after adding keys in the Profile Settings Keys tab, or when the game is already set the way you want.")) {
                profiles[i] = GameSettingsManager.CreateProfile(profile.Name, _config.GameSettingsProfileKeys);
                _configSync.Save();
                RefreshCurrentSoon();
                DalamudApi.ShowNotification($"Game settings profile \"{profile.Name}\" updated",
                    NotificationType.Info, 5000);
            }
        }

        ImGui.SameLine();
        using (ImRaii.Disabled(IsEditing)) {
            if (ImUi.IconButtonStyled(FontAwesomeIcon.Play, ImUiTone.Success, "##GscPApp",
                    "Apply on this client only")) {
                GameSettingsManager.ApplyProfile(profile, _config.GameSettingsProfileKeys);
                RefreshCurrentSoon();
            }
        }

        ImGui.SameLine();
        if (ImUi.IconButtonStyled(FontAwesomeIcon.BroadcastTower, ImUiTone.Success, "##GscPBr",
                "Apply on every client (this one included)")) {
            _ipcProvider.BroadcastApplyGameSettingsProfile(profile.Name);
            RefreshCurrentSoon();
        }

        ImGui.SameLine();
        using (ImRaii.Disabled(editingThis)) {
            if (ImUi.GuardIconButton(FontAwesomeIcon.Trash, "##GscPDel", tone: ImUiTone.Danger)) {
                profiles.RemoveAt(i);
                if (_renamingProfileIdx == i) _renamingProfileIdx = -1;
                else if (_renamingProfileIdx > i) _renamingProfileIdx--;
                if (_selectedProfileIdx == i) _selectedProfileIdx = -1;
                else if (_selectedProfileIdx > i) _selectedProfileIdx--;
                _configSync.Save();
                return true;
            }
        }
        return false;
    }

    private void DrawProfileBadges(GameSettingsProfile profile) {
        if (_editing == profile) {
            ImGui.SameLine();
            ImUi.Badge("editing", ImUiTone.Warning, FontAwesomeIcon.Edit, "Being edited: see the banner at the top");
        }

        var loginCommands = LoginMacroProfiles.CommandsUsing(_config.OnLoginMacro, profile.Name);
        if (loginCommands.Count > 0) {
            ImGui.SameLine();
            var commands = string.Join("\n", loginCommands.Select(LoginCommandLabel));
            ImUi.Badge("login", _config.RunLoginMacro ? ImUiTone.Info : ImUiTone.Default, FontAwesomeIcon.SignInAlt,
                _config.RunLoginMacro
                    ? $"Applied on login by:\n{commands}"
                    : $"Used by the login macro, but it is off (Run on login):\n{commands}");
        }

        var missing = MissingKeys(profile);
        if (missing.Count > 0) {
            ImGui.SameLine();
            ImUi.TextIcon(FontAwesomeIcon.ExclamationTriangle, ImUi.ToneColor(ImUiTone.Warning));
            ImUi.ToolTip(
                $"{missing.Count} selected key{(missing.Count == 1 ? " is" : "s are")} not stored in this profile, so applying it leaves " +
                "them as they are. Update the snapshot (or Edit in game and Save) to store them.\n\n" +
                string.Join(", ", missing.Take(12)) + (missing.Count > 12 ? $" +{missing.Count - 12}" : string.Empty));
        }
    }

    private void DrawProfileContextMenu(GameSettingsProfile profile, int i) {
        using var menu = ImUi.ContextMenu("##GscPCtx");
        if (!menu) return;

        ImUi.TextMuted(profile.Name);
        ImGui.Separator();

        if (ImGui.MenuItem("Edit in game", string.Empty, false, !IsEditing))
            StartEdit(profile);
        if (ImGui.MenuItem("Rename")) {
            _renamingProfileIdx = i;
            _renameProfileBuffer = profile.Name;
            _renamingProfileFocusPending = true;
        }
        if (ImGui.MenuItem("Copy command")) {
            ImGui.SetClipboardText($"/mop settingsprofile \"{ArgumentParser.EscapeQuotedArgument(profile.Name)}\"");
            DalamudApi.ShowNotification("Command copied to clipboard", NotificationType.Info, 3000);
        }

        ImGui.Separator();
        var commands = _config.OnLoginMacro.Commands;
        if (ImGui.BeginMenu("Use on login")) {
            if (commands.Count == 0) {
                ImUi.TextMuted("The login macro is empty.");
                if (ImGui.MenuItem("Create the login macro from the template"))
                    CreateLoginMacroFromTemplate();
                ImUi.ToolTip("Command 1 for the character you are logged in with (main client), command 2 for the others (\"Alts\" group).");
            } else {
                for (var c = 0; c < commands.Count; c++) {
                    var using_ = profile.Name.Equals(LoginMacroProfiles.ActiveProfile(commands[c]), StringComparison.OrdinalIgnoreCase);
                    if (ImGui.MenuItem($"{LoginCommandLabel(c)}##GscPLogin{c}", string.Empty, using_, !using_))
                        UseOnLogin(profile, c);
                }
                ImUi.ToolTip("Sets /mop settingsprofile \"name\" in that command of the login macro\n" +
                    "(replaces its current profile, or uncomments the template line).");
            }
            ImGui.Separator();
            if (ImGui.MenuItem("Open the login macro"))
                EditLoginMacro();
            ImGui.EndMenu();
        }
    }

    private void DrawLoginMacroButton() {
        var tone = _config.RunLoginMacro ? ImUiTone.Info : ImUiTone.Default;
        if (ImUi.IconButtonStyled(FontAwesomeIcon.SignInAlt, tone, "##GscLogin",
                "Login macro: runs on every client when its character logs in.\n" +
                "Use it to apply a profile on login (right-click a profile > Use on login)."))
            ImGui.OpenPopup("##GscLoginPopup");

        using var popup = ImUi.Popup("##GscLoginPopup");
        if (!popup) return;

        ImGui.TextUnformatted("Login macro");
        ImGui.Separator();

        var run = _config.RunLoginMacro;
        if (ImGui.Checkbox("Run on login##GscRunLogin", ref run)) {
            _config.RunLoginMacro = run;
            _configSync.Save();
        }
        ImUi.ToolTip("Same option as Settings > Macros > Login macro.");

        var commands = _config.OnLoginMacro.Commands;
        if (commands.Count == 0) {
            ImUi.TextMuted("Empty.");
            if (ImGui.Button("Create from template##GscLoginTpl"))
                CreateLoginMacroFromTemplate();
            ImUi.ToolTip("Command 1 for the character you are logged in with (main client), command 2 for the others (\"Alts\" group).");
        } else {
            for (var c = 0; c < commands.Count; c++) {
                var profile = LoginMacroProfiles.ActiveProfile(commands[c]);
                ImGui.TextUnformatted($"Command {c + 1}");
                ImGui.SameLine();
                ImUi.TextMuted(AssignmentEditor.Short(commands[c].Cids, commands[c].GroupIds, _config.Characters, "nobody"));
                ImGui.SameLine();
                if (profile == null) ImUi.TextMuted("· no profile");
                else if (_config.GameSettingsProfiles.Exists(p => p.Name.Equals(profile, StringComparison.OrdinalIgnoreCase)))
                    ImGui.TextColored(ImUi.ToneColor(ImUiTone.Info), $"· {profile}");
                else {
                    ImGui.TextColored(ImUi.ToneColor(ImUiTone.Warning), $"· {profile} (not found)");
                    ImUi.ToolTip("There is no profile with this name: the command will fail on login.");
                }
            }
        }

        ImGui.Spacing();
        if (ImGui.Button("Open the login macro##GscLoginEdit")) {
            EditLoginMacro();
            ImGui.CloseCurrentPopup();
        }
    }

    private void DragDropProfile(List<GameSettingsProfile> profiles, GameSettingsProfile profile, int i) {
        if (ImGui.BeginDragDropSource()) {
            unsafe {
                ImGui.SetDragDropPayload("DND_GSC_PROFILE",
                    new ReadOnlySpan<byte>(&i, sizeof(int)), ImGuiCond.None);
                ImGui.Text(profile.Name);
            }
            ImGui.EndDragDropSource();
        }
        using (ImRaii.PushColor(ImGuiCol.DragDropTarget, Style.Components.DragDropTarget)) {
            if (ImGui.BeginDragDropTarget()) {
                var payload = ImGui.AcceptDragDropPayload("DND_GSC_PROFILE");
                bool dropping = false;
                unsafe { dropping = !payload.IsNull; }
                if (dropping && payload.IsDelivery()) {
                    unsafe {
                        int from = *(int*)payload.Data;
                        if (from != i) {
                            var tmp = profiles[from];
                            profiles.RemoveAt(from);
                            profiles.Insert(i, tmp);
                            if (_selectedProfileIdx == from) _selectedProfileIdx = i;
                            else if (_selectedProfileIdx > from && _selectedProfileIdx <= i) _selectedProfileIdx--;
                            else if (_selectedProfileIdx < from && _selectedProfileIdx >= i) _selectedProfileIdx++;
                            _configSync.Save();
                        }
                    }
                }
                ImGui.EndDragDropTarget();
            }
        }
    }

    private void DrawNewProfilePopup(List<GameSettingsProfile> profiles) {
        using (ImUi.PushPopupBorder()) {
            if (!ImGui.BeginPopup("##GscPNew")) return;

            ImUi.TextMuted("Saves the game's current settings (the keys checked in Profile Settings Keys).");
            ImGui.Text("Name:");
            ImGui.SameLine();
            ImGui.SetNextItemWidth(180);
            bool enter = ImGui.InputText("##GscPNewName", ref _newProfileName, 64,
                ImGuiInputTextFlags.EnterReturnsTrue);

            bool dupName = !string.IsNullOrWhiteSpace(_newProfileName) &&
                profiles.Exists(p => p.Name.Equals(_newProfileName.Trim(),
                    StringComparison.OrdinalIgnoreCase));
            if (dupName) {
                ImGui.SameLine();
                ImGui.TextColored(Style.Colors.Yellow, "already exists");
            }

            if ((enter || ImGui.Button("Create")) &&
                !string.IsNullOrWhiteSpace(_newProfileName) && !dupName) {
                var profile = GameSettingsManager.CreateProfile(_newProfileName.Trim(),
                    _config.GameSettingsProfileKeys);
                profiles.Add(profile);
                _selectedProfileIdx = profiles.Count - 1;
                _newProfileName = string.Empty;
                _configSync.Save();
                ImGui.CloseCurrentPopup();
            }

            ImGui.EndPopup();
        }
    }

    // Right panel - stored values next to the game's current ones, by category

    private readonly record struct KeyRow(
        string Key, GameSettingsSource? Source, string? Saved, string? Now, bool Applied, bool Missing) {
        public bool Differs => Saved != null && Now != null && Saved != Now;
    }

    private void DrawProfileKeysPanel() {
        if (_selectedProfileIdx < 0 ||
            _selectedProfileIdx >= _config.GameSettingsProfiles.Count) {
            var sz = ImGui.GetContentRegionAvail();
            const string hint = "Select a profile to see its values";
            ImGui.SetCursorPos(new Vector2(
                sz.X * 0.5f - ImGui.CalcTextSize(hint).X * 0.5f,
                sz.Y * 0.5f));
            ImGui.TextDisabled(hint);
            return;
        }

        var profile = _config.GameSettingsProfiles[_selectedProfileIdx];
        var editingThis = _editing == profile;
        var rows = BuildKeyRows(profile);

        ImGui.TextUnformatted(profile.Name);
        ImGui.SameLine();
        var differences = rows.Count(r => r.Applied && r.Differs);
        ImUi.TextMuted(differences == 0
            ? "· the game matches this profile"
            : editingThis
                ? $"· {differences} changed since the edit started"
                : $"· applying it changes {differences} setting{(differences == 1 ? string.Empty : "s")}");
        ImGui.SameLine(ImGui.GetContentRegionAvail().X + ImGui.GetCursorPosX() - (ImGui.GetFrameHeight() * 2 + ImGui.GetStyle().ItemSpacing.X));
        DrawOpenGameWindowButtons("##GscKVOpen");

        ImGui.Separator();

        ImGui.SetNextItemWidth(MathF.Max(120f * ImGuiHelpers.GlobalScale,
            ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize("Only differences").X - ImGui.GetFrameHeight() * 2));
        ImGui.InputTextWithHint("##GscKVSearch", Language.SearchInputLabel, ref _keysViewSearchFilter, 64);
        ImGui.SameLine();
        ImGui.Checkbox("Only differences##GscKVDiff", ref _keysViewOnlyDifferences);
        ImUi.ToolTip(editingThis
            ? "Only the settings changed since the edit started."
            : "Only the settings whose value in the game is different from the profile.");

        ImGui.Spacing();

        var visible = rows.Where(r =>
                (string.IsNullOrEmpty(_keysViewSearchFilter) || r.Key.Contains(_keysViewSearchFilter, StringComparison.OrdinalIgnoreCase)) &&
                (!_keysViewOnlyDifferences || r.Differs))
            .ToList();

        using var list = ImRaii.Child("##GscKVList", new Vector2(-1, -1));
        if (rows.Count == 0) {
            ImUi.TextMuted("No keys stored in this profile.");
            return;
        }
        if (visible.Count == 0) {
            ImUi.TextMuted(_keysViewOnlyDifferences ? "No differences." : "Nothing matches the search.");
            return;
        }

        var savedHeader = editingThis ? "Saved" : "Profile";
        foreach (var group in visible
                     .GroupBy(r => GameSettingsCategories.Classify(r.Key, r.Source))
                     .OrderBy(g => g.Key)) {
            var changed = group.Count(r => r.Differs);
            if (!ImUi.Section($"{GameSettingsCategories.Label(group.Key)}##GscKVCat{group.Key}", group.Count()))
                continue;
            DrawCategoryLocation(group.Key, group.First().Source, changed);

            if (!ImGui.BeginTable($"##GscKVTbl{group.Key}", 3,
                    ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.NoSavedSettings))
                continue;
            ImGui.TableSetupColumn("Key", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn(savedHeader, ImGuiTableColumnFlags.WidthFixed, 90f * ImGuiHelpers.GlobalScale);
            ImGui.TableSetupColumn("Now", ImGuiTableColumnFlags.WidthFixed, 90f * ImGuiHelpers.GlobalScale);
            ImGui.TableHeadersRow();

            foreach (var row in group) DrawKeyRow(row, group.Key);
            ImGui.EndTable();
            ImGui.Spacing();
        }
    }

    private List<KeyRow> BuildKeyRows(GameSettingsProfile profile) {
        var saved = profile.Values();
        var current = CurrentValues();
        var rows = new List<KeyRow>();
        foreach (var (key, (source, value)) in saved) {
            var now = current.TryGetValue(key, out var c) ? c.Value : null;
            rows.Add(new KeyRow(key, source, value, now, _config.GameSettingsProfileKeys.Contains(key), false));
        }
        foreach (var key in MissingKeys(profile)) {
            var now = current.TryGetValue(key, out var c) ? c.Value : null;
            rows.Add(new KeyRow(key, GameSettingsManager.GetKeySource(key), null, now, true, true));
        }
        rows.Sort((a, b) => string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase));
        return rows;
    }

    private static void DrawCategoryLocation(GameSettingsCategory category, GameSettingsSource? source, int changed) {
        var window = GameSettingsCategories.Window(category, source);
        if (ImUi.IconButton(FontAwesomeIcon.ExternalLinkAlt, $"##GscOpenCat{category}",
                $"Open {GameSettingsCategories.WindowName(window)} in the game"))
            GameSettingsManager.OpenConfigWindow(window);
        ImGui.SameLine();
        ImUi.TextMuted($"Usually in {GameSettingsCategories.Location(category, source)}");
        if (changed > 0) {
            ImGui.SameLine();
            ImGui.TextColored(ImUi.ToneColor(ImUiTone.Warning), $"· {changed} different");
        }
    }

    private void DrawKeyRow(KeyRow row, GameSettingsCategory category) {
        ImGui.TableNextRow();

        ImGui.TableNextColumn();
        if (row.Applied) ImGui.TextUnformatted(row.Key);
        else ImUi.TextMuted(row.Key);
        if (ImGui.IsItemHovered()) {
            ImUi.ToolTip(() => {
                ImGui.TextUnformatted(row.Key);
                ImUi.TextMuted($"Usually in {GameSettingsCategories.Location(category, row.Source)}");
                if (row.Missing)
                    ImGui.TextColored(ImUi.ToneColor(ImUiTone.Warning),
                        "Selected in Profile Settings Keys but not stored in this profile: applying it leaves this setting as it is.\nUpdate the snapshot to store it.");
                else if (!row.Applied)
                    ImUi.TextMuted("Stored, but not applied: unchecked in Profile Settings Keys.");
                else if (row.Differs)
                    ImGui.TextColored(ImUi.ToneColor(ImUiTone.Warning), "The game's value is different from the profile.");
            });
        }

        ImGui.TableNextColumn();
        if (row.Saved == null) ImGui.TextColored(ImUi.ToneColor(ImUiTone.Warning), "not stored");
        else if (row.Applied) ImGui.TextUnformatted(row.Saved);
        else ImUi.TextMuted(row.Saved);

        ImGui.TableNextColumn();
        if (row.Now == null) ImUi.TextMuted("-");
        else if (row.Differs && row.Applied) ImGui.TextColored(ImUi.ToneColor(ImUiTone.Warning), row.Now);
        else ImUi.TextMuted(row.Now);
    }
}
