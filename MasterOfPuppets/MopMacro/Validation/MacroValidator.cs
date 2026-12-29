using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterOfPuppets;

/// <summary>
/// Checks a macro before saving. Nothing is changed in it: the user sees the problems and fixes them. Each check is a
/// rule of its own (<see cref="IMacroRule"/>); a new one goes in <see cref="Validate"/>.
/// </summary>
internal static class MacroValidator {
    /// <param name="isKnownCommand">Whether a /mopXXX name (no slash) is a macro command or a registered slash command; null to not check it.</param>
    /// <param name="allowRun">For a macro that runs on this client only, as the login one.</param>
    /// <returns>The problems, each with where it is ("Command N: ..."); empty when the macro looks fine.</returns>
    public static List<MacroProblem> Validate(Macro macro, Func<string, bool>? isKnownCommand = null, bool allowRun = false) {
        List<IMacroRule> commandRules = [new BlockRule(), new UnreachableLinesRule(), new ObsoleteModeRule()];
        if (!allowRun)
            commandRules.Add(new RunRule());
        if (isKnownCommand != null)
            commandRules.Add(new UnknownCommandRule(isKnownCommand));

        var problems = new List<MacroProblem>();
        Check("Variables", macro.Variables, [new VariableRule()], problems);
        for (var i = 0; i < macro.Commands.Count; i++)
            Check($"Command {i + 1}", macro.Commands[i].Actions, commandRules, problems);
        return problems;
    }

    private static void Check(string where, string? text, IEnumerable<IMacroRule> rules, List<MacroProblem> problems) {
        // without comments and empty lines, as when it runs
        var lines = Command.PreprocessLines(text ?? string.Empty).Select(MacroLine.Parse).ToList();
        foreach (var rule in rules)
            problems.AddRange(rule.Check(lines).Select(problem => problem with { Text = $"{where}: {problem.Text}" }));
    }
}
