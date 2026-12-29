using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterOfPuppets;

/// <summary>
/// Checks a macro before saving. It only reports: the user can save anyway. Each check is a rule of its own
/// (<see cref="IMacroRule"/>); a new one goes in <see cref="Validate"/>.
/// </summary>
internal static class MacroValidator {
    /// <param name="isKnownCommand">Whether a /mopXXX name (no slash) is a macro command or a registered slash command.</param>
    /// <returns>One line per problem, "Command N: ..."; empty when the macro looks fine.</returns>
    public static List<string> Validate(Macro macro, Func<string, bool> isKnownCommand) {
        IMacroRule[] rules = [
            new BlockRule(),
            new LoopingPathRule(),
            new UnknownCommandRule(isKnownCommand),
        ];

        var problems = new List<string>();
        for (var i = 0; i < macro.Commands.Count; i++) {
            // without comments and empty lines, as when it runs
            var lines = Command.PreprocessLines(macro.Commands[i].Actions ?? string.Empty).Select(MacroLine.Parse).ToList();
            foreach (var rule in rules)
                problems.AddRange(rule.Check(lines).Select(problem => $"Command {i + 1}: {problem}"));
        }
        return problems;
    }
}
