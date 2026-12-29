using System.Collections.Generic;

namespace MasterOfPuppets;

/// <summary>/mopif and /moploopstart blocks left open, or closed without being opened.</summary>
internal sealed class BlockRule : IMacroRule {
    public IEnumerable<string> Check(IReadOnlyList<MacroLine> lines) {
        int ifDepth = 0, loopDepth = 0;
        foreach (var line in lines) {
            if (line.OpensIf) {
                ifDepth++;
            } else if ((line.IsElse || line.ClosesIf) && ifDepth == 0) {
                yield return $"/{line.Name} without /mopif";
            } else if (line.ClosesIf) {
                ifDepth--;
            } else if (line.Name == "moploopstart") {
                loopDepth++;
            } else if (line.Name == "moploopend") {
                if (loopDepth == 0)
                    yield return "/moploopend without /moploopstart";
                else
                    loopDepth--;
            }
        }

        if (ifDepth > 0)
            yield return $"{ifDepth} /mopif without /mopendif";
        if (loopDepth > 0)
            yield return "/moploopstart without /moploopend";
    }
}
