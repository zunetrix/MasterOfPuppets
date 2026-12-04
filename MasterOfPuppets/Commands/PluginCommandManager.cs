using System;
using System.Collections.Generic;
using System.Linq;

using Dalamud.Game.Command;

using MasterOfPuppets.Util;
namespace MasterOfPuppets;

public class PluginCommandManager : IDisposable {
    private Plugin Plugin { get; }

    public record MopCommandDef(
        string Key,
        string DefaultCommand,
        string[] DefaultAliases,
        string HelpMessage,
        MopAction Doc
    );

    // top-level slash commands; "/mop <subcommand>" are in Commands/Subcommands
    private static readonly MopCommandDef[] CommandDefs = [
        new("mop", "/mop", ["/mop"], "Show/hide UI. Subcommands: run, stop, queue, move, ... (/mop help)",
            new MopAction {
                Category = MopActionCategory.Interface,
                TextCommand = "/mop",
                SuggestionCommand = "/mop",
                Example = """
                /mop
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Toggle main window
                """
            }),
        new("mopbr", "/mopbr", ["/br"], "Broadcast a command to all local clients",
            new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Broadcast,
                TextCommand = "/mopbr <command>",
                SuggestionCommand = "/mopbr ",
                Example = """
                /mopbr /clap
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Broadcast a command to all local clients
                """
            }),
        new("mopbrn", "/mopbrn", ["/brn"], "Broadcast a command to all local clients except yourself",
            new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Broadcast,
                TextCommand = "/mopbrn <command>",
                SuggestionCommand = "/mopbrn ",
                Example = """
                /mopbrn /clap
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Broadcast a command to local clients except yourself
                """
            }),
        new("mopbrc", "/mopbrc", ["/brc"], "Broadcast a command to a specific character",
            new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Broadcast,
                TextCommand = "/mopbrc \"Character Name\" <command>",
                SuggestionCommand = "/mopbrc ",
                Example = """
                /mopbrc "Character Name" /clap
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Broadcast a command to a specific local client by character name
                """
            }),
        new("mopbrg", "/mopbrg", ["/brg"], "Broadcast a command to a specific group",
            new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Broadcast,
                TextCommand = "/mopbrg \"Group Name\" <command>",
                SuggestionCommand = "/mopbrg ",
                Example = """
                /mopbrg "Group Name" /clap
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Broadcast a command to a specific group
                """
            }),
    ];

    /// <summary>Help entries of every slash command: top-level commands, then "/mop" subcommands.</summary>
    public IEnumerable<MopAction> Docs() => CommandDefs.Select(d => d.Doc).Concat(Subcommands.Metadata<MopAction>());

    public static IReadOnlyList<MopCommandDef> Definitions => CommandDefs;

    // every registered command name (main + aliases), removed together on refresh/dispose
    private readonly SlashCommands _slashCommands = new(DalamudApi.CommandManager, DalamudApi.PluginLog);

    /// <summary>"/mop &lt;subcommand&gt;" handlers and their help entries (Commands/Subcommands).</summary>
    public SubcommandRegistry Subcommands { get; }

    public PluginCommandManager(Plugin plugin) {
        Plugin = plugin;
        Subcommands = BuildSubcommands(plugin);
        MopCommandsHelper.SetSlashCommandDocs(Docs());
        RegisterAll();
    }

    public void RefreshCustomCommands() {
        UnregisterAll();
        RegisterAll();
    }

    private void RegisterAll() {
        foreach (var def in CommandDefs) {
            _slashCommands.Add(def.DefaultCommand, GetHandlerForKey(def.Key), def.HelpMessage);

            Plugin.Config.EnabledCommandAliases.TryGetValue(def.Key, out var enabled);

            foreach (var alias in def.DefaultAliases) {
                if (enabled == null || !enabled.Contains(alias, StringComparer.OrdinalIgnoreCase)) continue;
                var effectiveAlias = alias;
                if (Plugin.Config.CustomAliasNames.TryGetValue(def.Key, out var aliasNames) &&
                    aliasNames.TryGetValue(alias, out var custom) &&
                    !string.IsNullOrWhiteSpace(custom))
                    effectiveAlias = custom;
                if (effectiveAlias.Equals(def.DefaultCommand, StringComparison.OrdinalIgnoreCase)) continue;
                _slashCommands.Add(effectiveAlias, GetHandlerForKey(def.Key), $"Alias for {def.DefaultCommand}", showInHelp: false);
            }
        }
    }

    private void UnregisterAll() => _slashCommands.RemoveAll();

    private IReadOnlyCommandInfo.HandlerDelegate GetHandlerForKey(string key) => key switch {
        "mopbr" => OnBroadcastCommand,
        "mopbrn" => OnBroadcastNotMeCommand,
        "mopbrc" => OnBroadcastCharacterCommand,
        "mopbrg" => OnBroadcastGroupCommand,
        _ => OnMainCommand,
    };

    public void Dispose() {
        UnregisterAll();
    }

    private void OnMainCommand(string command, string arguments) =>
        ExecuteSubcommand(arguments);

    /// <summary>
    /// Executes a /mop subcommand by its argument string (everything after "/mop ").
    /// Called by both the Dalamud command handler and the Remote Control server.
    /// </summary>
    public void ExecuteSubcommand(string arguments) {
        var parsedArgs = ArgumentParser.ParseCommandArgs(arguments);
        if (parsedArgs.Count == 1 && parsedArgs[0].StartsWith("gamemacro ", StringComparison.OrdinalIgnoreCase)) {
            parsedArgs = ArgumentParser.ParseMacroArgs(parsedArgs[0]);
        }

        if (parsedArgs.Count == 0) {
            Plugin.Windows.Toggle<MainWindow>();
            return;
        }

        Subcommands.Execute(parsedArgs);
    }

    private static SubcommandRegistry BuildSubcommands(Plugin plugin) {
        var registry = new SubcommandRegistry("/mop") {
            Texts = { HelpHint = "{0} help <subcommand> for its usage. Full reference: Help page." },
        };
        UiCommands.Register(registry, plugin);
        MacroCommands.Register(registry, plugin);
        TargetCommands.Register(registry, plugin);
        PartyCommands.Register(registry, plugin);
        MovementCommands.Register(registry, plugin);
        GearCommands.Register(registry, plugin);
        TravelCommands.Register(registry, plugin);
        SystemCommands.Register(registry, plugin);
        registry.Build();
        return registry;
    }

    private void OnBroadcastCommand(string command, string arguments) {
        if (arguments.Any())
            Plugin.IpcProvider.EnqueueMacroActions(arguments, includeSelf: true);
    }

    private void OnBroadcastNotMeCommand(string command, string arguments) {
        if (arguments.Any())
            Plugin.IpcProvider.EnqueueMacroActions(arguments, includeSelf: false);
    }

    private void OnBroadcastCharacterCommand(string command, string arguments) {
        var parsedArgs = ArgumentParser.ParseCommandArgs(arguments);
        if (parsedArgs.Count >= 2)
            Plugin.IpcProvider.EnqueueCharacterMacroActions(JoinCommandText(parsedArgs), parsedArgs[0]);
    }

    private void OnBroadcastGroupCommand(string command, string arguments) {
        var parsedArgs = ArgumentParser.ParseCommandArgs(arguments);
        if (parsedArgs.Count >= 2)
            Plugin.IpcProvider.EnqueueGroupMacroActions(JoinCommandText(parsedArgs), parsedArgs[0]);
    }

    // Everything after the character/group name is the command text: unquoted text
    // ("Name" hello world) and a trailing -var= token would otherwise be dropped.
    // Mirrors ChatWatcher's mopbrc/mopbrg handling.
    private static string JoinCommandText(List<string> parsedArgs) =>
        string.Join(" ", parsedArgs.Skip(1));
}
