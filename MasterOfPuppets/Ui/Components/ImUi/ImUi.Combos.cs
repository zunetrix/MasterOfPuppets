using System;
using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace MasterOfPuppets;

public static partial class ImUi {
    private sealed class SearchComboState {
        public string Filter = string.Empty;
        public int Nav = -1;
        public readonly List<int> Matches = [];
    }

    // filter / keyboard state of each open search combo, keyed by ImGui id (dropped when the combo closes)
    private static readonly Dictionary<uint, SearchComboState> SearchCombos = [];

    /// <summary>
    /// Combo with a search field on top of the list. The field is focused when the combo opens; type to filter
    /// (case-insensitive), Up/Down move the highlight, Enter picks it, Escape closes. The state is kept per id,
    /// so no instance is needed. <paramref name="placeholder"/> is shown muted while nothing is selected.
    /// </summary>
    /// <returns>True on the frame an option is picked.</returns>
    public static bool SearchCombo(
        string label,
        IReadOnlyList<string> options,
        ref string selected,
        string? placeholder = null,
        int maxVisible = 8,
        string searchHint = "Search...") {
        var id = ImGui.GetID(label);
        var isPlaceholder = string.IsNullOrEmpty(selected);
        var preview = isPlaceholder ? placeholder ?? string.Empty : selected;

        bool open;
        // read by BeginCombo (preview text, popup border), popped before the list is drawn
        using (ImRaii.PushColor(ImGuiCol.Text, MutedTextColor, isPlaceholder)
                   .Push(ImGuiCol.Border, TextColor(BorderStrongAlpha)))
        using (ImRaii.PushStyle(ImGuiStyleVar.PopupBorderSize, 1f)
                   .Push(ImGuiStyleVar.PopupRounding, Rounding * 0.5f)) {
            open = ImGui.BeginCombo(label, preview, ImGuiComboFlags.HeightLargest);
        }

        if (!open) {
            SearchCombos.Remove(id);
            return false;
        }

        var changed = false;
        var close = false;
        try {
            var appearing = ImGui.IsWindowAppearing();
            if (!SearchCombos.TryGetValue(id, out var state)) {
                if (SearchCombos.Count > 64) SearchCombos.Clear();
                state = SearchCombos[id] = new SearchComboState();
            }

            if (appearing) ImGui.SetKeyboardFocusHere();
            ImGui.SetNextItemWidth(-1);
            var filterChanged = ImGui.InputTextWithHint("##search", searchHint, ref state.Filter, 128);

            if (appearing || filterChanged) {
                state.Matches.Clear();
                for (var i = 0; i < options.Count; i++) {
                    if (state.Filter.Length == 0 || options[i].Contains(state.Filter, StringComparison.OrdinalIgnoreCase))
                        state.Matches.Add(i);
                }
                // highlight the current value when opening, the first match while typing
                state.Nav = filterChanged ? (state.Matches.Count > 0 ? 0 : -1) : IndexOfOption(state.Matches, options, selected);
            }

            var navMoved = false;
            if (state.Matches.Count > 0) {
                if (ImGui.IsKeyPressed(ImGuiKey.DownArrow)) {
                    state.Nav = Math.Min(state.Nav + 1, state.Matches.Count - 1);
                    navMoved = true;
                } else if (ImGui.IsKeyPressed(ImGuiKey.UpArrow)) {
                    state.Nav = Math.Max(state.Nav - 1, 0);
                    navMoved = true;
                }
            }

            if (!appearing && (ImGui.IsKeyPressed(ImGuiKey.Enter) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter))) {
                if (state.Nav >= 0 && state.Nav < state.Matches.Count) {
                    selected = options[state.Matches[state.Nav]];
                    changed = true;
                }
                close = true;
            } else if (!appearing && ImGui.IsKeyPressed(ImGuiKey.Escape)) {
                close = true;
            }

            var rows = Math.Clamp(state.Matches.Count, 3, Math.Max(3, maxVisible));
            var listHeight = rows * ImGui.GetTextLineHeightWithSpacing() + ImGui.GetStyle().ItemSpacing.Y;
            using (var child = ImRaii.Child("##searchComboList", new Vector2(-1, listHeight), false)) {
                if (child) {
                    if (state.Matches.Count == 0)
                        TextMuted(options.Count == 0 ? "No options" : "No results");

                    var navHighlight = ImGui.GetColorU32(ImGuiCol.HeaderHovered);
                    for (var n = 0; n < state.Matches.Count; n++) {
                        var option = options[state.Matches[n]];
                        var isSelected = option == selected;
                        var isNav = n == state.Nav;
                        using var itemId = ImRaii.PushId(state.Matches[n]);
                        using (ImRaii.PushColor(ImGuiCol.Header, navHighlight, isNav && !isSelected)) {
                            if (ImGui.Selectable(option, isSelected || isNav)) {
                                selected = option;
                                changed = true;
                                close = true;
                            }
                        }
                        if (ImGui.IsItemHovered() && ImGui.GetIO().MouseDelta != Vector2.Zero)
                            state.Nav = n;
                        if (isNav && (navMoved || appearing))
                            ImGui.SetScrollHereY();
                    }
                }
            }

            if (close) ImGui.CloseCurrentPopup();
        } finally {
            ImGui.EndCombo();
        }

        if (close) SearchCombos.Remove(id);
        return changed;
    }

    private static int IndexOfOption(List<int> matches, IReadOnlyList<string> options, string value) {
        for (var n = 0; n < matches.Count; n++) {
            if (options[matches[n]] == value) return n;
        }
        return -1;
    }
}
