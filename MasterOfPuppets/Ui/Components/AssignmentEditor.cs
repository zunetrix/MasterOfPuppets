using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace MasterOfPuppets;

/// <summary>
/// Who an item is assigned to (characters and groups), as in the macro editor: two multi-select combos, or a checklist
/// of every character and group with a filter. Characters and groups taken elsewhere are shown disabled with the reason;
/// assigned entries that no longer exist stay visible ("Unknown (...)") so they can be removed.
/// One instance per editor: it keeps the view (combos / checklist) and the filter.
/// </summary>
internal sealed class AssignmentEditor {
    public const ImUiTone CharacterTone = ImUiTone.Info;
    public const ImUiTone GroupTone = ImUiTone.Success;

    private bool _checklist;
    private string _filter = string.Empty;

    /// <summary>Texts of one use of the editor.</summary>
    /// <param name="Empty">Summary when nobody is assigned.</param>
    public readonly record struct Texts(string Empty, string CharactersTooltip, string GroupsTooltip);

    private static float Scale => ImGuiHelpers.GlobalScale;

    /// <summary>Back to the combos, without a filter (an editor opening another item).</summary>
    public void ResetView() {
        _checklist = false;
        _filter = string.Empty;
    }

    /// <summary>"Ana, Bia +3 · Healers", or <paramref name="empty"/>.</summary>
    public static string Summary(IReadOnlyList<ulong> cids, IReadOnlyList<string> groupIds, IReadOnlyList<Character> characters, string empty) {
        static string Few(List<string> names) => names.Count switch {
            0 => string.Empty,
            <= 3 => string.Join(", ", names),
            _ => $"{string.Join(", ", names.Take(3))} +{names.Count - 3}",
        };
        var chars = Few(cids.Select(cid => characters.FirstOrDefault(c => c.Cid == cid)?.Name ?? "?").ToList());
        var groups = Few(groupIds.ToList());
        var parts = new[] { chars, groups }.Where(p => p.Length > 0).ToList();
        return parts.Count == 0 ? empty : string.Join("  ·  ", parts);
    }

    /// <summary>"Ana", "Ana +2", or <paramref name="empty"/>: first assigned name and how many more.</summary>
    public static string Short(IReadOnlyList<ulong> cids, IReadOnlyList<string> groupIds, IReadOnlyList<Character> characters, string empty) {
        var names = cids.Select(cid => characters.FirstOrDefault(c => c.Cid == cid)?.Name ?? "?").Concat(groupIds).ToList();
        return names.Count switch {
            0 => empty,
            1 => names[0],
            _ => $"{names[0]} +{names.Count - 1}",
        };
    }

