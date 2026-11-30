using System.Numerics;

namespace MasterOfPuppets;

/// <summary>/mop subcommands: Pages and windows.</summary>
internal static class UiCommands {
    public static void Register(SubcommandRegistry r, Plugin plugin) {
        r.Add("macro", _ => plugin.Windows.TogglePage(Pages.Macros))
            .Doc(MopActionSubCategory.None, "Toggle the macros page", category: MopActionCategory.Interface);

        r.Add("queue", _ => plugin.Windows.Toggle<MacroQueueWindow>())
            .Doc(new MopAction {
                Category = MopActionCategory.Interface,
                TextCommand = "/mop queue",
                SuggestionCommand = "/mop queue",
                Example = """
                /mop queue
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Toggle macro queue window
                """
            });

        r.Add("actions", _ => plugin.Windows.Toggle<ActionsBroadcastWindow>())
            .Doc(new MopAction {
                Category = MopActionCategory.Interface,
                TextCommand = "/mop actions",
                SuggestionCommand = "/mop actions",
                Example = """
                /mop actions
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Toggle actions broadcast window
                """
            });

        r.Add("settings", _ => plugin.Windows.TogglePage(Pages.Settings))
            .Doc(new MopAction {
                Category = MopActionCategory.Interface,
                TextCommand = "/mop settings",
                SuggestionCommand = "/mop settings",
                Example = """
                /mop settings
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Toggle settings window
                """
            });

        r.Add("monitor", _ => plugin.Windows.TogglePage(Pages.PeerMonitor))
            .Alias("peer")
            .Doc(new MopAction {
                Category = MopActionCategory.Interface,
                TextCommand = "/mop monitor",
                SuggestionCommand = "/mop monitor",
                Example = """
                /mop monitor
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Toggle peer monitor window
                """
            });

        r.Add("launcher", _ => plugin.Windows.TogglePage(Pages.XivLauncher))
            .Doc(new MopAction {
                Category = MopActionCategory.Interface,
                TextCommand = "/mop launcher",
                SuggestionCommand = "/mop launcher",
                Example = """
                /mop launcher
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Toggle XIV launcher window
                """
            });

        r.Add("gamesettings", _ => plugin.Windows.TogglePage(Pages.GameSettings))
            .Doc(new MopAction {
                Category = MopActionCategory.Interface,
                TextCommand = "/mop gamesettings",
                SuggestionCommand = "/mop gamesettings",
                Example = """
                /mop gamesettings
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Toggle game settings profile window
                """
            });

        r.Add("resetwindow", _ => {
            var main = plugin.Windows.Get<MainWindow>();
            main.Position = new Vector2(10, 10);
            DalamudApi.Framework.RunOnTick(() => main.Position = null, delayTicks: 3);
        })
            .Doc(new MopAction {
                Category = MopActionCategory.Interface,
                TextCommand = "/mop resetwindow",
                SuggestionCommand = "/mop resetwindow",
                Example = """
                /mop resetwindow
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Resets window position
                """
            });
    }
}
