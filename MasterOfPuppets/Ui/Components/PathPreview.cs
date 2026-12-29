using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Types;

using MasterOfPuppets.Formations;
using MasterOfPuppets.Movement;

namespace MasterOfPuppets;

/// <summary>
/// Shows the /moppath commands of a macro in the world, as they would run now: the route, where each character starts,
/// and a marker for each one going along it at the speed of the command. Nobody moves.
/// </summary>
internal sealed partial class PathPreview {
    private const long RefreshMs = 250;
    private const float PauseAtEndSeconds = 1f;
    private const uint ColorOrigin = 0xFF33DDFF; // ABGR: yellow
    private const uint ColorSharedLine = 0xD0FFFFFF;

    // ABGR: light blue, green, orange, pink, cyan, red, purple, lime
    private static readonly uint[] Colors = [0xFFFF9933, 0xFF55DD55, 0xFF3399FF, 0xFFCC66FF, 0xFFE5E533, 0xFF5555FF, 0xFFFF66AA, 0xFF33FFBB];

    [GeneratedRegex(@"^/moppath\s+(.*)$", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex PathRegex();

    private readonly Configuration _config;
    private readonly GroundHeightCache _groundHeights = new();

    /// <param name="Key">The same for paths on the same line, wherever they start on it.</param>
    /// <param name="Ground">The points on the ground, from the origin.</param>
    private sealed record Route(int Key, MovementPath Path, ulong OriginId, Vector3 Origin, Vector3[] Ground) {
        /// <summary>The points in the world, written again every frame.</summary>
        public Vector3[] World { get; } = new Vector3[Ground.Length];
    }

    /// <summary>A line on the ground.</summary>
    private sealed record Line(Route Route, uint Color);

    /// <summary>Who goes through the routes, one after the other.</summary>
    private sealed record Walker(Route[] Routes, MovementPath[] Paths, uint Color, string Label);

    // the /moppath lines of the macro, read again only when something in them can have changed
    private readonly List<(ulong Cid, PathCommand Command)> _commands = [];
    private string _commandsSource = string.Empty;
    private string? _commandsProblem;

    private readonly List<Route> _routes = [];
    private readonly List<Line> _lines = [];
    private readonly List<Walker> _walkers = [];
    private bool _enabled;
    private long _refreshedMs;
    private long _startedMs;

    public PathPreview(Configuration config) {
        _config = config;
    }

    public bool Enabled {
        get => _enabled;
        set {
            _enabled = value;
            ClearRoutes();
            _commands.Clear();
            _commandsSource = string.Empty;
            _refreshedMs = 0;
            _startedMs = Environment.TickCount64;
        }
    }

    /// <summary>What is shown, or why there is nothing.</summary>
    public string Status { get; private set; } = string.Empty;

    /// <summary>Call every frame while the macro is open.</summary>
    public void Draw(Macro macro) {
        if (!_enabled)
            return;

        var now = Environment.TickCount64;
        // the text may be changing, and the origin, the target or the formation too
        if (now - _refreshedMs >= RefreshMs) {
            _refreshedMs = now;
            Refresh(macro);
        }

        var draw = WorldOverlayDraw.Begin();
        if (!draw.IsValid)
            return;

        var seconds = (now - _startedMs) / 1000d;
        var origins = new Dictionary<ulong, Vector3>();
        foreach (var route in _routes) {
            if (!origins.TryGetValue(route.OriginId, out var origin)) {
                origins[route.OriginId] = origin = DalamudApi.ObjectTable.SearchById(route.OriginId)?.Position ?? route.Origin;
                draw.Circle(origin, 0.35f, ColorOrigin, 2f, 20);
            }
            for (var i = 0; i < route.World.Length; i++)
                route.World[i] = origin + route.Ground[i];
        }
        foreach (var line in _lines) {
            draw.Polyline(line.Route.World, line.Color, closed: line.Route.Path.Loop);
            draw.DirectionArrows(line.Route.World, line.Color, closed: line.Route.Path.Loop);
        }
        foreach (var walker in _walkers)
            DrawWalker(draw, walker, seconds);
    }

    private static void DrawWalker(WorldOverlayDraw draw, Walker walker, double seconds) {
        draw.Circle(walker.Routes[0].World[0], 0.35f, walker.Color, 2f, 20);

        (var index, seconds) = PathAt(walker.Paths, seconds);
        var route = walker.Routes[index];
        var sample = route.Path.SampleAt(seconds);
        var position = PositionAt(route, seconds);
        var facing = route.Path.KeepFacing && sample.FacingDegrees is { } degrees
            ? degrees * Angle.DegToRad
            : MathF.Atan2(sample.Direction.X, sample.Direction.Y);
        draw.FilledCircle(position, 0.3f, walker.Color & 0x00FFFFFF | 0x90000000);
        draw.Arrow(position, facing, 0.8f, walker.Color);
        draw.Text(position, walker.Label, 0xFFFFFFFF, new Vector2(0f, -ImGui.GetTextLineHeight()));
    }

    /// <summary>
    /// Which path is walked at a time, and for how long already: one after the other, as in the macro. After the last one
    /// there is a short wait and they start again, unless it loops and never ends.
    /// </summary>
    internal static (int Index, double Seconds) PathAt(IReadOnlyList<MovementPath> paths, double seconds) {
        if (!paths[^1].Loop)
            seconds %= paths.Sum(Duration) + PauseAtEndSeconds;
        var index = 0;
        for (; index < paths.Count - 1 && seconds >= Duration(paths[index]); index++)
            seconds -= Duration(paths[index]);
        return (index, seconds);
    }

    private static double Duration(MovementPath path) => path.Length / path.Speed;

    /// <summary>On the drawn line, so the ground under the marker is not looked for in every frame.</summary>
    private static Vector3 PositionAt(Route route, double seconds) {
        var points = route.World;
        var travelled = Math.Max(0d, seconds * route.Path.Speed);
        var left = (float)(route.Path.Loop && route.Path.Length > 0f ? travelled % route.Path.Length : Math.Min(travelled, route.Path.Length));
        var legs = route.Path.Loop ? points.Length : points.Length - 1;
        for (var i = 0; i < legs; i++) {
            var (from, to) = (points[i], points[(i + 1) % points.Length]);
            var length = Vector2.Distance(new Vector2(from.X, from.Z), new Vector2(to.X, to.Z));
            if (left < length)
                return Vector3.Lerp(from, to, left / length);
            left -= length;
        }
        return route.Path.Loop ? points[0] : points[^1];
    }

    private void ReadCommands(Macro macro) {
        var runtime = MacroRuntimeVariables.FromCurrentGameState(_config.DelayBetweenActions);
        var source = GetSource(macro, runtime);
        if (source == _commandsSource)
            return;
        _commandsSource = source;
        _commandsProblem = null;
        _commands.Clear();
        _startedMs = Environment.TickCount64; // the first path is only seen once when the last one loops

        // as when it runs: each character uses the first command that has it
        var cids = macro.Commands.SelectMany(command => command.GetEffectiveCids(_config.CidsGroups)).Distinct();
        foreach (var cid in cids) {
            foreach (var action in macro.CreateCidExecutionPlan(cid, _config.CidsGroups, null, runtime).ResolveAllActions()) {
                if (PathRegex().Match(action) is not { Success: true } match)
                    continue;
                if (!PathCommand.TryParse(match.Groups[1].Value, out var command, out var error)) {
                    _commandsProblem ??= $"{GetName(cid)}: {error}";
                    continue;
                }
                _commands.Add((cid, command!));
                if (command!.Loop)
                    break; // it never ends, so nothing after it runs
            }
        }
    }

    /// <summary>Everything the lines of the macro are made from.</summary>
    private string GetSource(Macro macro, MacroRuntimeVariables runtime) {
        var source = new StringBuilder(macro.Variables).Append('\0');
        foreach (var (name, value) in runtime.ToDictionary())
            source.Append(name).Append('=').Append(value).Append('\0');
        foreach (var command in macro.Commands) {
            source.Append(command.Actions).Append('\0').AppendJoin(',', command.Cids).Append('\0');
            foreach (var group in _config.CidsGroups) {
                if (command.GroupIds.Contains(group.Name))
                    source.Append(group.Name).Append(':').AppendJoin(',', group.Cids).Append('\0');
            }
        }
        return source.ToString();
    }

    private void ClearRoutes() {
        _routes.Clear();
        _lines.Clear();
        _walkers.Clear();
    }

    private void Refresh(Macro macro) {
        ClearRoutes();
        Status = string.Empty;
        if (DalamudApi.ObjectTable.LocalPlayer == null) {
            Status = "Log in to see the paths.";
            return;
        }

        ReadCommands(macro);
        // one search for each origin: everyone usually goes around the same one
        var origins = new Dictionary<(PathOriginKind, string), IGameObject?>();
        IGameObject? FindOrigin(PathCommand command) {
            var key = (command.OriginKind, command.Origin);
            if (!origins.TryGetValue(key, out var origin))
                origins[key] = origin = PathCommandResolver.FindOrigin(command);
            return origin;
        }

        var routes = new Dictionary<(int, Vector2, Vector2, float, bool), Route>();
        var routesOf = new Dictionary<ulong, List<Route>>();
        string? problem = _commandsProblem, missingOrigin = null;
        foreach (var (cid, command) in _commands) {
            if (!PathCommandResolver.TryResolve(_config, command, cid, out var resolved, out var error, aroundMeWhenMissing: true, FindOrigin)) {
                problem ??= $"{GetName(cid)}: {error}";
                continue;
            }
            if (resolved!.OriginMissing)
                missingOrigin ??= command.OriginKind == PathOriginKind.Named ? $"\"{command.Origin}\" is not here" : "nothing is targeted";

            // the same path is the same object, to find who shares it
            var path = resolved.Path;
            var routeKey = GetRouteKey(resolved);
            var key = (routeKey, Round(path.Points[0].Offset), Round(path.Points[Math.Min(1, path.Points.Count - 1)].Offset), path.Speed, path.KeepFacing);
            if (!routes.TryGetValue(key, out var route)) {
                var origin = resolved.OriginPosition;
                routes[key] = route = new Route(routeKey, path, resolved.OriginId, origin, path.Points
                    .Select(point => _groundHeights.Snap(origin + new Vector3(point.Offset.X, 0f, point.Offset.Y)) - origin).ToArray());
                _routes.Add(route);
            }
            if (!routesOf.TryGetValue(cid, out var own))
                routesOf[cid] = own = [];
            own.Add(route);
        }

        // characters that do the very same share a marker
        foreach (var same in routesOf.GroupBy(pair => string.Join(',', pair.Value.Select(route => _routes.IndexOf(route))))) {
            var own = same.First().Value.ToArray();
            var names = same.Select(pair => GetName(pair.Key)).ToList();
            _walkers.Add(new Walker(
                own,
                own.Select(route => route.Path).ToArray(),
                Colors[_walkers.Count % Colors.Length],
                names.Count == 1 ? names[0] : $"{names[0]} +{names.Count - 1}"));
        }

        // and a line is drawn once, in a neutral color when more than one marker uses it
        foreach (var line in _routes.GroupBy(route => route.Key)) {
            var walkers = _walkers.Where(walker => walker.Routes.Any(route => route.Key == line.Key)).ToList();
            _lines.Add(new Line(line.First(), walkers.Count == 1 ? walkers[0].Color : ColorSharedLine));
        }

        Status = _walkers.Count == 0
            ? problem ?? "No /moppath with characters in this macro."
            : missingOrigin != null ? $"Paths shown around you: {missingOrigin}." : problem ?? string.Empty;
    }

    private static int GetRouteKey(ResolvedPath resolved) {
        var offsets = resolved.Path.Points.Select(point => Round(point.Offset)).ToArray();
        // a loop is the same one wherever each path starts on it, but not when it goes the other way
        var first = 0;
        for (var i = 1; resolved.Path.Loop && i < offsets.Length; i++) {
            if ((offsets[i].X, offsets[i].Y).CompareTo((offsets[first].X, offsets[first].Y)) < 0)
                first = i;
        }
        var key = new HashCode();
        key.Add(resolved.OriginId);
        key.Add(resolved.Path.Loop);
        for (var i = 0; i < offsets.Length; i++)
            key.Add(offsets[(first + i) % offsets.Length]);
        return key.ToHashCode();
    }

    private static Vector2 Round(Vector2 offset) => new(MathF.Round(offset.X, 2), MathF.Round(offset.Y, 2));

    private string GetName(ulong cid) =>
        _config.Characters.FirstOrDefault(character => character.Cid == cid)?.Name is { Length: > 0 } name
            ? FormationCharacterName.GetBaseCharacterName(name)
            : cid.ToString();
}
