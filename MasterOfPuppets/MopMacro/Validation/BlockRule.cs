using System.Collections.Generic;

namespace MasterOfPuppets;

/// <summary>/mopif and /moploopstart blocks left open, closed without being opened, or one loop block inside another.</summary>
internal sealed class BlockRule : IMacroRule {
    public IEnumerable<MacroProblem> Check(IReadOnlyList<MacroLine> lines) {
        int ifDepth = 0, loopDepth = 0;
        foreach (var line in lines) {
            if (line.OpensIf) {
                ifDepth++;
            } else if ((line.IsElse || line.ClosesIf) && ifDepth == 0) {
                yield return MacroProblem.Warning($"/{line.Name} without /mopif");
            } else if (line.ClosesIf) {
                ifDepth--;
            } else if (line.Name == "moploopstart") {
                if (++loopDepth == 2)
                    yield return MacroProblem.Error("/moploopstart inside another /moploopstart block does not work. Use one block after the other");
            } else if (line.Name == "moploopend") {
                if (loopDepth == 0)
                    yield return MacroProblem.Warning("/moploopend without /moploopstart");
                else
                    loopDepth--;
            }
        }

        if (ifDepth > 0)
            yield return MacroProblem.Warning($"{ifDepth} /mopif without /mopendif");
        if (loopDepth > 0)
            yield return MacroProblem.Warning("/moploopstart without /moploopend");
    }
}
