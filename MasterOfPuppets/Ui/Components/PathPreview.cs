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

    /// <param name="Ground">The points on the ground, from the origin.</param>
    private sealed record Item(MovementPath Path, ulong OriginId, Vector3 Origin, Vector3[] Ground, uint Color, bool DrawLine, bool SharedLine, string Label) {
        /// <summary>The points in the world, written again every frame.</summary>
        public Vector3[] World { get; } = new Vector3[Ground.Length];
    }

    // the /moppath lines of the macro, read again only when something in them can have changed
    private readonly List<(ulong Cid, PathCommand Command)> _commands = [];
    private string _commandsSource = string.Empty;
    private string? _commandsProblem;

    private readonly List<Item> _items = [];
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
            _items.Clear();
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
        foreach (var item in _items) {
            if (!origins.TryGetValue(item.OriginId, out var origin)) {
                origins[item.OriginId] = origin = DalamudApi.ObjectTable.SearchById(item.OriginId)?.Position ?? item.Origin;
                draw.Circle(origin, 0.35f, ColorOrigin, 2f, 20);
            }
            for (var i = 0; i < item.World.Length; i++)
                item.World[i] = origin + item.Ground[i];
            if (item.DrawLine)
                DrawRoute(draw, item);
        }
        foreach (var item in _items)
            DrawCharacter(draw, item, seconds);
    }

    private static void DrawRoute(WorldOverlayDraw draw, Item item) {
        var color = item.SharedLine ? ColorSharedLine : item.Color;
        draw.Polyline(item.World, color, closed: item.Path.Loop);
        draw.DirectionArrows(item.World, color, closed: item.Path.Loop);
    }

    private static void DrawCharacter(WorldOverlayDraw draw, Item item, double seconds) {
        draw.Circle(item.World[0], 0.35f, item.Color, 2f, 20);

        // a path that ends waits a little there, and starts again
        if (!item.Path.Loop)
            seconds %= item.Path.Length / item.Path.Speed + PauseAtEndSeconds;
        var sample = item.Path.SampleAt(seconds);
        var position = PositionAt(item, seconds);
        var facing = item.Path.KeepFacing && sample.FacingDegrees is { } degrees
            ? degrees * Angle.DegToRad
            : MathF.Atan2(sample.Direction.X, sample.Direction.Y);
        draw.FilledCircle(position, 0.3f, item.Color & 0x00FFFFFF | 0x90000000);
        draw.Arrow(position, facing, 0.8f, item.Color);
        draw.Text(position, item.Label, 0xFFFFFFFF, new Vector2(0f, -ImGui.GetTextLineHeight()));
    }

    /// <summary>On the drawn line, so the ground under the marker is not looked for in every frame.</summary>
    private static Vector3 PositionAt(Item item, double seconds) {
        var points = item.World;
        var travelled = Math.Max(0d, seconds * item.Path.Speed);
        var left = (float)(item.Path.Loop && item.Path.Length > 0f ? travelled % item.Path.Length : Math.Min(travelled, item.Path.Length));
        var legs = item.Path.Loop ? points.Length : points.Length - 1;
        for (var i = 0; i < legs; i++) {
            var (from, to) = (points[i], points[(i + 1) % points.Length]);
            var length = Vector2.Distance(new Vector2(from.X, from.Z), new Vector2(to.X, to.Z));
            if (left < length)
                return Vector3.Lerp(from, to, left / length);
            left -= length;
        }
        return item.Path.Loop ? points[0] : points[^1];
    }

    private void ReadCommands(Macro macro) {
        var runtime = MacroRuntimeVariables.FromCurrentGameState(_config.DelayBetweenActions);
        var source = GetSource(macro, runtime);
        if (source == _commandsSource)
            return;
        _commandsSource = source;
        _commandsProblem = null;
        _commands.Clear();

        // as when it runs: each character uses the first command that has it
        var cids = macro.Commands.SelectMany(command => command.GetEffectiveCids(_config.CidsGroups)).Distinct();
        foreach (var cid in cids) {
            foreach (var action in macro.CreateCidExecutionPlan(cid, _config.CidsGroups, null, runtime).ResolveAllActions()) {
                if (PathRegex().Match(action) is not { Success: true } match)
                    continue;
                if (PathCommand.TryParse(match.Groups[1].Value, out var command, out var error))
                    _commands.Add((cid, command!));
                else
                    _commandsProblem ??= $"{GetName(cid)}: {error}";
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

    private void Refresh(Macro macro) {
        _items.Clear();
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

        var paths = new List<(ulong Cid, ResolvedPath Resolved, int Route, (Vector2, Vector2) Start)>();
        string? problem = _commandsProblem, missingOrigin = null;
        foreach (var (cid, command) in _commands) {
            if (!PathCommandResolver.TryResolve(_config, command, cid, out var resolved, out var error, aroundMeWhenMissing: true, FindOrigin)) {
                problem ??= $"{GetName(cid)}: {error}";
                continue;
            }
            if (resolved!.OriginMissing)
                missingOrigin ??= command.OriginKind == PathOriginKind.Named ? $"\"{command.Origin}\" is not here" : "nothing is targeted";
            var points = resolved.Path.Points;
            paths.Add((cid, resolved, GetRouteKey(resolved), (Round(points[0].Offset), Round(points[Math.Min(1, points.Count - 1)].Offset))));
        }

        // characters with the very same path share a marker, and those that only start elsewhere on it share the line
        var routes = paths.GroupBy(path => path.Route).ToDictionary(
            group => group.Key, group => group.Select(path => path.Start).Distinct().Count());
        var drawn = new HashSet<int>();
        foreach (var same in paths.GroupBy(path => (path.Route, path.Start, path.Resolved.Path.Speed))) {
            var resolved = same.First().Resolved;
            var origin = resolved.OriginPosition;
            var names = same.Select(path => GetName(path.Cid)).Distinct().ToList();
            _items.Add(new Item(
                resolved.Path,
                resolved.OriginId,
                origin,
                resolved.Path.Points.Select(point => _groundHeights.Snap(origin + new Vector3(point.Offset.X, 0f, point.Offset.Y)) - origin).ToArray(),
                Colors[_items.Count % Colors.Length],
                drawn.Add(same.Key.Route),
                routes[same.Key.Route] > 1,
                names.Count == 1 ? names[0] : $"{names[0]} +{names.Count - 1}"));
        }

        Status = _items.Count == 0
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
