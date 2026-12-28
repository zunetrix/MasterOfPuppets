using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;

using MasterOfPuppets.Movement;
using MasterOfPuppets.Util;

namespace MasterOfPuppets;

/// <summary>Turns the movement loops made of /mopmoverelativeto and /mopwait lines into one /moppath line.</summary>
internal static partial class MacroPathConverter {
    [GeneratedRegex(@"^/(mopmoverelativeto|mopwait|moploop)(?:\s+(.*))?$", RegexOptions.IgnoreCase)]
    private static partial Regex LineRegex();

    [GeneratedRegex(@"^\$[A-Za-z_]\w*\s*=")]
    private static partial Regex VariableRegex();

    /// <summary>
    /// The same movement as a /moppath, keeping the pace the waits gave it. False when <paramref name="actions"/> has
    /// anything else in it (another command, a variable in a number, more than one origin, a counted loop).
    /// </summary>
    /// <param name="globalDelaySeconds">The delay after each command, which is part of the original pace.</param>
    public static bool TryConvert(string? actions, double globalDelaySeconds, out string converted) {
        converted = string.Empty;
        var variables = new List<string>();
        var points = new List<MovementPathPoint>();
        string? origin = null;
        var seconds = 0d;
        var loop = false;

        foreach (var line in Command.PreprocessLines(actions ?? string.Empty)) {
            if (loop)
                return false; // nothing runs after /moploop, so the author meant something else
            if (VariableRegex().IsMatch(line)) {
                variables.Add(line);
                continue;
            }

            var match = LineRegex().Match(line);
            if (!match.Success)
                return false;

            var args = match.Groups[2].Value.Trim();
            switch (match.Groups[1].Value.ToLowerInvariant()) {
                case "moploop":
                    if (args.Length > 0)
                        return false;
                    loop = true;
                    break;
                case "mopwait":
                    if (points.Count == 0 || !TryParseNumber(args, out var wait))
                        return false;
                    seconds += wait;
                    break;
                default:
                    if (!TryParseMove(args, out var point, out var name) || origin != null && origin != name)
                        return false;
                    origin = name;
                    points.Add(point);
                    seconds += globalDelaySeconds;
                    break;
            }
        }

        if (origin == null || points.Count < 2)
            return false;

        var length = new MovementPath(points, loop: loop).Length;
        if (length <= 0f)
            return false;
        // each move had its wait as time to walk to it, except that an open path starts by going to the first point
        if (!loop)
            seconds *= (points.Count - 1d) / points.Count;
        var speed = seconds > 0d ? (float)(length / seconds) : MovementPath.DefaultSpeed;

        variables.Add(new MovementPath(points, speed, loop).ToCommand(origin));
        converted = string.Join("\n", variables);
        return true;
    }

    /// <summary>Converts every command of the macro that can be. Returns how many were.</summary>
    public static int Convert(Macro macro, double globalDelaySeconds) {
        var count = 0;
        foreach (var command in macro.Commands) {
            if (!TryConvert(command.Actions, globalDelaySeconds, out var converted))
                continue;
            command.Actions = converted;
            count++;
        }
        return count;
    }

    public static bool CanConvert(Macro macro) =>
        macro.Commands.Any(command => TryConvert(command.Actions, 0d, out _));

    private static bool TryParseMove(string args, out MovementPathPoint point, out string origin) {
        point = default;
        origin = string.Empty;
        var parts = ArgumentParser.ParseMacroArgs(args);
        if (parts.Count is not (4 or 5) || !TryParseNumber(parts[0], out var x) || !TryParseNumber(parts[2], out var z))
            return false;

        float? facing = null;
        if (parts.Count == 5) {
            if (!TryParseNumber(parts[4], out var degrees))
                return false;
            facing = degrees;
        }
        origin = parts[3];
        point = new MovementPathPoint(new Vector2(x, z), facing);
        return true;
    }

    private static bool TryParseNumber(string text, out float value) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && float.IsFinite(value);
}
