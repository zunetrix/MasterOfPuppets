using System.Collections.Generic;
using System.Linq;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

/// <summary>
/// Batch edits of the macros selected on the Macros page: replace in actions, replace in tags, add and remove
/// a tag. Each edit shows what it would change before applying, and backs up the macros first.
/// </summary>
internal class MacroBatchEditorWindow : ThemedWindow {
    private readonly MacroManager _macroManager;

    private string _findAction = string.Empty;
    private string _replaceAction = string.Empty;
    private bool _ignoreCaseAction;
    private bool _wholeWordAction;

    private string _findTag = string.Empty;
    private string _replaceTag = string.Empty;
    private bool _ignoreCaseTag;
    private bool _wholeWordTag;

    private string _addTag = string.Empty;
    private string _removeTag = string.Empty;

    // preview recomputed only when the search or the selection changes
    private (MacroBatchFind Find, int Selection) _actionPreviewKey;
    private MacroBatchPreview _actionPreview = MacroBatchPreview.Empty;
    private (MacroBatchFind Find, int Selection) _tagPreviewKey;
    private MacroBatchPreview _tagPreview = MacroBatchPreview.Empty;

    public MacroBatchEditorWindow(MacroManager macroManager) : base($"{Language.MacroBatchEditorTitle}###MopMacroBatchEditorWindow") {
        _macroManager = macroManager;

        Size = ImGuiHelpers.ScaledVector2(440, 560);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw() {
        var selected = _macroManager.GetSelectedMacros();
        // identity of the selection plus the current second: the previews follow (un)selected macros at once
        // and edits made elsewhere (editor, other clients) within a second
        var selectionKey = selected.Aggregate(selected.Count, (h, m) => h * 31 + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(m))
                           ^ (int)(System.Environment.TickCount64 / 1000);

        DrawSelection(selected);

        using (ImRaii.Disabled(selected.Count == 0)) {
            DrawReplaceActions(selectionKey);
            DrawReplaceTags(selectionKey);
            DrawAddRemoveTag(selected);
        }
    }

    private static void DrawSelection(List<Macro> selected) {
        using var card = ImUi.Card("Selected macros", FontAwesomeIcon.CheckSquare, trailing: $"{selected.Count}");
        if (selected.Count == 0) {
            ImUi.TextMuted("Select macros on the Macros page (checkboxes) to edit them here.");
            return;
        }

        if (ImUi.Section("Show selected##BatchSelectedList", selected.Count, defaultOpen: false)) {
            foreach (var macro in selected.Take(50))
                ImGui.BulletText(macro.Name);
            if (selected.Count > 50)
                ImUi.TextMuted($"... and {selected.Count - 50} more");
        }
        ImUi.TextMuted("A backup of all macros is made before each change.");
    }

    private void DrawReplaceActions(int selectionKey) {
        using var card = ImUi.Card("Replace in actions", FontAwesomeIcon.Code);

        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##FindAction", "Find", ref _findAction, 255);
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##ReplaceAction", "Replace with", ref _replaceAction, 255);
        ImGui.Checkbox("Ignore case##Action", ref _ignoreCaseAction);
        ImGui.SameLine();
        ImGui.Checkbox("Whole word##Action", ref _wholeWordAction);
        ImUi.HelpMarker("""
            Skips matches glued to letters, digits or _ on either side.
            Example: "target" whole word does not match inside "/moptarget".
            """);

        var find = new MacroBatchFind(_findAction, _ignoreCaseAction, _wholeWordAction);
        if (_actionPreviewKey != (find, selectionKey)) {
            _actionPreviewKey = (find, selectionKey);
            _actionPreview = _macroManager.PreviewReplaceInActions(find);
        }

        DrawPreview(find, _actionPreview, "##ActionPreview");
        using (ImRaii.Disabled(_actionPreview.Occurrences == 0)) {
            if (ImUi.ButtonStyled($"Replace {_actionPreview.Occurrences} match(es)##ApplyActions", ImUiTone.Primary))
                Applied(ref _actionPreviewKey, _macroManager.ReplaceInSelectedMacrosActions(find, _replaceAction));
        }
    }

    private void DrawReplaceTags(int selectionKey) {
        using var card = ImUi.Card("Replace in tags", FontAwesomeIcon.Tags);

        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##FindTag", "Find", ref _findTag, 255);
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##ReplaceTag", "Replace with", ref _replaceTag, 255);
        ImGui.Checkbox("Ignore case##Tag", ref _ignoreCaseTag);
        ImGui.SameLine();
        ImGui.Checkbox("Whole word##Tag", ref _wholeWordTag);

        var find = new MacroBatchFind(_findTag, _ignoreCaseTag, _wholeWordTag);
        if (_tagPreviewKey != (find, selectionKey)) {
            _tagPreviewKey = (find, selectionKey);
            _tagPreview = _macroManager.PreviewReplaceInTags(find);
        }

        DrawPreview(find, _tagPreview, "##TagPreview");
        using (ImRaii.Disabled(_tagPreview.Occurrences == 0)) {
            if (ImUi.ButtonStyled($"Replace {_tagPreview.Occurrences} match(es)##ApplyTags", ImUiTone.Primary))
                Applied(ref _tagPreviewKey, _macroManager.ReplaceInSelectedMacrosTags(find, _replaceTag));
        }
    }

    private void DrawAddRemoveTag(List<Macro> selected) {
        using var card = ImUi.Card("Add or remove a tag", FontAwesomeIcon.Tag);

        var buttonWidth = ImGui.CalcTextSize("Remove").X + ImGui.GetStyle().FramePadding.X * 2;
        var inputWidth = ImGui.GetContentRegionAvail().X - buttonWidth - ImGui.GetStyle().ItemSpacing.X;

        ImGui.SetNextItemWidth(inputWidth);
        var allTags = _macroManager.GetAllTags();
        ImUi.SearchCombo("##AddTagPick", allTags, ref _addTag, "Pick or type a tag below...");
        ImGui.SetNextItemWidth(inputWidth);
        ImGui.InputTextWithHint("##AddTagInput", "New tag", ref _addTag, 64);
        ImGui.SameLine();
        using (ImRaii.Disabled(string.IsNullOrWhiteSpace(_addTag))) {
            if (ImGui.Button("Add##AddTagBtn", new System.Numerics.Vector2(buttonWidth, 0)) &&
                _macroManager.AddTagToSelectedMacros(_addTag) > 0)
                _addTag = string.Empty;
        }

        ImGui.Spacing();

        // only the tags the selected macros have
        var selectedTags = selected
            .SelectMany(m => m.Tags)
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t.Trim())
            .Distinct(System.StringComparer.OrdinalIgnoreCase)
            .OrderBy(t => t)
            .ToList();
        ImGui.SetNextItemWidth(inputWidth);
        ImUi.SearchCombo("##RemoveTagPick", selectedTags, ref _removeTag, selectedTags.Count == 0 ? "No tags" : "Tag to remove...");
        ImGui.SameLine();
        using (ImRaii.Disabled(string.IsNullOrWhiteSpace(_removeTag)))
        using (ImRaii.PushColor(ImGuiCol.Button, Style.Components.ButtonDangerNormal)
                   .Push(ImGuiCol.ButtonHovered, Style.Components.ButtonDangerHovered)
                   .Push(ImGuiCol.ButtonActive, Style.Components.ButtonDangerActive)) {
            if (ImGui.Button("Remove##RemoveTagBtn", new System.Numerics.Vector2(buttonWidth, 0)) &&
                _macroManager.RemoveTagFromSelectedMacros(_removeTag) > 0)
                _removeTag = string.Empty;
        }
    }

    private static void DrawPreview(MacroBatchFind find, MacroBatchPreview preview, string id) {
        if (find.IsEmpty) {
            ImUi.TextMuted("Type the text to find.");
            return;
        }
        if (preview.Occurrences == 0) {
            ImUi.TextMuted("No match in the selected macros.");
            return;
        }

        if (ImUi.Section($"{preview.Occurrences} match(es) in {preview.MacroNames.Count} macro(s){id}", defaultOpen: false)) {
            foreach (var name in preview.MacroNames.Take(50))
                ImGui.BulletText(name);
            if (preview.MacroNames.Count > 50)
                ImUi.TextMuted($"... and {preview.MacroNames.Count - 50} more");
        }
    }

    // after an edit the macros changed: force the preview to be computed again
    private static void Applied(ref (MacroBatchFind, int) previewKey, int affected) {
        if (affected != 0) previewKey = default;
    }
}
