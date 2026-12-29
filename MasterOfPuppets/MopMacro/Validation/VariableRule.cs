using System.Collections.Generic;
using System.Linq;

namespace MasterOfPuppets;

/// <summary>Lines of the variables of the macro that define none.</summary>
internal sealed class VariableRule : IMacroRule {
    public IEnumerable<MacroProblem> Check(IReadOnlyList<MacroLine> lines) =>
        lines.Where(line => !Command.IsVariableDefinition(line.Text))
            .Select(line => MacroProblem.Error($"\"{line.Text}\" is not a variable. Write it as $name = value"));
}
