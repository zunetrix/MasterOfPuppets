using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;

using MasterOfPuppets.Util;

namespace MasterOfPuppets.Movement;

internal enum PathOriginKind {
    Named,
    Target,
    FocusTarget,
}

/// <summary>
/// The arguments of /moppath: "origin" [speed=N] [loop] [face] [turn], then either the points ("X Z [angle]" ...) or
/// formation="Name" [stride=N] [backward], which takes them from a saved formation when the command runs.
/// </summary>
internal sealed record PathCommand {
    public const string SpeedOption = "speed=";
    public const string LoopOption = "loop";
    public const string FaceOption = "face";
    private const string TurnOption = "turn";
    private const string FormationOption = "formation=";
    private const string StrideOption = "stride=";
    private const string BackwardOption = "backward";

    public required string Origin { get; init; }
    public PathOriginKind OriginKind { get; init; }
    public float Speed { get; init; } = MovementPath.DefaultSpeed;
    public bool Loop { get; init; }
    public bool KeepFacing { get; init; }

    /// <summary>The path turns with its origin.</summary>
    public bool Turn { get; init; }

    /// <summary>The saved formation with the points; null when they are in the command.</summary>
    public string? FormationName { get; init; }
    public int Stride { get; init; } = 1;
    public bool Backward { get; init; }
    public IReadOnlyList<MovementPathPoint> Points { get; init; } = [];

    public MovementPath ToPath() => ToPath(Points);

    /// <param name="points">In place of <see cref="Points"/>: the ones of the formation.</param>
    public MovementPath ToPath(IReadOnlyList<MovementPathPoint> points) => new(points, Speed, Loop, KeepFacing);

    /// <summary>Whether the command never ends. It reads the text of a macro too, where variables may stand for the other arguments.</summary>
    public static bool HasLoop(string args) => ArgumentParser.ParseMacroArgs(args).Skip(1).Any(part => Is(part, LoopOption));

    public static bool TryParse(string args, out PathCommand? command, out string error) {
        command = null;
        error = string.Empty;

        var parts = ArgumentParser.ParseMacroArgs(args);
        if (parts.Count == 0) {
            error = "missing character name";
            return false;
        }

        var points = new List<MovementPathPoint>();
        var speed = MovementPath.DefaultSpeed;
        var stride = 1;
        string? formation = null;
        bool loop = false, face = false, turn = false, backward = false, hasFormationOption = false;
        foreach (var part in parts.Skip(1)) {
            if (Is(part, LoopOption)) {
                loop = true;
            } else if (Is(part, FaceOption)) {
                face = true;
            } else if (Is(part, TurnOption)) {
                turn = true;
            } else if (Is(part, BackwardOption)) {
                backward = hasFormationOption = true;
            } else if (HasValue(part, SpeedOption, out var value)) {
                if (!TryParseNumber(value, out speed) || speed <= 0f) {
                    error = $"invalid speed: \"{part}\"";
                    return false;
                }
            } else if (HasValue(part, StrideOption, out value)) {
                hasFormationOption = true;
                if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out stride) || stride < 1) {
                    error = $"invalid stride: \"{part}\"";
                    return false;
                }
            } else if (HasValue(part, FormationOption, out value)) {
                formation = value.Trim();
                if (formation.Length == 0) {
                    error = "missing formation name";
                    return false;
                }
            } else if (TryParsePoint(part, out var point)) {
                points.Add(point);
            } else {
                error = $"invalid argument: \"{part}\"";
                return false;
            }
        }

        if (formation != null && points.Count > 0) {
            error = "use either a formation or points, not both";
            return false;
        }
        if (formation == null && hasFormationOption) {
            error = "stride and backward need a formation";
            return false;
        }
        if (formation == null && points.Count < 2) {
            error = "a path needs at least two points";
            return false;
        }
        if (face && points.Any(point => point.FacingDegrees == null)) {
            error = "face needs an angle on every point";
            return false;
        }

        command = new PathCommand {
            Origin = parts[0],
            OriginKind = GetOriginKind(parts[0]),
            Speed = speed,
            Loop = loop,
            KeepFacing = face,
            Turn = turn,
            FormationName = formation,
            Stride = stride,
            Backward = backward,
            Points = points,
        };
        return true;
    }

    private static PathOriginKind GetOriginKind(string origin) => origin.ToLowerInvariant() switch {
        "target" or "<t>" or "[t]" => PathOriginKind.Target,
        "ftarget" or "focustarget" or "<f>" or "[f]" or "<focus>" or "[focus]" => PathOriginKind.FocusTarget,
        _ => PathOriginKind.Named,
    };

    private static bool Is(string part, string option) => part.Equals(option, StringComparison.OrdinalIgnoreCase);

    private static bool HasValue(string part, string option, out string value) {
        var found = part.StartsWith(option, StringComparison.OrdinalIgnoreCase);
        value = found ? part[option.Length..] : string.Empty;
        return found;
    }

    private static bool TryParsePoint(string text, out MovementPathPoint point) {
        point = default;
        var numbers = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (numbers.Length is not (2 or 3)
            || !TryParseNumber(numbers[0], out var x)
            || !TryParseNumber(numbers[1], out var z))
            return false;

        float? facing = null;
        if (numbers.Length == 3) {
            if (!TryParseNumber(numbers[2], out var degrees))
                return false;
            facing = degrees;
        }
        point = new MovementPathPoint(new Vector2(x, z), facing);
        return true;
    }

    private static bool TryParseNumber(string text, out float value) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && float.IsFinite(value);
}
