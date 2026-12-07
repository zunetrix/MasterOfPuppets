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

/// <summary>
/// Searchable command reference: category tree on the left, the selected command's usage, example and notes on the right.
/// Shared by the Slash Commands and Macro Commands pages; each instance keeps its own search and selection.
/// </summary>
internal sealed class CommandReferenceView {
    private readonly string _id;
    private readonly Func<IReadOnlyList<MopAction>> _source;

    private string _search = string.Empty;
    private List<MopAction> _filtered = [];
    private MopAction? _selected;

    // "Try it" input: the command text to run, reset to the entry's suggestion when the selection changes
    private MopAction? _tryFor;
    private string _tryText = string.Empty;

    /// <summary>
    /// Enables the "Try it" section: runs the edited command text. Leave null for a read-only reference.
    /// </summary>
    public Action<string>? Run { get; init; }

    /// <summary>Which entries can be tried (default: those whose suggestion starts with "/").</summary>
    public Func<MopAction, bool> CanRun { get; init; } = a => a.SuggestionCommand.TrimStart().StartsWith('/');

    /// <summary>Entries that only run while Ctrl is held (logout, shutdown...).</summary>
    public Func<MopAction, bool> NeedsCtrl { get; init; } = _ => false;

    /// <summary>Allows several lines in the "Try it" input (macro actions run line by line).</summary>
    public bool Multiline { get; init; }

    /// <summary>Extra line under the "Try it" input explaining where the command runs.</summary>
    public string? TryHint { get; init; }

    /// <summary>Optional buttons drawn after Run (e.g. Stop).</summary>
    public Action? DrawTryButtons { get; init; }

    /// <param name="id">ImGui id scope, unique per page.</param>
    /// <param name="source">The entries to show; read every frame, so late registrations appear.</param>
    public CommandReferenceView(string id, Func<IReadOnlyList<MopAction>> source) {
        _id = id;
        _source = source;
    }

