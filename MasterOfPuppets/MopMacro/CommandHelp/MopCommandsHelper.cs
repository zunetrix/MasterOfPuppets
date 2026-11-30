using System.Collections.Generic;
using System.Linq;

namespace MasterOfPuppets;

public static partial class MopCommandsHelper {
    private static List<MopAction> _slashCommandDocs = new();
    private static List<MopAction>? _actions;

    /// <summary>
    /// Help entries for the Help page and autocomplete. Slash commands (/mop, /mopbr*, /mop subcommands) document
    /// themselves in their definitions (<see cref="PluginCommandManager"/>); the rest here are used inside macros.
    /// </summary>
    public static List<MopAction> Actions => _actions ??= [
        .. _slashCommandDocs.Where(a => a.Category == MopActionCategory.Interface),
        .. _slashCommandDocs.Where(a => a.Category == MopActionCategory.PluginCommand),
        .. GetChatSyncCommands(),
        .. GetMacroActions(),
        .. GetGameActions(),
    ];

    /// <summary>Called by <see cref="PluginCommandManager"/> once its commands are registered.</summary>
    internal static void SetSlashCommandDocs(IEnumerable<MopAction> docs) {
        _slashCommandDocs = docs.ToList();
        _actions = null;
    }

    public static List<string> GetSuggestionCommands() {
        return Actions
            .Select(a => a.SuggestionCommand)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct()
            .ToList();
    }
}

public class MopAction {
    public MopActionCategory Category;
    public MopActionSubCategory SubCategory;
    public string TextCommand { get; set; } = string.Empty;
    public string SuggestionCommand { get; set; } = string.Empty;
    public string Example { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
}

public enum MopActionCategory {
    PluginCommand,
    MacroAction,
    Interface,
    ChatSyncCommand,
    GameAction,
}

public enum MopActionSubCategory {
    None,

    // PluginCommand
    Movement,
    Target,
    Party,
    HousingAndTravel,
    Broadcast,
    ExitActions,
    Settings,

    // MacroAction
    FlowControl,
    Variables,
    RenderAndCamera,
}
