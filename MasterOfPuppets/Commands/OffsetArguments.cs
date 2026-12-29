using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;

namespace MasterOfPuppets;

/// <summary>The offset of the /mop move commands: X Y Z [angle], with or without quotes around X Y Z.</summary>
internal static class OffsetArguments {
    /// <param name="args">The arguments of the command, its name first.</param>
    public static bool TryParse(IReadOnlyList<string> args, out Vector3 offset, out float? angle) {
        offset = default;
        angle = null;
        if (args.Count < 2)
            return false;

        // "X Y Z" is one argument, and what comes after it is the angle or is ignored
        var quoted = args[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var isQuoted = quoted.Length > 1;
        var numbers = isQuoted ? quoted : args.Skip(1).Take(3).ToArray();
        if (numbers.Length != 3
            || !TryNumber(numbers[0], out var x) || !TryNumber(numbers[1], out var y) || !TryNumber(numbers[2], out var z))
            return false;

        var angleIndex = isQuoted ? 2 : 4;
        if (args.Count > angleIndex) {
            if (TryNumber(args[angleIndex], out var degrees))
                angle = degrees;
            else if (!isQuoted)
                return false;
        }
        if (!isQuoted && args.Count > 5)
            return false;

        offset = new Vector3(x, y, z);
        return true;
    }

    private static bool TryNumber(string text, out float value) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && float.IsFinite(value);
}
