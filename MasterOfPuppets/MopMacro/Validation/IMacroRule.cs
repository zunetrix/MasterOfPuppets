using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace MasterOfPuppets;

/// <summary>One check of <see cref="MacroValidator"/>, over the lines of one command of the macro, or of its variables.</summary>
internal interface IMacroRule {
    /// <returns>The problems, without the number of the command.</returns>
    IEnumerable<MacroProblem> Check(IReadOnlyList<MacroLine> lines);
}

/// <param name="Text">The line as it was written.</param>
/// <param name="Name">The /mopXXX command in lower case, without the slash; empty for anything else.</param>
internal sealed partial record MacroLine(string Text, string Name, string Args) {
    [GeneratedRegex(@"^/(mop\w+)(?:\s+(.*))?$", RegexOptions.IgnoreCase)]
    private static partial Regex MopCommandRegex();

    /// <summary>A /mopif with its action in the same line does not open a block.</summary>
    public bool OpensIf => Name == "mopif" && !Args.Contains(" /", StringComparison.Ordinal);
    public bool IsElse => Name is "mopelse" or "mopelseif" or "mopelif";
    public bool ClosesIf => Name is "mopendif" or "mopfi";

    public static MacroLine Parse(string text) {
        var match = MopCommandRegex().Match(text);
        return match.Success
            ? new MacroLine(text, match.Groups[1].Value.ToLowerInvariant(), match.Groups[2].Value)
            : new MacroLine(text, string.Empty, string.Empty);
    }
}