    /// <summary>Draws the search bar; <paramref name="drawHeaderButtons"/> adds buttons on the same line.</summary>
    public void Draw(Action? drawHeaderButtons = null) {
        using var idScope = ImRaii.PushId(_id);
        var all = _source();

        ImGui.Spacing();
        ImGui.SetNextItemWidth(250 * ImGuiHelpers.GlobalScale);
        if (ImGui.InputTextWithHint("##Search", Language.SearchInputLabel, ref _search, 255, ImGuiInputTextFlags.AutoSelectAll))
            _filtered = Filter(all, _search);

        if (drawHeaderButtons != null) {
            ImGui.SameLine();
            drawHeaderButtons();
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        var isFiltered = !string.IsNullOrEmpty(_search);
        var entries = isFiltered ? _filtered : all;
        if (_selected == null || !all.Contains(_selected))
            _selected = all.FirstOrDefault();

        DrawList(entries, isFiltered);
        ImGui.SameLine();
        DrawDetails(_selected);
    }

    private static List<MopAction> Filter(IReadOnlyList<MopAction> all, string search) =>
        all.Where(a => a.TextCommand.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || a.SuggestionCommand.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || a.Example.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || a.Notes.Contains(search, StringComparison.OrdinalIgnoreCase))
           .ToList();

    private void DrawList(IReadOnlyList<MopAction> entries, bool isFiltered) {
        using var child = ImRaii.Child("##List", ImGuiHelpers.ScaledVector2(260, 0), true);
        if (!child) return;

        if (entries.Count == 0) {
            ImGui.TextDisabled("No commands found");
            return;
        }

        foreach (var category in entries.GroupBy(a => a.Category)) {
            // while searching every matching category is open, so all results are visible
            if (isFiltered) ImGui.SetNextItemOpen(true);
            if (ImGui.CollapsingHeader($"{category.Key.DisplayName()} ({category.Count()})##Category{category.Key}")) {
                if (isFiltered) {
                    foreach (var action in category)
                        DrawSelectable(action);
                } else {
                    DrawSubCategories(category);
                }
            }

            ImGui.Spacing();
        }
    }

    private void DrawSubCategories(IGrouping<MopActionCategory, MopAction> category) {
        foreach (var subGroup in category.GroupBy(a => a.SubCategory).OrderBy(g => g.Key)) {
            if (subGroup.Key == MopActionSubCategory.None) {
                foreach (var action in subGroup)
                    DrawSelectable(action);
                continue;
            }

            using var treeNode = ImRaii.TreeNode($"{subGroup.Key.DisplayName()}##Sub{category.Key}{subGroup.Key}");
            if (!treeNode.Success) continue;
            foreach (var action in subGroup)
                DrawSelectable(action);
        }
    }

    private void DrawSelectable(MopAction action) {
        var isSelected = ReferenceEquals(_selected, action);
        using var id = ImRaii.PushId(action.GetHashCode());
        using (ThemeManager.PushSelectionColors(isSelected)) {
            if (ImGui.Selectable(ListLabel(action), isSelected))
                _selected = action;
        }
        if (!string.IsNullOrWhiteSpace(action.Notes))
            ImUi.ToolTip(FirstLine(action.Notes));
    }

    private static string ListLabel(MopAction action) =>
        string.IsNullOrWhiteSpace(action.SuggestionCommand) ? action.TextCommand : action.SuggestionCommand.Trim();

    private static string FirstLine(string text) {
        var trimmed = text.TrimStart();
        var end = trimmed.IndexOf('\n');
        return (end < 0 ? trimmed : trimmed[..end]).TrimEnd();
    }

    private void DrawDetails(MopAction? action) {
        using var group = ImRaii.Group();
        using var child = ImRaii.Child("##Details", new Vector2(0, 0));
        if (!child || action == null) return;

        ImUi.DrawColoredBanner(action.TextCommand, ThemeManager.Resolve(ImGuiCol.Header, Style.Components.ButtonBlueHovered));
        ImGui.Spacing();
        using var indent = ImRaii.PushIndent();

        ImGui.TextDisabled("Usage");
        if (ImUi.IconButton(FontAwesomeIcon.Copy, "##CopyUsage", "Copy command"))
            CopyToClipboard(ListLabel(action));
        ImGui.SameLine();
        ImGui.TextWrapped(action.TextCommand);

        if (!string.IsNullOrWhiteSpace(action.Notes)) {
            Section("Description");
            ImGui.TextWrapped(action.Notes.Trim());
        }

        if (Run != null && CanRun(action))
            DrawTryIt(action);

        if (!string.IsNullOrWhiteSpace(action.Example)) {
            Section("Example");
            ImGui.TextWrapped(action.Example.Trim());
            if (ImGui.IsItemClicked())
                CopyToClipboard(action.Example.Trim());
            ImUi.ToolTip(Language.ClickToCopy);
        }
    }

    private void DrawTryIt(MopAction action) {
        if (!ReferenceEquals(_tryFor, action)) {
            _tryFor = action;
            _tryText = ListLabel(action);
        }

        Section("Try it");

        var buttonsWidth = ImUi.GetIconButtonWidth(FontAwesomeIcon.Play) * (DrawTryButtons != null ? 3 : 2)
            + ImGui.GetStyle().ItemSpacing.X * (DrawTryButtons != null ? 3 : 2);
        var inputWidth = Math.Max(100 * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X - buttonsWidth);
        bool submitted;
        if (Multiline) {
            var lines = Math.Clamp(_tryText.Split('\n').Length, 1, 8);
            ImGui.InputTextMultiline("##TryText", ref _tryText, 2048,
                new Vector2(inputWidth, (lines + 1) * ImGui.GetTextLineHeight() + ImGui.GetStyle().FramePadding.Y * 2));
            submitted = false;
        } else {
            ImGui.SetNextItemWidth(inputWidth);
            submitted = ImGui.InputText("##TryText", ref _tryText, 512, ImGuiInputTextFlags.EnterReturnsTrue);
        }

        var text = _tryText.Trim();
        var needsCtrl = NeedsCtrl(action);
        var blocked = text.Length == 0 || (needsCtrl && !ImGui.GetIO().KeyCtrl);

        ImGui.SameLine();
        using (ImRaii.Disabled(blocked)) {
            var tooltip = needsCtrl ? "Hold Ctrl and click to run" : "Run";
            if ((ImUi.IconButton(FontAwesomeIcon.Play, "##TryRun", tooltip) || (submitted && !blocked)) && !blocked)
                Run!(text);
        }

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Copy, "##TryCopy", "Copy"))
            CopyToClipboard(text);

        if (DrawTryButtons != null) {
            ImGui.SameLine();
            DrawTryButtons();
        }

        var hint = needsCtrl ? $"{TryHint} Hold Ctrl to enable Run.".Trim() : TryHint;
        if (!string.IsNullOrEmpty(hint)) {
            using var color = ImRaii.PushColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled));
            ImGui.TextWrapped(hint);
        }
    }

    private static void Section(string title) {
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.TextDisabled(title);
    }

    private static void CopyToClipboard(string text) {
        ImGui.SetClipboardText(text);
        DalamudApi.ShowNotification(Language.ClipboardCopyMessage, NotificationType.Info, 5000);
    }
}
