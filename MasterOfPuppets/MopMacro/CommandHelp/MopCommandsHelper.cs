using System.Collections.Generic;
using System.Linq;

namespace MasterOfPuppets;

public static partial class MopCommandsHelper {
    private static List<MopAction> _slashCommandDocs = new();
    private static List<MopAction>? _slashCommands;
    private static List<MopAction>? _macroCommands;
    private static List<MopAction>? _actions;

    /// <summary>
    /// Plugin slash commands (/mop, /mopbr*, /mop subcommands): Slash Commands page. They document themselves in
    /// their definitions (<see cref="PluginCommandManager"/>).
    /// </summary>
    public static List<MopAction> SlashCommands => _slashCommands ??= [
        .. _slashCommandDocs.Where(a => a.Category == MopActionCategory.PluginCommand),
        .. _slashCommandDocs.Where(a => a.Category == MopActionCategory.Interface),
    ];

    /// <summary>Commands only understood inside MoP macros (macro actions, chat sync, game actions): Macro Commands page.</summary>
    public static List<MopAction> MacroCommands => _macroCommands ??= [
        .. GetMacroActions(),
        .. GetChatSyncCommands(),
        .. GetGameActions(),
    ];

    /// <summary>Every help entry, for autocomplete.</summary>
    public static List<MopAction> Actions => _actions ??= [.. SlashCommands, .. MacroCommands];

    /// <summary>Called by <see cref="PluginCommandManager"/> once its commands are registered.</summary>
    internal static void SetSlashCommandDocs(IEnumerable<MopAction> docs) {
        _slashCommandDocs = docs.ToList();
        _slashCommands = null;
        _actions = null;
    }

    public static List<string> GetSuggestionCommands() {
        return Actions
            .Select(a => a.SuggestionCommand)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct()
            .ToList();
    }

    public static string DisplayName(this MopActionCategory category) => category switch {
        MopActionCategory.PluginCommand => "Plugin Commands",
        MopActionCategory.MacroAction => "Macro Actions",
        MopActionCategory.Interface => "Windows & Pages",
        MopActionCategory.ChatSyncCommand => "Chat Sync",
        MopActionCategory.GameAction => "Game Actions",
        _ => category.ToString(),
    };

    public static string DisplayName(this MopActionSubCategory subCategory) => subCategory switch {
        MopActionSubCategory.HousingAndTravel => "Housing & Travel",
        MopActionSubCategory.ExitActions => "Logout & Shutdown",
        MopActionSubCategory.FlowControl => "Flow Control",
        MopActionSubCategory.RenderAndCamera => "Render & Camera",
        MopActionSubCategory.GearAndItems => "Gear & Items",
        MopActionSubCategory.Settings => "Settings & System",
        _ => subCategory.ToString(),
    };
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
    Macros,
    Movement,
    Target,
    Party,
    HousingAndTravel,
    GearAndItems,
    Broadcast,
    ExitActions,
    Settings,

    // MacroAction
    FlowControl,
    Variables,
    RenderAndCamera,
}