    /// <param name="charactersTaken">Characters that cannot be added here, with the reason ("On point 2").</param>
    /// <param name="groupsTaken">Groups that cannot be added here, with the reason.</param>
    /// <returns>True when the assignment changed.</returns>
    public bool Draw(string id, List<ulong> cids, List<string> groupIds,
        IReadOnlyList<Character> characters, IReadOnlyList<CidGroup> groups,
        IReadOnlyDictionary<ulong, string> charactersTaken, IReadOnlyDictionary<string, string> groupsTaken, Texts texts) {
        var icon = _checklist ? FontAwesomeIcon.CaretSquareDown : FontAwesomeIcon.ListUl;
        ImGui.AlignTextToFramePadding();
        ImUi.TextMuted(Summary(cids, groupIds, characters, texts.Empty));
        ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX(), ImGui.GetContentRegionMax().X - ImUi.GetIconButtonWidth(icon)));
        if (ImUi.IconButton(icon, $"##{id}AssignView", _checklist ? "Show as combos" : "Show as a checklist of every character and group"))
            _checklist = !_checklist;

        return _checklist
            ? DrawChecklist(id, cids, groupIds, characters, groups, charactersTaken, groupsTaken)
            : DrawCombos(id, cids, groupIds, characters, groups, charactersTaken, groupsTaken, texts);
    }

    private static bool DrawCombos(string id, List<ulong> cids, List<string> groupIds,
        IReadOnlyList<Character> characters, IReadOnlyList<CidGroup> groups,
        IReadOnlyDictionary<ulong, string> charactersTaken, IReadOnlyDictionary<string, string> groupsTaken, Texts texts) {
        var changed = false;
        var labelWidth = MathF.Max(ImGui.CalcTextSize("CHARACTERS").X, ImGui.CalcTextSize("GROUPS").X) + ImGui.GetStyle().ItemSpacing.X * 2;

        var characterCids = new List<ulong>();
        var characterOptions = new List<ImUi.MultiComboOption>();
        foreach (var character in characters) {
            var on = cids.Contains(character.Cid);
            characterCids.Add(character.Cid);
            characterOptions.Add(new ImUi.MultiComboOption(character.Name, on,
                !on && charactersTaken.TryGetValue(character.Cid, out var reason) ? reason : null));
        }
        foreach (var cid in cids.Where(cid => characters.All(c => c.Cid != cid))) {
            characterCids.Add(cid);
            characterOptions.Add(new ImUi.MultiComboOption($"Unknown ({cid})", true,
                Tooltip: "Not in the character list anymore. Uncheck to remove it"));
        }

        ComboLabel("CHARACTERS", texts.CharactersTooltip, CharacterTone, labelWidth);
        ImGui.SetNextItemWidth(-1);
        foreach (var index in ImUi.MultiSearchCombo($"##{id}AssignChars", characterOptions,
                     characters.Count == 0 ? "No character yet" : "Nobody", searchHint: "Search characters...")) {
            if (characterOptions[index].Checked) cids.Remove(characterCids[index]);
            else cids.AddUnique(characterCids[index]);
            changed = true;
        }

        var groupNames = new List<string>();
        var groupOptions = new List<ImUi.MultiComboOption>();
        foreach (var group in groups) {
            var on = groupIds.Contains(group.Name);
            groupNames.Add(group.Name);
            groupOptions.Add(new ImUi.MultiComboOption(group.Name, on,
                !on && groupsTaken.TryGetValue(group.Name, out var reason) ? reason : null, $"{group.Cids.Count} character(s)"));
        }
        foreach (var name in groupIds.Where(name => groups.All(g => g.Name != name))) {
            groupNames.Add(name);
            groupOptions.Add(new ImUi.MultiComboOption($"Unknown ({name})", true,
                Tooltip: "This group does not exist anymore. Uncheck to remove it"));
        }

        ComboLabel("GROUPS", texts.GroupsTooltip, GroupTone, labelWidth);
        ImGui.SetNextItemWidth(-1);
        foreach (var index in ImUi.MultiSearchCombo($"##{id}AssignGroups", groupOptions,
                     groups.Count == 0 ? "No group yet (create groups on the Characters page)" : "None", searchHint: "Search groups...")) {
            if (groupOptions[index].Checked) groupIds.Remove(groupNames[index]);
            else groupIds.AddUnique(groupNames[index]);
            changed = true;
        }
        return changed;
    }

    private static void ComboLabel(string text, string tooltip, ImUiTone tone, float width) {
        ImGui.AlignTextToFramePadding();
        using (ImRaii.PushColor(ImGuiCol.Text, ImUi.ToneColor(tone)))
            ImGui.Text(text);
        ImUi.ToolTip(tooltip);
        ImGui.SameLine(width);
    }

    private bool DrawChecklist(string id, List<ulong> cids, List<string> groupIds,
        IReadOnlyList<Character> characters, IReadOnlyList<CidGroup> groups,
        IReadOnlyDictionary<ulong, string> charactersTaken, IReadOnlyDictionary<string, string> groupsTaken) {
        var changed = false;
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint($"##{id}AssignFilter", "Filter characters and groups", ref _filter, 64);
        var filter = _filter.Trim();
        bool Shown(string name) => filter.Length == 0 || name.Contains(filter, StringComparison.OrdinalIgnoreCase);

        var shownCharacters = characters.Where(c => Shown(c.Name)).ToList();
        var unknown = cids.Where(cid => characters.All(c => c.Cid != cid)).ToList();
        var shownGroups = groups.Where(g => Shown(g.Name)).ToList();
        var unknownGroups = groupIds.Where(name => groups.All(g => g.Name != name)).ToList();

        var columns = Math.Max(1, (int)(ImGui.GetContentRegionAvail().X / (150 * Scale)));
        var rows = (shownCharacters.Count + unknown.Count + columns - 1) / columns + (shownGroups.Count + unknownGroups.Count + columns - 1) / columns + 2;
        var height = Math.Min(rows, 10) * ImGui.GetFrameHeightWithSpacing() + ImGui.GetStyle().WindowPadding.Y * 2;

        using var box = ImRaii.Child($"##{id}AssignChecklist", new Vector2(-1, height), true);
        if (!box) return false;

        ImUi.SectionLabel($"Characters {cids.Count}", CharacterTone);
        if (shownCharacters.Count + unknown.Count == 0) {
            ImUi.TextMuted(filter.Length > 0 ? "No match" : "No character yet");
        } else if (ImGui.BeginTable($"##{id}AssignCharsTable", columns, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoSavedSettings)) {
            foreach (var character in shownCharacters) {
                ImGui.TableNextColumn();
                var on = cids.Contains(character.Cid);
                var reason = !on && charactersTaken.TryGetValue(character.Cid, out var r) ? r : null;
                using (ImRaii.Disabled(reason != null)) {
                    if (ImGui.Checkbox($"{character.Name}##{id}Char{character.Cid}", ref on)) {
                        if (on) cids.AddUnique(character.Cid);
                        else cids.Remove(character.Cid);
                        changed = true;
                    }
                }
                if (reason != null)
                    ImUi.ToolTip(reason);
            }
            foreach (var cid in unknown) {
                ImGui.TableNextColumn();
                var on = true;
                if (ImGui.Checkbox($"Unknown ({cid})##{id}Char{cid}", ref on) && !on) {
                    cids.Remove(cid);
                    changed = true;
                }
                ImUi.ToolTip("Not in the character list anymore. Uncheck to remove it");
            }
            ImGui.EndTable();
        }

        ImGui.Spacing();
        ImUi.SectionLabel($"Groups {groupIds.Count}", GroupTone);
        if (shownGroups.Count + unknownGroups.Count == 0) {
            ImUi.TextMuted(filter.Length > 0 ? "No match" : "No group yet (create groups on the Characters page)");
        } else if (ImGui.BeginTable($"##{id}AssignGroupsTable", columns, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoSavedSettings)) {
            foreach (var group in shownGroups) {
                ImGui.TableNextColumn();
                var on = groupIds.Contains(group.Name);
                var reason = !on && groupsTaken.TryGetValue(group.Name, out var r) ? r : null;
                using (ImRaii.Disabled(reason != null)) {
                    if (ImGui.Checkbox($"{group.Name}##{id}Group{group.Name}", ref on)) {
                        if (on) groupIds.AddUnique(group.Name);
                        else groupIds.Remove(group.Name);
                        changed = true;
                    }
                }
                ImUi.ToolTip(reason ?? $"{group.Cids.Count} character(s)");
            }
            foreach (var name in unknownGroups) {
                ImGui.TableNextColumn();
                var on = true;
                if (ImGui.Checkbox($"Unknown ({name})##{id}Group{name}", ref on) && !on) {
                    groupIds.Remove(name);
                    changed = true;
                }
                ImUi.ToolTip("This group does not exist anymore. Uncheck to remove it");
            }
            ImGui.EndTable();
        }
        return changed;
    }
}
