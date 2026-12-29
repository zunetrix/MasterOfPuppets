using System;
using System.Collections.Generic;
using System.Linq;

using MasterOfPuppets.Formations;
using MasterOfPuppets.Movement;
using MasterOfPuppets.Util;

namespace MasterOfPuppets;

/// <summary>Formation moves with a movement mode kept only for old macros. They work, but there is something better.</summary>
internal sealed class ObsoleteModeRule : IMacroRule {
    public IEnumerable<MacroProblem> Check(IReadOnlyList<MacroLine> lines) =>
        lines.Select(GetMode)
            .OfType<MovementMode>()
            .Where(FormationMovement.IsObsolete)
            .Distinct()
            .Select(mode => FormationMovement.FormatMode(mode))
            .Select(mode => MacroProblem.Warning($"the movement mode \"{mode}\" is old. It still works, but "
                + (mode == "continuous" ? "/moppath goes through the points without stopping in a single line" : "\"precise\" is better")));

    // read as when it runs: "forward" is also a direction of /mopformationmove
    private static MovementMode? GetMode(MacroLine line) => line.Name switch {
        "mopformationmove" => MacroHandler.ParseFormationMoveCommandArgs(line.Args)?.MovementMode,
        "mopformationgoto" => MacroHandler.ParseFormationGotoCommandArgs(line.Args)?.MovementMode,
        _ => GetMopFormationMode(line.Text),
    };

    private static MovementMode? GetMopFormationMode(string text) {
        const string prefix = "/mop formation ";
        return text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? FormationAnchorArgumentParser.ParseAnchorAndArrival(ArgumentParser.ParseCommandArgs(text[prefix.Length..]).Skip(1)).MovementMode
            : null;
    }
}
