using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterOfPuppets;

/// <summary>
/// All "/mop" subcommands by name and alias. <see cref="Execute"/> parses, validates the argument count, prints the
/// usage on errors and runs the handler; "/mop help [command]" is built in.
/// </summary>
public sealed class SubcommandRegistry {
    private readonly List<MopSubcommand> _commands = new();
    private readonly Dictionary<string, MopSubcommand> _byName = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<MopSubcommand> Commands => _commands;

    public MopSubcommand Add(string name, Action<CommandContext>? handler = null) {
        var command = new MopSubcommand(name, handler);
        _commands.Add(command);
        return command;
    }

    /// <summary>Indexes names and aliases; call after every group registered (aliases are set fluently after Add).</summary>
    public void Build() {
        _byName.Clear();
        foreach (var command in _commands) {
            foreach (var key in command.Aliases.Prepend(command.Name)) {
                if (!_byName.TryAdd(key, command))
                    DalamudApi.PluginLog.Error($"[SubcommandRegistry] duplicate subcommand or alias '{key}' ({command.Name} / {_byName[key].Name})");
            }
        }
    }

    public bool TryGet(string name, out MopSubcommand command) => _byName.TryGetValue(name, out command!);

    /// <summary>Help entries of every subcommand (and nested subcommand), in registration order.</summary>
    public IEnumerable<MopAction> Docs() {
        foreach (var command in _commands) {
            foreach (var doc in command.Docs)
                yield return doc;
            foreach (var child in command.Children.Values.Distinct()) {
                foreach (var doc in child.Docs)
                    yield return doc;
            }
        }
    }

    /// <summary>Runs an already parsed "/mop" call (args[0] is the subcommand name).</summary>
    public void Execute(IReadOnlyList<string> args) {
        var name = args[0];
        if (name.Equals("help", StringComparison.OrdinalIgnoreCase)) {
            PrintHelp(args.Count > 1 ? args[1] : null);
            return;
        }

        if (!_byName.TryGetValue(name, out var command)) {
            DalamudApi.ChatGui.PrintError($"Unrecognized subcommand: '{name}'. Type /mop help for the list.");
            return;
        }

        // descend into nested subcommands ("/mop plugin update ...")
        while (command.Children.Count > 0 && args.Count > command.Depth + 1
               && command.Children.TryGetValue(args[command.Depth + 1], out var child))
            command = child;

        var context = new CommandContext(args, command);
        if (command.Handler == null || args.Count - 1 - command.Depth < command.RequiredArgs) {
            if (command.Handler == null && command.Children.Count > 0)
                context.Fail($"expected one of: {string.Join(", ", command.Children.Values.Distinct().Select(c => c.Name))}");
            else
                context.Fail();
            return;
        }

        try {
            command.Handler(context);
        } catch (Exception ex) {
            DalamudApi.PluginLog.Error(ex, $"[/mop {name}] failed");
            DalamudApi.ChatGui.PrintError($"/mop {name} failed: {ex.Message}");
        }
    }

    private void PrintHelp(string? name) {
        if (name != null && _byName.TryGetValue(name, out var command)) {
            DalamudApi.ChatGui.Print($"{command.Usage}{(command.Aliases.Count > 0 ? $"  (aliases: {string.Join(", ", command.Aliases)})" : string.Empty)}");
            foreach (var child in command.Children.Values.Distinct())
                DalamudApi.ChatGui.Print($"  {child.Usage}");
            return;
        }

        DalamudApi.ChatGui.Print($"/mop subcommands: {string.Join(", ", _commands.Select(c => c.Name))}");
        DalamudApi.ChatGui.Print("/mop help <subcommand> for its usage. Full reference: Help page.");
    }
}
