using System;
using System.Collections.Generic;

namespace MasterOfPuppets;

/// <summary>/mopXXX commands nobody handles: a typo would be sent to the game chat as text.</summary>
internal sealed class UnknownCommandRule(Func<string, bool> isKnownCommand) : IMacroRule {
    // part of the macro itself, and not in the list of commands
    private static readonly HashSet<string> BlockCommands = ["mopif", "mopelse", "mopelseif", "mopelif", "mopendif", "mopfi", "moploopstart", "moploopend"];

    public IEnumerable<MacroProblem> Check(IReadOnlyList<MacroLine> lines) {
        var reported = new HashSet<string>();
        foreach (var line in lines) {
            if (line.Name.Length > 0 && !BlockCommands.Contains(line.Name) && !isKnownCommand(line.Name) && reported.Add(line.Name))
                yield return MacroProblem.Warning($"unknown command /{line.Name} (it would be sent to the chat as text)");
        }
    }
}
