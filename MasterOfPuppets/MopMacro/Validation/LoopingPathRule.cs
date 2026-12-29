using System.Collections.Generic;

using MasterOfPuppets.Movement;

namespace MasterOfPuppets;

/// <summary>Lines after a /moppath with loop: it never ends, so they never run.</summary>
internal sealed class LoopingPathRule : IMacroRule {
    public IEnumerable<string> Check(IReadOnlyList<MacroLine> lines) {
        var ifDepth = 0;
        int? loopDepth = null; // how deep in /mopif blocks the looping path is
        foreach (var line in lines) {
            // the other branches, and what comes after the block, still run when its condition is false
            if (loopDepth == ifDepth && ifDepth > 0 && (line.IsElse || line.ClosesIf))
                loopDepth = null;

            if (line.OpensIf) {
                ifDepth++;
            } else if (line.ClosesIf) {
                if (ifDepth > 0)
                    ifDepth--;
            } else if (!line.IsElse && loopDepth != null) {
                yield return $"\"{line.Text}\" and what comes after it never runs, because the /moppath before it has loop and never ends";
                yield break;
            } else if (line.Name == "moppath" && PathCommand.HasLoop(line.Args)) {
                loopDepth = ifDepth;
            }
        }
    }
}
