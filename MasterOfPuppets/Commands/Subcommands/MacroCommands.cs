using System;

using Dalamud.Interface.ImGuiNotification;

using MasterOfPuppets.Ipc;
using MasterOfPuppets.Movement;
using MasterOfPuppets.Util;

namespace MasterOfPuppets;

/// <summary>/mop subcommands: Macro execution, variables and timing.</summary>
[AutoConstruct]
internal sealed partial class MacroCommands : ISubcommandGroup {
    private readonly MacroManager _macroManager;
    private readonly IpcProvider _ipcProvider;
    private readonly MovementControl _movementControl;
    private readonly MacroHandler _macroHandler;
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;

    public void Register(SubcommandRegistry r) {
        r.Add("run", ctx => {
            var macroIndex = _macroManager.FindMacroIndex(ctx[1]);
            var inlineVars = ctx.Count > 2 ? ArgumentParser.ParseInlineVars(ctx[2]) : null;
            _ipcProvider.RunMacro(macroIndex, inlineVars);
        })
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Macros,
                TextCommand = "/mop run <\"Macro Name\" | macro number> [-var=$name=value;...]",
                SuggestionCommand = "/mop run ",
                Example = """
                /mop run "My macro"
                /mop run 10

                With inline variable overrides:
                /mop run "My macro" -var=$emote=/clap
                /mop run "My macro" -var=$emote=/clap;$delay=0.5;$target="Warrior of Light"
                """,
                Notes = """
                Runs a macro (by name or by its number in the macro list) on every local client.

                Inline variables (-var=) override the macro's variables at runtime.
                Format: -var=$name=value;$name2="value with spaces";$name3=/command
                Variable names must start with a letter or underscore.
                When a name is set in more than one place, inline vars win over command-level vars,
                which win over the macro's own Variables field.
                """
            });

        r.Add("gamemacro", ctx => {
            if (!GameMacroManager.TryExecute(ctx[1], ctx.Get(2), out var error))
                DalamudApi.ShowNotification(error, NotificationType.Error, 5000);
        })
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Macros,
                TextCommand = "/mop gamemacro <index|\"Game Macro Name\"> [individual|i|shared|share|s]",
                SuggestionCommand = "/mop gamemacro ",
                Example = """
                /mop gamemacro 01 i
                /mop gamemacro 12 shared
                /mop gamemacro "Buff Opener" individual
                /mop gamemacro "Travel Setup"

                Broadcast:
                /mopbr /mop gamemacro "Buff Opener" i
                """,
                Notes = """
                Executes an in-game FFXIV macro from the individual or shared macro set.

                Numeric indexes map directly to the game macro index (0-99).
                If a name is given without a scope, individual macros are searched first, then shared.
                If the same name exists in both sets, specify individual or shared, or rename one macro.
                """
            });

        r.Add("stop", _ => {
            _movementControl.StopAllLocal();
            _macroHandler.StopMacroQueueExecution();
        })
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Macros,
                TextCommand = "/mop stop",
                SuggestionCommand = "/mop stop",
                Example = """
                /mop stop
                """,
                Notes = """
                Stops this client's macro queue and any movement in progress.
                """
            });

        r.Add("stopmacro", _ => _macroHandler.StopMacroQueueExecution())
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Macros,
                TextCommand = "/mop stopmacro",
                SuggestionCommand = "/mop stopmacro",
                Example = """
                /mop stopmacro
                """,
                Notes = """
                Stops this client's macro queue. Movement already in progress continues (use /mop stop for both).
                """
            });

        r.Add("setvar", ctx => {
            var variables = ArgumentParser.ParseInlineVars(ctx[1]);
            if (variables.Count == 0) {
                ctx.Fail("no valid variables found");
                return;
            }
            _ipcProvider.UpdateMacroVariables(variables);
        })
            .Alias("setvars")
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Macros,
                TextCommand = "/mop setvar -var=$name=value[;$other=value]",
                SuggestionCommand = "/mop setvar -var=",
                Example = """
                /mop setvar -var=$speed=1.25
                /mop setvar -var=$speed=1.25;$target="Warrior of Light"
                """,
                Notes = """
                Broadcasts variable updates to active macros on all local clients.

                Updates take effect when the next action is resolved. The action currently executing,
                queued macros, and future macro runs are not changed.

                Across ChatSync clients, send:
                /cwl2 mopbr /mop setvar -var=$name=value
                """
            });

        r.Add("globaldelay", ctx => {
            if (!ctx.TryDouble(1, out var delay)) {
                ctx.Error("Invalid delay value.");
                return;
            }
            _config.DelayBetweenActions = Math.Clamp(Math.Round(delay, 2, MidpointRounding.AwayFromZero), 0.0, 60.0);
            _config.Save();
        })
            .Requires(1)
            .WithUsage("/mop globaldelay <0.00 - 60.00>")
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Settings,
                TextCommand = "/mop globaldelay <0.00 - 60.00>",
                SuggestionCommand = "/mop globaldelay ",
                Example = """
                /mop globaldelay 0.5
                /mop globaldelay 0
                /mop globaldelay 2.5
                /mop globaldelay 3
                """,
                Notes = """
                Sets the delay in seconds between macro actions on this client (0 to 60, two decimals).
                Same as the "delay between actions" setting.
                """
            });

        r.Add("reloadconfig", _ => _configSync.ReloadFromDisk())
            .WithUsage("/mop reloadconfig")
            .Doc(MopActionSubCategory.Settings, "Reloads the plugin configuration from disk.");
    }
}
