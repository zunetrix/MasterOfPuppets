using System;
using System.Collections.Generic;
using System.Numerics;

namespace MasterOfPuppets;

/// <summary>/mop subcommands: Pages and windows.</summary>
[AutoConstruct]
internal sealed partial class UiCommands : ISubcommandGroup {
    private readonly WindowManager _windows;
    private readonly Lazy<Bars.MopBars> _bars;

    private void SetBars(CommandContext ctx, bool? visible) {
        if (ctx.Count > 3) ctx.Fail("a name with spaces needs double quotes");
        else if (ctx.Has(2)) _bars.Value.SetVisible(ctx[2], visible);
        else _bars.Value.SetAllVisible(visible);
    }

    public void Register(SubcommandRegistry r) {
        r.Add("macro", _ => _windows.TogglePage(Pages.Macros))
            .Doc(MopActionSubCategory.None, "Toggle the macros page", category: MopActionCategory.Interface);

        r.Add("bars", ctx => {
            if (!ctx.Has(1)) {
                _windows.TogglePage(Pages.Bars);
                return;
            }
            ctx.Switch(1, () => SetBars(ctx, true), () => SetBars(ctx, false), () => SetBars(ctx, null));
        })
            .Doc(new MopAction {
                Category = MopActionCategory.Interface,
                TextCommand = "/mop bars [on|off|toggle] [\"name\"]",
                SuggestionCommand = "/mop bars",
                Example = """
                /mop bars
                /mop bars off
                /mop bars toggle "My Bar"

                Broadcast:
                /mopbr /mop bars off

                Single character:
                /mopbrc "Character Name" /mop bars off "My Bar"
                """,
                Notes = """
                Without arguments, toggles the bars page (list of bars and their editor).
                on, off and toggle show or hide the bars on this client only: every bar, or the ones with exactly the given name (case included).
                A name with spaces needs double quotes.
                Not saved: use it in the login macro to hide a bar at every login.
                on does not show a bar that is turned off in the bars page or whose condition is false.
                """
            });

        r.Add("queue", _ => _windows.Toggle<MacroQueueWindow>())
            .Doc(new MopAction {
                Category = MopActionCategory.Interface,
                TextCommand = "/mop queue",
                SuggestionCommand = "/mop queue",
                Example = """
                /mop queue
                """,
                Notes = """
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
        ["bars"] = Pages.Bars,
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
        ["macrocommands"] = Pages.Help,
        ["slashcommands"] = Pages.SlashCommands,
        ["slash"] = Pages.SlashCommands,
    };

    private static string ResolvePageId(string name) {
        name = name.Trim().Trim('"');
        return PageAliases.TryGetValue(name, out var pageId) ? pageId : name;
    }
}
