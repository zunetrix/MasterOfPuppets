using System;
using System.Collections.Generic;
using System.Numerics;

namespace MasterOfPuppets;

/// <summary>/mop subcommands: Pages and windows.</summary>
[AutoConstruct]
internal sealed partial class UiCommands : ISubcommandGroup {
    private readonly WindowManager _windows;

    public void Register(SubcommandRegistry r) {
        r.Add("macro", _ => _windows.TogglePage(Pages.Macros))
            .Doc(MopActionSubCategory.None, "Toggle the macros page", category: MopActionCategory.Interface);

        r.Add("queue", _ => _windows.Toggle<MacroQueueWindow>())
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

        r.Add("window", ctx => {
            var pageId = ResolvePageId(ctx.Rest(1));
            if (!_windows.TogglePageWindow(pageId))
                ctx.Fail(ctx.Rest(1));
        })
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.Interface,
                TextCommand = "/mop window <page>",
                SuggestionCommand = "/mop window ",
                Example = """
                /mop window emotes
                /mop window formation
                /mop window gamesettings
                """,
                Notes = $"""
                * This is a plugin command (works only on local clients)
                Toggles a main window page in its own window. The page stays detached from the main window until you dock it back.
                Pages: {string.Join(", ", PageAliases.Keys)}
                """
            });

        // shortcuts: /mop emotes == /mop window emotes
        foreach (var (name, pageId) in WindowShortcuts) {
            r.Add(name, _ => _windows.TogglePageWindow(pageId))
                .Doc(new MopAction {
                    Category = MopActionCategory.Interface,
                    TextCommand = $"/mop {name}",
                    SuggestionCommand = $"/mop {name}",
                    Example = $"""
                    /mop {name}
                    """,
                    Notes = $"""
                    * This is a plugin command (works only on local clients)
                    Toggles the {pageId} page in its own window (same as /mop window {name})
                    """
                });
        }

        r.Add("changelog", _ => _windows.Toggle<ChangelogWindow>())
            .Alias("whatsnew")
            .Doc(new MopAction {
                Category = MopActionCategory.Interface,
                TextCommand = "/mop changelog",
                SuggestionCommand = "/mop changelog",
                Example = """
                /mop changelog
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Toggles the "What's new" window with the plugin changelog
                """
            });

        r.Add("settings", _ => _windows.TogglePage(Pages.Settings))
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

        r.Add("monitor", _ => _windows.TogglePage(Pages.PeerMonitor))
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

        r.Add("launcher", _ => _windows.TogglePage(Pages.XivLauncher))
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

        r.Add("gamesettings", _ => _windows.TogglePage(Pages.GameSettings))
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
            var main = _windows.Get<MainWindow>();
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
    private static readonly (string Name, string PageId)[] WindowShortcuts = [
        ("emotes", Pages.Emotes),
        ("mounts", Pages.Mounts),
        ("minions", Pages.Minions),
        ("facewear", Pages.Facewear),
        ("fashion", Pages.FashionAccessories),
        ("items", Pages.Items),
        ("gearsets", Pages.GearSets),
        ("teleport", Pages.Teleport),
        ("characters", Pages.Characters),
    ];

    // friendly names accepted by /mop window; page ids are accepted too
    private static readonly Dictionary<string, string> PageAliases = new(StringComparer.OrdinalIgnoreCase) {
        ["macros"] = Pages.Macros,
        ["commands"] = Pages.Commands,
        ["teleport"] = Pages.Teleport,
        ["emotes"] = Pages.Emotes,
        ["mounts"] = Pages.Mounts,
        ["minions"] = Pages.Minions,
        ["facewear"] = Pages.Facewear,
        ["fashion"] = Pages.FashionAccessories,
        ["items"] = Pages.Items,
        ["gearsets"] = Pages.GearSets,
        ["characters"] = Pages.Characters,
        ["formation"] = Pages.Formation,
        ["layout"] = Pages.WindowLayout,
        ["gamesettings"] = Pages.GameSettings,
        ["monitor"] = Pages.PeerMonitor,
        ["launcher"] = Pages.XivLauncher,
        ["plugins"] = Pages.Plugins,
        ["settings"] = Pages.Settings,
        ["help"] = Pages.Help,
    };

    private static string ResolvePageId(string name) {
        name = name.Trim().Trim('"');
        return PageAliases.TryGetValue(name, out var pageId) ? pageId : name;
    }
}
