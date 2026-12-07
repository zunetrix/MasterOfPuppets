using System.Collections.Generic;

namespace MasterOfPuppets;

public static partial class MopCommandsHelper {
    private static List<MopAction> GetGameActions() =>
    [
        new MopAction {
            Category = MopActionCategory.GameAction,
            TextCommand = "/fashion \"Item Name\"",
            SuggestionCommand = "/fashion ",
            Example = """
            /fashion "Fat Cat Parasol"
            /fashion "Archangel Wings"
            """,
            Notes = """
            Game command: equips a fashion accessory (parasol, wings...) by name.
            """
        },
        new MopAction {
            Category = MopActionCategory.GameAction,
            TextCommand = "/facewear \"Item Name\"",
            SuggestionCommand = "/facewear ",
            Example = """
            /facewear "Groovy Glasses"
            /facewear "Pince-nez"
            """,
            Notes = """
            Game command: equips facewear (glasses) by name.
            """
        },
        new MopAction {
            Category = MopActionCategory.GameAction,
            TextCommand = "/mount \"Mount Name\"",
            SuggestionCommand = "/mount ",
            Example = """
            /mount "company chocobo"
            /mount "behemoth"
            """,
            Notes = """
            Game command: summons a mount by name.
            """
        },
        new MopAction {
            Category = MopActionCategory.GameAction,
            TextCommand = "/ac \"Skill Name\"",
            SuggestionCommand = "/ac ",
            Example = """
            /ac "Peloton"
            /action "Peloton"
            """,
            Notes = """
            Game command: uses a skill or action by name (/ac and /action are the same).
            For actions /ac cannot use, try /mopaction.
            """
        },
        new MopAction {
            Category = MopActionCategory.GameAction,
            TextCommand = "/gs change <gear set number>",
            SuggestionCommand = "/gs change ",
            Example = """
            /gs change 1
            /gs change 3
            """,
            Notes = """
            Game command: equips a gear set by number. To pull its items out of the inventory first, use /mop gs.
            """
        },
    ];
}
