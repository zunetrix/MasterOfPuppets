using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace MasterOfPuppets;

/// <summary>
/// Checks a macro before saving: /mopif and /moploopstart blocks left open or closed twice, and /mopXXX
/// commands nobody handles (a typo would otherwise be sent to the game chat as text).
/// </summary>
internal static partial class MacroValidator {
    [GeneratedRegex(@"^/(mop\w+)(?:\s+(.*))?$", RegexOptions.IgnoreCase)]
    private static partial Regex MopCommandRegex();

    /// <param name="isKnownCommand">Whether a /mopXXX name (no slash) is a macro command or a registered slash command.</param>
    /// <returns>One line per problem, "Command N: ..."; empty when the macro looks fine.</returns>
    public static List<string> Validate(Macro macro, Func<string, bool> isKnownCommand) {
        var problems = new List<string>();

        for (var c = 0; c < macro.Commands.Count; c++) {
            var where = $"Command {c + 1}";
            int ifDepth = 0, loopDepth = 0;
            var unknown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var line in Command.PreprocessLines(macro.Commands[c].Actions ?? string.Empty)) {
                var match = MopCommandRegex().Match(line);
                if (!match.Success) continue;

                var name = match.Groups[1].Value.ToLowerInvariant();
                var args = match.Groups[2].Value;
                switch (name) {
                    case "mopif":
                        // inline form "/mopif <condition> /action" does not open a block
                        if (!args.Contains(" /", StringComparison.Ordinal)) ifDepth++;
                        break;
                    case "mopelse" or "mopelseif" or "mopelif":
                        if (ifDepth == 0) problems.Add($"{where}: /{name} without /mopif");
                        break;
                    case "mopendif" or "mopfi":
                        if (ifDepth == 0) problems.Add($"{where}: /{name} without /mopif");
                        else ifDepth--;
                        break;
                    case "moploopstart":
                        loopDepth++;
                        break;
                    case "moploopend":
                        if (loopDepth == 0) problems.Add($"{where}: /moploopend without /moploopstart");
                        else loopDepth--;
                        break;
                    default:
                        if (!isKnownCommand(name) && unknown.Add(name))
                            problems.Add($"{where}: unknown command /{name} (it would be sent to the chat as text)");
                        break;
                }
            }

            if (ifDepth > 0) problems.Add($"{where}: {ifDepth} /mopif without /mopendif");
            if (loopDepth > 0) problems.Add($"{where}: /moploopstart without /moploopend");
        }

        return problems;
    }
}
