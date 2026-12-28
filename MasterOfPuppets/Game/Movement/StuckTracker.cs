using System;
using System.Numerics;

namespace MasterOfPuppets.Movement;

/// <summary>Tells when a character that should be moving has not left its place for a while.</summary>
public sealed class StuckTracker {
    private Vector3 _lastSignificantPosition;
    private long _lastProgressMs;
    private bool _hasPosition;

    public void Reset() {
        _lastSignificantPosition = default;
        _lastProgressMs = 0;
        _hasPosition = false;
    }

    public bool Update(Vector3 position, long nowMs, float movementTolerance, int timeoutMs) {
        if (!_hasPosition) {
            _lastSignificantPosition = position;
            _lastProgressMs = nowMs;
            _hasPosition = true;
            return false;
        }

        if (Vector3.Distance(position, _lastSignificantPosition) > Math.Max(0, movementTolerance)) {
            _lastSignificantPosition = position;
            _lastProgressMs = nowMs;
            return false;
        }

        return nowMs - _lastProgressMs >= Math.Max(1, timeoutMs);
    }
}
