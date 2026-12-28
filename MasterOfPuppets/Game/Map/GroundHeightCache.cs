using System;
using System.Collections.Generic;
using System.Numerics;

namespace MasterOfPuppets;

/// <summary>
/// Ground height under the points of a world overlay, so a still marker costs one raycast instead of one per frame.
/// Only the height is kept: the caller's X and Z are always returned unchanged. Emptied when the zone changes.
/// </summary>
internal sealed class GroundHeightCache {
    public const int MaxEntries = 512;

    private readonly Func<Vector3, float?> _sampleHeight;
    private readonly Func<uint> _getTerritory;
    private readonly Dictionary<(int, int, int), float?> _heights = [];
    private uint _territory;

    public GroundHeightCache()
        : this(position => WorldPositionPicker.TryGetGround(position, out var ground) ? ground.Y : null,
            () => DalamudApi.ClientState.TerritoryType) {
    }

    internal GroundHeightCache(Func<Vector3, float?> sampleHeight, Func<uint> getTerritory) {
        _sampleHeight = sampleHeight;
        _getTerritory = getTerritory;
    }

    /// <summary><paramref name="position"/> at ground height, or unchanged when there is no ground under it.</summary>
    public Vector3 Snap(Vector3 position) {
        var territory = _getTerritory();
        if (territory != _territory || _heights.Count >= MaxEntries) {
            _heights.Clear();
            _territory = territory;
        }

        var key = ((int)MathF.Round(position.X * 10f), (int)MathF.Round(position.Y), (int)MathF.Round(position.Z * 10f));
        if (!_heights.TryGetValue(key, out var height))
            _heights[key] = height = _sampleHeight(position);

        return height is { } y ? position with { Y = y } : position;
    }
}
