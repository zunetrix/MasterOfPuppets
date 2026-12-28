using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

using MasterOfPuppets.Util;

namespace MasterOfPuppets.Movement;

/// <param name="Offset">X (east) and Z (south) from the path's origin.</param>
/// <param name="FacingDegrees">In the game's own rotation, like /mopmoverelativeto (0 = south, 90 = east).</param>
internal readonly record struct MovementPathPoint(Vector2 Offset, float? FacingDegrees = null);

/// <param name="Offset">Where on the path, from its origin.</param>
/// <param name="Direction">Unit vector along the path.</param>
internal readonly record struct MovementPathSample(Vector2 Offset, Vector2 Direction, float? FacingDegrees);

/// <summary>A route around an origin, walked at a constant speed. Written in macros as a /moppath line.</summary>
internal sealed class MovementPath {
    public const float DefaultSpeed = 5f;
    public const float MinSpeed = 0.5f;
    public const float MaxSpeed = 6f;

    private const string SpeedOption = "speed=";
    private const string LoopOption = "loop";
    private const string FaceOption = "face";
    private const float MinLegLength = 0.001f;

    private readonly List<MovementPathPoint> _route = [];
    private readonly List<float> _distances = [];

    public MovementPath(IReadOnlyList<MovementPathPoint> points, float speed = DefaultSpeed, bool loop = false, bool keepFacing = false) {
        Points = points;
        Speed = Math.Clamp(speed, MinSpeed, MaxSpeed);
        Loop = loop;
        KeepFacing = keepFacing;

        // the route without the zero-length legs, which have no direction; closed when it loops
        foreach (var point in loop ? points.Append(points[0]) : points) {
            var leg = _route.Count == 0 ? 0f : Vector2.Distance(_route[^1].Offset, point.Offset);
            if (_route.Count > 0 && leg < MinLegLength)
                continue;
            _distances.Add(_route.Count == 0 ? 0f : _distances[^1] + leg);
            _route.Add(point);
        }
    }

    public IReadOnlyList<MovementPathPoint> Points { get; }

    /// <summary>Yalms per second.</summary>
    public float Speed { get; }
    public bool Loop { get; }

    /// <summary>Face each point's angle while moving, instead of where the character goes.</summary>
    public bool KeepFacing { get; }

    /// <summary>Length of the route, with the way back to the first point when it loops.</summary>
    public float Length => _distances[^1];

    public bool IsFinished(double seconds) => Length <= 0f || !Loop && seconds * Speed >= Length;

    public MovementPathSample SampleAt(double seconds) {
        if (_route.Count < 2)
            return new MovementPathSample(_route[0].Offset, Vector2.Zero, _route[0].FacingDegrees);

        var travelled = Math.Max(0d, seconds * Speed);
        var distance = (float)(Loop ? travelled % Length : Math.Min(travelled, Length));
        var leg = 1;
        while (leg < _route.Count - 1 && _distances[leg] <= distance)
            leg++;

        var (from, to) = (_route[leg - 1], _route[leg]);
        var length = _distances[leg] - _distances[leg - 1];
        var progress = Math.Clamp((distance - _distances[leg - 1]) / length, 0f, 1f);
        return new MovementPathSample(
            Vector2.Lerp(from.Offset, to.Offset, progress),
            (to.Offset - from.Offset) / length,
            LerpFacing(from.FacingDegrees, to.FacingDegrees, progress));
    }

    private static float? LerpFacing(float? from, float? to, float progress) {
        if (from is not { } start || to is not { } end)
            return from ?? to;
        return start + MathF.IEEERemainder(end - start, 360f) * progress;
    }

    /// <summary>Reads the arguments of /moppath: "origin" [speed=N] [loop] [face] "X Z [angle]" "X Z [angle]" ...</summary>
    public static bool TryParse(string args, out string origin, out MovementPath? path, out string error) {
        origin = string.Empty;
        path = null;
        error = string.Empty;

        var parts = ArgumentParser.ParseMacroArgs(args);
        if (parts.Count == 0) {
            error = "missing character name";
            return false;
        }

        origin = parts[0];
        var points = new List<MovementPathPoint>();
        var speed = DefaultSpeed;
        bool loop = false, face = false;
        foreach (var part in parts.Skip(1)) {
            if (part.Equals(LoopOption, StringComparison.OrdinalIgnoreCase)) {
                loop = true;
            } else if (part.Equals(FaceOption, StringComparison.OrdinalIgnoreCase)) {
                face = true;
            } else if (part.StartsWith(SpeedOption, StringComparison.OrdinalIgnoreCase)) {
                if (!TryParseNumber(part[SpeedOption.Length..], out speed) || speed <= 0f) {
                    error = $"invalid speed: \"{part}\"";
                    return false;
                }
            } else if (TryParsePoint(part, out var point)) {
                points.Add(point);
            } else {
                error = $"invalid argument: \"{part}\"";
                return false;
            }
        }

        if (points.Count < 2) {
            error = "a path needs at least two points";
            return false;
        }
        if (face && points.Any(point => point.FacingDegrees == null)) {
            error = "face needs an angle on every point";
            return false;
        }

        path = new MovementPath(points, speed, loop, face);
        return true;
    }

    /// <summary>The /moppath line for this path; <see cref="TryParse"/> reads it back.</summary>
    public string ToCommand(string origin, int precision = 2) {
        var line = new StringBuilder($"/moppath \"{ArgumentParser.EscapeQuotedArgument(origin)}\" {SpeedOption}{Speed.ToString("0.##", CultureInfo.InvariantCulture)}");
        if (Loop)
            line.Append(' ').Append(LoopOption);
        if (KeepFacing)
            line.Append(' ').Append(FaceOption);
        foreach (var point in Points) {
            line.Append($" \"{Format(point.Offset.X, precision)} {Format(point.Offset.Y, precision)}");
            if (point.FacingDegrees is { } facing)
                line.Append(' ').Append(Format(facing, precision));
            line.Append('"');
        }
        return line.ToString();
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

    private static string Format(float value, int precision) {
        var text = value.ToString($"F{Math.Clamp(precision, 0, 6)}", CultureInfo.InvariantCulture);
        return text.StartsWith('-') && text.All(c => c is '-' or '0' or '.') ? text[1..] : text;
    }
}
