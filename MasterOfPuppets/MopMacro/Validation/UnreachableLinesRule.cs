using System.Collections.Generic;
using System.Linq;

using MasterOfPuppets.Movement;

namespace MasterOfPuppets;

/// <summary>Lines that never run: after /moploop, which goes back to the start, or a /moppath with loop, which never ends.</summary>
internal sealed class UnreachableLinesRule : IMacroRule {
    public IEnumerable<MacroProblem> Check(IReadOnlyList<MacroLine> lines) {
        var ifDepth = 0;
        MacroLine? last = null; // the one that nothing runs after
        var lastDepth = 0; // how deep in /mopif blocks it is
        var unreachable = new List<MacroLine>();
        foreach (var line in lines) {
            // the other branches, and what comes after the block, still run when its condition is false
            if (last != null && lastDepth == ifDepth && ifDepth > 0 && (line.IsElse || line.ClosesIf)) {
                if (unreachable.Count > 0)
                    break;
                last = null;
            }

            if (line.OpensIf) {
                ifDepth++;
            } else if (line.ClosesIf) {
                if (ifDepth > 0)
                    ifDepth--;
            } else if (last != null) {
                if (!line.IsElse)
                    unreachable.Add(line);
            } else if (line.Name == "moploop" || line.Name == "moppath" && PathCommand.HasLoop(line.Args)) {
                (last, lastDepth) = (line, ifDepth);
            }
        }

        if (last == null || unreachable.Count == 0)
            yield break;
        if (last.Name == "moploop" && unreachable.Any(line => line.Name == "moploop"))
            yield return MacroProblem.Error("more than one /moploop, and only the first one runs. Keep one, as the last line");
        else if (last.Name == "moploop")
            yield return MacroProblem.Warning($"\"{unreachable[0].Text}\" never runs, because it comes after /moploop");
        else
            yield return MacroProblem.Warning($"\"{unreachable[0].Text}\" never runs, because the /moppath before it has loop and never ends");
    }
}
