using System;
using System.Collections.Generic;
using System.Linq;

using MasterOfPuppets.Util;

namespace MasterOfPuppets;

/// <summary>Reads and sets the <c>/mop settingsprofile "name"</c> line of the login macro commands.</summary>
internal static class LoginMacroProfiles {
    private const string Subcommand = "settingsprofile";

    /// <summary>The profile applied by the first active (not commented) settingsprofile line of the command, or null.</summary>
    public static string? ActiveProfile(Command command) {
        foreach (var line in Lines(command.Actions)) {
            if (TryParse(line, out var name, out var commented) && !commented) return name;
        }
        return null;
    }

    /// <summary>Indexes of the commands that apply <paramref name="profileName"/> on login.</summary>
    public static List<int> CommandsUsing(Macro macro, string profileName) =>
        macro.Commands
            .Select((c, i) => (Name: ActiveProfile(c), Index: i))
            .Where(x => x.Name != null && x.Name.Equals(profileName, StringComparison.OrdinalIgnoreCase))
            .Select(x => x.Index)
            .ToList();

    /// <summary>
    /// Makes the command apply <paramref name="profileName"/>: replaces its active settingsprofile line, or else
    /// uncomments its first commented one, or else adds the line at the top. Any other active settingsprofile line
    /// is commented out, so only one profile runs.
    /// </summary>
    /// <returns>True when the command changed.</returns>
    public static bool Use(Command command, string profileName) {
        var newLine = $"/mop {Subcommand} \"{ArgumentParser.EscapeQuotedArgument(profileName)}\"";
        var lines = Lines(command.Actions);

        var active = lines.FindIndex(l => TryParse(l, out _, out var commented) && !commented);
        var target = active >= 0 ? active : lines.FindIndex(l => TryParse(l, out _, out _));
        if (target >= 0) {
            lines[target] = newLine;
        } else {
            lines.Insert(0, newLine);
            target = 0;
        }

        for (var i = 0; i < lines.Count; i++) {
            if (i != target && TryParse(lines[i], out _, out var commented) && !commented)
                lines[i] = "# " + lines[i].TrimStart();
        }

        var lineEnding = command.Actions.Contains("\r\n") ? "\r\n" : "\n";
        var actions = string.Join(lineEnding, lines).TrimEnd('\r', '\n');
        if (actions == command.Actions) return false;
        command.Actions = actions;
        return true;
    }

    private static List<string> Lines(string actions) =>
        string.IsNullOrEmpty(actions)
            ? []
            : actions.Replace("\r\n", "\n").Split('\n').ToList();

    /// <summary>Parses "/mop settingsprofile name" or "# /mop settingsprofile "name"".</summary>
    internal static bool TryParse(string line, out string name, out bool commented) {
        name = string.Empty;
        var text = line.Trim();
        commented = text.StartsWith('#');
        if (commented) text = text.TrimStart('#').TrimStart();

        var parts = text.Split((char[]?)null, 3, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 ||
            !parts[0].Equals("/mop", StringComparison.OrdinalIgnoreCase) ||
            !parts[1].Equals(Subcommand, StringComparison.OrdinalIgnoreCase))
            return false;

        var arg = parts.Length > 2 ? parts[2].Trim() : string.Empty;
        if (arg.Length >= 2 && arg[0] == '"' && arg[^1] == '"')
            arg = arg[1..^1].Replace("\\\"", "\"");
        name = arg;
        return true;
    }
}
