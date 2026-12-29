using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MasterOfPuppets;

/// <summary>/mop run inside a macro: each client running it would start the other macro on every client.</summary>
internal sealed partial class RunRule : IMacroRule {
    [GeneratedRegex(@"^/mop\s+run(\s|$)", RegexOptions.IgnoreCase)]
    private static partial Regex RunRegex();

    public IEnumerable<MacroProblem> Check(IReadOnlyList<MacroLine> lines) =>
        lines.Where(line => RunRegex().IsMatch(line.Text))
            .Take(1)
            .Select(line => MacroProblem.Error($"\"{line.Text}\": a macro cannot run another one, because each client would start it on all clients"));
}
