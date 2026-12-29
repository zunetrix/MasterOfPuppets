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

    /// <summary>The /moppath line for this path; <see cref="PathCommand.TryParse"/> reads it back.</summary>
    public string ToCommand(string origin, int precision = 2) {
        var line = new StringBuilder($"/moppath \"{ArgumentParser.EscapeQuotedArgument(origin)}\" {PathCommand.SpeedOption}{Speed.ToString("0.##", CultureInfo.InvariantCulture)}");
        if (Loop)
            line.Append(' ').Append(PathCommand.LoopOption);
        if (KeepFacing)
            line.Append(' ').Append(PathCommand.FaceOption);
        foreach (var point in Points) {
            line.Append($" \"{Format(point.Offset.X, precision)} {Format(point.Offset.Y, precision)}");
            if (point.FacingDegrees is { } facing)
                line.Append(' ').Append(Format(facing, precision));
            line.Append('"');
        }
        return line.ToString();
    }

    private static string Format(float value, int precision) {
        var text = value.ToString($"F{Math.Clamp(precision, 0, 6)}", CultureInfo.InvariantCulture);
        return text.StartsWith('-') && text.All(c => c is '-' or '0' or '.') ? text[1..] : text;
    }
}
