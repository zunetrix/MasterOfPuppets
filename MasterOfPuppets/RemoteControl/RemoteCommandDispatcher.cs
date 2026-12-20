using System;

using MasterOfPuppets.Ipc;
using MasterOfPuppets.Util;

namespace MasterOfPuppets.RemoteControl;

/// <summary>
/// Centralises the parsing and execution of remote commands received via HTTP/WebSocket.
/// All command strings follow the same convention as ChatWatcher / PluginCommandManager:
///   "/mop &lt;subcommand&gt; [args]"  - routed to PluginCommandManager.ExecuteSubcommand
///   "mopbr &lt;args&gt;"             - routed to IpcProvider.EnqueueMacroActions (includeSelf: true)
///   "mopbrn &lt;args&gt;"            - routed to IpcProvider.EnqueueMacroActions (includeSelf: false)
///   "mopbrc &lt;character&gt; &lt;args&gt;" - routed to IpcProvider.EnqueueCharacterMacroActions
///   "mopbrg &lt;group&gt; &lt;args&gt;"    - routed to IpcProvider.EnqueueGroupMacroActions
/// </summary>
[AutoConstruct]
internal sealed partial class RemoteCommandDispatcher {
    private readonly IpcProvider _ipcProvider;
    private readonly PluginCommandManager _commands;
    private const string MopPrefix = "/mop ";

    /// <summary>
    /// Dispatches a raw command string. The command may optionally start with "/" (slash prefix).
    /// Returns a <see cref="CommandResult"/> indicating success or error.
    /// </summary>
    public CommandResult Dispatch(string raw) {
        if (string.IsNullOrWhiteSpace(raw))
            return CommandResult.Fail("Empty command.");

        raw = raw.Trim();

        try {
            // /mop <subcommand args>
            if (raw.StartsWith(MopPrefix, StringComparison.OrdinalIgnoreCase)) {
                var arguments = raw[MopPrefix.Length..].Trim();
                _commands.ExecuteSubcommand(arguments);
                return CommandResult.Success();
            }

            // mopbr / mopbrn / mopbrc / mopbrg  (without slash, as in ChatWatcher)
            var parts = ArgumentParser.ParseCommandArgs(raw);
            if (parts.Count == 0)
                return CommandResult.Fail("Could not parse command.");

            // "/mopbr" as typed in game works too
            var verb = parts[0].TrimStart('/');
            // the command is taken as written (not rebuilt from tokens): its quotes must survive
            var (_, rest) = SplitFirst(raw);

            if (verb.Equals("mopbr", StringComparison.OrdinalIgnoreCase)) {
                if (string.IsNullOrWhiteSpace(rest))
                    return CommandResult.Fail("mopbr requires at least one argument.");
                _ipcProvider.EnqueueMacroActions(rest, includeSelf: true);
                return CommandResult.Success();
            }

            if (verb.Equals("mopbrn", StringComparison.OrdinalIgnoreCase)) {
                if (string.IsNullOrWhiteSpace(rest))
                    return CommandResult.Fail("mopbrn requires at least one argument.");
                _ipcProvider.EnqueueMacroActions(rest, includeSelf: false);
                return CommandResult.Success();
            }

            if (verb.Equals("mopbrc", StringComparison.OrdinalIgnoreCase)) {
                var (character, command) = SplitFirst(rest);
                if (string.IsNullOrWhiteSpace(character) || string.IsNullOrWhiteSpace(command))
                    return CommandResult.Fail("mopbrc requires <character> <command>.");
                _ipcProvider.EnqueueCharacterMacroActions(command, character);
                return CommandResult.Success();
            }

            if (verb.Equals("mopbrg", StringComparison.OrdinalIgnoreCase)) {
                var (group, command) = SplitFirst(rest);
                if (string.IsNullOrWhiteSpace(group) || string.IsNullOrWhiteSpace(command))
                    return CommandResult.Fail("mopbrg requires <group> <command>.");
                _ipcProvider.EnqueueGroupMacroActions(command, group);
                return CommandResult.Success();
            }

            return CommandResult.Fail($"Unknown verb: '{verb}'. Use /mop <subcommand> or mopbr/mopbrn/mopbrc/mopbrg.");
        } catch (Exception ex) {
            DalamudApi.PluginLog.Warning(ex, $"[RemoteControl] Error executing command: {raw}");
            return CommandResult.Fail(ex.Message);
        }
    }

    /// <summary>
    /// First argument and the untouched rest: <c>"Group A" /clap motion</c> → (<c>Group A</c>, <c>/clap motion</c>).
    /// A quoted first argument loses its quotes; the rest is kept as written.
    /// </summary>
    internal static (string First, string Remainder) SplitFirst(string text) {
        text = text.TrimStart();
        if (text.Length == 0) return (string.Empty, string.Empty);

        if (text[0] == '"') {
            var close = text.IndexOf('"', 1);
            return close < 0
                ? (text[1..], string.Empty)
                : (text[1..close], text[(close + 1)..].Trim());
        }

        var space = text.IndexOfAny([' ', '\t']);
        return space < 0 ? (text, string.Empty) : (text[..space], text[(space + 1)..].Trim());
    }

    // Commands as remote clients (client mode) receive them in pluginCommand messages
    internal static string Quote(string value) => "\"" + value.Replace("\"", string.Empty) + "\"";
    public static string BroadcastAll(string command) => "mopbr " + command.Trim();
    public static string BroadcastCharacter(string character, string command) => $"mopbrc {Quote(character)} {command.Trim()}";
    public static string BroadcastGroup(string group, string command) => $"mopbrg {Quote(group)} {command.Trim()}";
}
