using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;

using Dalamud.Bindings.ImGui;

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
    private readonly GroundHeightCache _routeHeights = new();
    // apart: the markers are always on new ground, and would empty the cache of the routes
    private readonly GroundHeightCache _markerHeights = new();

    private sealed record Item(MovementPath Path, ulong OriginId, Vector3 Origin, uint Color, bool DrawLine, bool SharedLine, List<string> Names);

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
            if (item.DrawLine)
                DrawRoute(draw, item, origin);
        }
        foreach (var item in _items)
            DrawCharacter(draw, item, origins[item.OriginId], seconds);
    }

    private void DrawRoute(WorldOverlayDraw draw, Item item, Vector3 origin) {
        var points = item.Path.Points.Select(point => _routeHeights.Snap(ToWorld(origin, point.Offset))).ToArray();
        var color = item.SharedLine ? ColorSharedLine : item.Color;
        draw.Polyline(points, color, closed: item.Path.Loop);
        draw.DirectionArrows(points, color, closed: item.Path.Loop);
    }

    private void DrawCharacter(WorldOverlayDraw draw, Item item, Vector3 origin, double seconds) {
        draw.Circle(_routeHeights.Snap(ToWorld(origin, item.Path.Points[0].Offset)), 0.35f, item.Color, 2f, 20);

        // a path that ends waits a little there, and starts again
        if (!item.Path.Loop)
            seconds %= item.Path.Length / item.Path.Speed + PauseAtEndSeconds;
        var sample = item.Path.SampleAt(seconds);
        var position = _markerHeights.Snap(ToWorld(origin, sample.Offset));
        var facing = item.Path.KeepFacing && sample.FacingDegrees is { } degrees
            ? degrees * Angle.DegToRad
            : MathF.Atan2(sample.Direction.X, sample.Direction.Y);
        draw.FilledCircle(position, 0.3f, item.Color & 0x00FFFFFF | 0x90000000);
        draw.Arrow(position, facing, 0.8f, item.Color);
        draw.Text(position, item.Names.Count switch {
            0 => string.Empty,
            1 => item.Names[0],
            _ => $"{item.Names[0]} +{item.Names.Count - 1}",
        }, 0xFFFFFFFF, new Vector2(0f, -ImGui.GetTextLineHeight()));
    }

    private void Refresh(Macro macro) {
        _items.Clear();
        Status = string.Empty;
        if (DalamudApi.ObjectTable.LocalPlayer == null) {
            Status = "Log in to see the paths.";
            return;
        }

        var runtime = MacroRuntimeVariables.FromCurrentGameState(_config.DelayBetweenActions);
        var paths = new List<(string Line, ulong Cid, ResolvedPath Resolved)>();
        string? problem = null, missingOrigin = null;
        // as when it runs: each character uses the first command that has it
        var cids = macro.Commands.SelectMany(command => command.GetEffectiveCids(_config.CidsGroups)).Distinct();
        foreach (var cid in cids) {
            foreach (var action in macro.CreateCidExecutionPlan(cid, _config.CidsGroups, null, runtime).ResolveAllActions()) {
                if (PathRegex().Match(action) is not { Success: true } match)
                    continue;
                if (!PathCommand.TryParse(match.Groups[1].Value, out var command, out var error)
                    || !PathCommandResolver.TryResolve(_config, command!, cid, out var resolved, out error, aroundMeWhenMissing: true)) {
                    problem ??= $"{GetName(cid)}: {error}";
                    continue;
                }
                if (resolved!.OriginMissing)
                    missingOrigin ??= command!.OriginKind == PathOriginKind.Named ? $"\"{command.Origin}\" is not here" : "nothing is targeted";
                paths.Add((action, cid, resolved));
            }
        }

        // characters with the very same path share a marker, and those that only start elsewhere on it share the line
        var routes = paths.GroupBy(path => GetRouteKey(path.Resolved)).ToDictionary(
            group => group.Key, group => group.Select(path => GetStartKey(path.Resolved)).Distinct().Count());
        var drawn = new HashSet<string>();
        foreach (var same in paths.GroupBy(path => (Route: GetRouteKey(path.Resolved), Start: GetStartKey(path.Resolved), path.Resolved.Path.Speed))) {
            var resolved = same.First().Resolved;
            _items.Add(new Item(
                resolved.Path,
                resolved.OriginId,
                resolved.OriginPosition,
                Colors[_items.Count % Colors.Length],
                drawn.Add(same.Key.Route),
                routes[same.Key.Route] > 1,
                same.Select(path => GetName(path.Cid)).Distinct().ToList()));
        }

        Status = _items.Count == 0
            ? problem ?? "No /moppath with characters in this macro."
            : missingOrigin != null ? $"Paths shown around you: {missingOrigin}." : problem ?? string.Empty;
    }

    private static string GetRouteKey(ResolvedPath resolved) {
        var offsets = resolved.Path.Points.Select(point => $"{point.Offset.X:F2},{point.Offset.Y:F2}").ToArray();
        // a loop is the same one wherever each path starts on it, but not when it goes the other way
        if (resolved.Path.Loop) {
            var first = Array.IndexOf(offsets, offsets.Min(StringComparer.Ordinal));
            offsets = [.. offsets[first..], .. offsets[..first]];
        }
        return $"{resolved.OriginId}|{resolved.Path.Loop}|{string.Join(';', offsets)}";
    }

    private static string GetStartKey(ResolvedPath resolved) =>
        string.Join(';', resolved.Path.Points.Take(2).Select(point => $"{point.Offset.X:F2},{point.Offset.Y:F2}"));

    private string GetName(ulong cid) =>
        _config.Characters.FirstOrDefault(character => character.Cid == cid)?.Name is { Length: > 0 } name
            ? FormationCharacterName.GetBaseCharacterName(name)
            : cid.ToString();

    private static Vector3 ToWorld(Vector3 origin, Vector2 offset) => origin + new Vector3(offset.X, 0f, offset.Y);
}
