using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

using Dalamud.Interface.ImGuiNotification;

namespace MasterOfPuppets;

/// <summary>What a batch edit finds in the selected macros: how many matches, in which macros.</summary>
internal readonly record struct MacroBatchPreview(int Occurrences, IReadOnlyList<string> MacroNames) {
    public static readonly MacroBatchPreview Empty = new(0, []);
}

/// <summary>
/// The text to look for in a batch edit. <see cref="WholeWord"/> skips matches glued to letters, digits or "_"
/// on either side, so "target" does not match inside "/moptarget".
/// </summary>
internal readonly record struct MacroBatchFind(string Text, bool IgnoreCase, bool WholeWord) {
    public bool IsEmpty => string.IsNullOrWhiteSpace(Text);

    public Regex ToRegex() {
        var pattern = Regex.Escape(Text);
        if (WholeWord) pattern = $@"(?<!\w){pattern}(?!\w)";
        return new Regex(pattern, (IgnoreCase ? RegexOptions.IgnoreCase : RegexOptions.None) | RegexOptions.CultureInvariant);
    }
}

/// <summary>Batch edits of the selected macros. Each edit that changes something backs up the macros first.</summary>
internal partial class MacroManager {
    public MacroBatchPreview PreviewReplaceInActions(MacroBatchFind find) =>
        Preview(find, macro => macro.Commands.Select(c => c.Actions));

    public MacroBatchPreview PreviewReplaceInTags(MacroBatchFind find) =>
        Preview(find, macro => macro.Tags);

    private MacroBatchPreview Preview(MacroBatchFind find, Func<Macro, IEnumerable<string?>> texts) {
        if (find.IsEmpty) return MacroBatchPreview.Empty;

        var regex = find.ToRegex();
        var total = 0;
        var names = new List<string>();
        foreach (var macro in GetSelectedMacros()) {
            var count = texts(macro).Sum(t => string.IsNullOrEmpty(t) ? 0 : regex.Count(t));
            if (count == 0) continue;
            total += count;
            names.Add(macro.Name);
        }
        return new MacroBatchPreview(total, names);
    }

    /// <summary>Replaces <paramref name="find"/> in the actions of the selected macros. Returns the macros changed, or -1 when the backup failed.</summary>
    public int ReplaceInSelectedMacrosActions(MacroBatchFind find, string replace) {
        if (find.IsEmpty) return 0;
        var regex = find.ToRegex();

        return ApplyBatch($"Replaced \"{find.Text}\" by \"{replace}\" in the actions of {{0}} macro(s)",
            macro => {
                var changed = false;
                foreach (var command in macro.Commands) {
                    if (string.IsNullOrEmpty(command.Actions) || !regex.IsMatch(command.Actions)) continue;
                    command.Actions = regex.Replace(command.Actions, _ => replace);
                    changed = true;
                }
                return changed;
            },
            macro => macro.Commands.Any(c => !string.IsNullOrEmpty(c.Actions) && regex.IsMatch(c.Actions)));
    }

    /// <inheritdoc cref="ReplaceInSelectedMacrosActions"/>
    public int ReplaceInSelectedMacrosTags(MacroBatchFind find, string replace) {
        if (find.IsEmpty) return 0;
        var regex = find.ToRegex();

        return ApplyBatch($"Replaced \"{find.Text}\" by \"{replace}\" in the tags of {{0}} macro(s)",
            macro => {
                var changed = false;
                for (var i = 0; i < macro.Tags.Count; i++) {
                    var tag = macro.Tags[i];
                    if (string.IsNullOrEmpty(tag) || !regex.IsMatch(tag)) continue;
                    macro.Tags[i] = regex.Replace(tag, _ => replace).Trim();
                    changed = true;
                }
                // a replace can turn two tags into the same one, or a tag into nothing
                macro.Tags = macro.Tags.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                return changed;
            },
            macro => macro.Tags.Any(t => !string.IsNullOrEmpty(t) && regex.IsMatch(t)));
    }

    /// <inheritdoc cref="ReplaceInSelectedMacrosActions"/>
    public int RemoveTagFromSelectedMacros(string tagToRemove) {
        if (string.IsNullOrWhiteSpace(tagToRemove)) return 0;
        bool Matches(string t) => string.Equals(t?.Trim(), tagToRemove.Trim(), StringComparison.OrdinalIgnoreCase);

        return ApplyBatch($"Removed tag \"{tagToRemove}\" from {{0}} macro(s)",
            macro => macro.Tags.RemoveAll(Matches) > 0,
            macro => macro.Tags.Any(Matches));
    }

    /// <inheritdoc cref="ReplaceInSelectedMacrosActions"/>
    public int AddTagToSelectedMacros(string tag) {
        tag = tag.Trim();
        if (tag.Length == 0) return 0;
        bool Has(Macro m) => m.Tags.Any(t => string.Equals(t?.Trim(), tag, StringComparison.OrdinalIgnoreCase));

        return ApplyBatch($"Added tag \"{tag}\" to {{0}} macro(s)",
            macro => {
                if (Has(macro)) return false;
                macro.Tags.Add(tag);
                return true;
            },
            macro => !Has(macro));
    }

    /// <summary>
    /// Runs <paramref name="edit"/> on each selected macro after a backup, when <paramref name="wouldChange"/>
    /// says at least one would change (no backup for an edit that does nothing).
    /// </summary>
    private int ApplyBatch(string doneMessage, Func<Macro, bool> edit, Func<Macro, bool> wouldChange) {
        var selected = GetSelectedMacros();
        if (!selected.Any(wouldChange)) {
            DalamudApi.ShowNotification("Nothing to change in the selected macros", NotificationType.Info, 4000);
            return 0;
        }

        if (!BackupMacros(notify: false)) {
            DalamudApi.ShowNotification("Batch edit cancelled: the backup of your macros failed", NotificationType.Error, 8000);
            return -1;
        }

        var affected = selected.Count(edit);
        _configSync.Save();
        DalamudApi.ShowNotification(string.Format(doneMessage, affected), NotificationType.Success, 5000);
        return affected;
    }
}
