using System;
using System.Numerics;

namespace MasterOfPuppets.Movement;

/// <summary>
/// Classifies the anchor's own locomotion. This deliberately ignores the
/// follower slot's orbital motion so rotating formations retain the original
/// face-target-and-run behavior.
/// </summary>
public sealed class FormationAnchorLocomotionTracker {
    public const float TranslationSampleDistance = 0.01f;
    public const float RotationSampleRadians = 0.0175f;
    public const long MotionHoldMs = 150;

    private Vector3 _lastPosition;
    private float _rotationReference;
    private long _lastTranslationMs;
    private long _lastRotationMs;
    private bool _hasTranslation;
    private bool _hasRotation;
    private bool _lastTranslationWasBackwardOrStrafe;

    public FormationAnchorLocomotionTracker(Vector3 position, float rotation, long nowMs) {
        Reset(position, rotation, nowMs);
    }

    public void Reset(Vector3 position, float rotation, long nowMs) {
        _lastPosition = position;
        _rotationReference = rotation;
        _lastTranslationMs = nowMs;
        _lastRotationMs = nowMs;
        _hasTranslation = false;
        _hasRotation = false;
        _lastTranslationWasBackwardOrStrafe = false;
    }

    public bool Update(Vector3 position, float rotation, long nowMs) {
        var rotationDelta = MathF.Atan2(
            MathF.Sin(rotation - _rotationReference),
            MathF.Cos(rotation - _rotationReference));
        if (MathF.Abs(rotationDelta) >= RotationSampleRadians) {
            _rotationReference = rotation;
            _lastRotationMs = nowMs;
            _hasRotation = true;
        }

        var translation = position - _lastPosition;
        translation.Y = 0f;
        _lastPosition = position;
        if (translation.LengthSquared() >= TranslationSampleDistance * TranslationSampleDistance) {
            _lastTranslationWasBackwardOrStrafe = IsBackwardOrStrafe(translation, rotation);
            _lastTranslationMs = nowMs;
            _hasTranslation = true;
        }

        var rotationIsActive = _hasRotation && nowMs - _lastRotationMs <= MotionHoldMs;
        var translationIsActive = _hasTranslation && nowMs - _lastTranslationMs <= MotionHoldMs;
        return translationIsActive
            && !rotationIsActive
            && _lastTranslationWasBackwardOrStrafe;
    }

    public static bool IsBackwardOrStrafe(Vector3 translation, float facingRadians) {
        translation.Y = 0f;
        if (translation.LengthSquared() <= float.Epsilon)
            return false;

        var forward = facingRadians.Radians().ToDirectionXZ();
        var right = new Vector3(-forward.Z, 0f, forward.X);
        var forwardAmount = Vector3.Dot(translation, forward);
        var rightAmount = Vector3.Dot(translation, right);

        return forwardAmount < 0f
            || MathF.Abs(rightAmount) > MathF.Abs(forwardAmount);
    }
}
