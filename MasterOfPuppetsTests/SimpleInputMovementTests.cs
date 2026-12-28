#pragma warning disable CS0618 // the obsolete movement modes still have to work
using System.Numerics;

using MasterOfPuppets.Formations;
using MasterOfPuppets.Movement;

using Xunit;

public class SimpleInputMovementTests {

    [Theory]
    [InlineData(SimpleMovementMode.Natural, true)]
    [InlineData(SimpleMovementMode.Continuous, false)]
    [InlineData(SimpleMovementMode.Precise, false)]
    [InlineData(SimpleMovementMode.Forward, false)]
    public void UsesLiveFormationTracking_ForPersistentAnchorModes(SimpleMovementMode mode, bool expected) {
        Assert.Equal(expected, SimpleInputMovement.UsesLiveFormationTracking(mode));
    }

    [Theory]
    [InlineData(0f, 0f, 1f, false)]
    [InlineData(0f, 0f, -1f, true)]
    [InlineData(0f, -1f, 0f, true)]
    [InlineData(0f, 1f, 0f, true)]
    [InlineData(0f, -0.25f, 1f, false)]
    [InlineData(0f, -1f, 0.25f, true)]
    public void FormationAnchorLocomotion_ClassifiesOnlyBackwardOrStrafe(
        float facing,
        float moveX,
        float moveZ,
        bool expected) {
        Assert.Equal(
            expected,
            FormationAnchorLocomotionTracker.IsBackwardOrStrafe(
                new Vector3(moveX, 0f, moveZ),
                facing));
    }

    [Fact]
    public void FormationAnchorLocomotion_RotationWithoutTranslationUsesOriginalMovement() {
        var tracker = new FormationAnchorLocomotionTracker(Vector3.Zero, 0f, nowMs: 0);

        var result = tracker.Update(Vector3.Zero, 0.1f, nowMs: 16);

        Assert.False(result);
    }

    [Fact]
    public void FormationAnchorLocomotion_BackupUsesRelativeMovement() {
        var tracker = new FormationAnchorLocomotionTracker(Vector3.Zero, 0f, nowMs: 0);

        var result = tracker.Update(new Vector3(0f, 0f, -0.1f), 0f, nowMs: 16);

        Assert.True(result);
    }

    [Fact]
    public void FormationAnchorLocomotion_RotationOverridesTranslationNoise() {
        var tracker = new FormationAnchorLocomotionTracker(Vector3.Zero, 0f, nowMs: 0);

        var result = tracker.Update(new Vector3(-0.02f, 0f, 0f), 0.1f, nowMs: 16);

        Assert.False(result);
    }

    [Fact]
    public void FormationAnchorPoseTracker_FreezesStationaryTransformNoise() {
        var tracker = new FormationAnchorPoseTracker(Vector3.Zero, 0f, nowMs: 0);

        tracker.Update(new Vector3(0.01f, 0f, 0f), 0.01f, nowMs: 16);

        Assert.False(tracker.IsMoving);
        Assert.Equal(Vector3.Zero, tracker.AcceptedPosition);
        Assert.Equal(0f, tracker.AcceptedRotation);
    }

    [Fact]
    public void FormationAnchorPoseTracker_TracksMeaningfulRotation() {
        var tracker = new FormationAnchorPoseTracker(Vector3.Zero, 0f, nowMs: 0);
        var rotation = FormationAnchorPoseTracker.RotationDeadZoneRadians + 0.001f;

        tracker.Update(Vector3.Zero, rotation, nowMs: 16);

        Assert.True(tracker.IsMoving);
        Assert.Equal(rotation, tracker.AcceptedRotation);
    }

    [Fact]
    public void FormationAnchorPoseTracker_FreezesAgainAfterQuietPeriod() {
        var tracker = new FormationAnchorPoseTracker(Vector3.Zero, 0f, nowMs: 0);
        tracker.Update(new Vector3(0.03f, 0f, 0f), 0f, nowMs: 16);
        tracker.Update(new Vector3(0.031f, 0f, 0f), 0f, nowMs: 216);
        var acceptedPosition = tracker.AcceptedPosition;

        tracker.Update(new Vector3(0.035f, 0f, 0f), 0.005f, nowMs: 232);

        Assert.False(tracker.IsMoving);
        Assert.Equal(acceptedPosition, tracker.AcceptedPosition);
        Assert.Equal(0f, tracker.AcceptedRotation);
    }

    [Fact]
    public void FormationTrackingSession_RecomputesSlotFromCurrentAnchorRotation() {
        var formation = new Formation {
            Name = "Line",
            Points = [
                new FormationPoint { Offset = Vector3.Zero },
                new FormationPoint { Offset = new Vector3(1f, 0f, 0f) },
            ],
        };

        Assert.True(FormationTrackingSession.TryComputeTarget(
            formation, 1, 0, Vector3.Zero, 0f, out var beforeTurn));
        Assert.True(FormationTrackingSession.TryComputeTarget(
            formation, 1, 0, Vector3.Zero, MathF.PI / 2f, out var afterTurn));

        Assert.Equal(new Vector3(1f, 0f, 0f), beforeTurn.Position);
        Assert.True(Vector3.Distance(new Vector3(0f, 0f, -1f), afterTurn.Position) < 0.0001f);
    }

    [Fact]
    public void UpdateContinuousProgress_Completes_Inside_Precision() {
        var progress = SimpleInputMovement.UpdateContinuousProgress(
            distance: 0.09f,
            precision: 0.1f,
            previousDistance: 0.2f,
            hasApproached: true);

        Assert.True(progress.Complete);
    }

    [Fact]
    public void UpdateContinuousProgress_Keeps_Running_While_Approaching() {
        var progress = SimpleInputMovement.UpdateContinuousProgress(
            distance: 1.5f,
            precision: 0.1f,
            previousDistance: 2f,
            hasApproached: false);

        Assert.False(progress.Complete);
        Assert.True(progress.HasApproached);
    }

    [Fact]
    public void UpdateContinuousProgress_Completes_After_Passing_Closest_Approach() {
        var progress = SimpleInputMovement.UpdateContinuousProgress(
            distance: 1.61f,
            precision: 0.1f,
            previousDistance: 1.5f,
            hasApproached: true);

        Assert.True(progress.Complete);
    }

    [Fact]
    public void UpdateContinuousProgress_Does_Not_Complete_On_First_Large_Sample() {
        var progress = SimpleInputMovement.UpdateContinuousProgress(
            distance: 5f,
            precision: 0.1f,
            previousDistance: null,
            hasApproached: false);

        Assert.False(progress.Complete);
        Assert.False(progress.HasApproached);
    }

    [Fact]
    public void UpdateContinuousProgress_Does_Not_Complete_On_Increase_Before_Approach() {
        var progress = SimpleInputMovement.UpdateContinuousProgress(
            distance: 6f,
            precision: 0.1f,
            previousDistance: 5f,
            hasApproached: false);

        Assert.False(progress.Complete);
        Assert.False(progress.HasApproached);
    }

    [Fact]
    public void ProgressTracker_Does_Not_Report_Stuck_On_First_Sample() {
        var tracker = new SimpleMovementProgressTracker();

        var stuck = tracker.Update(Vector3.Zero, nowMs: 1_000, movementTolerance: 0.05f, timeoutMs: 500);

        Assert.False(stuck);
    }

    [Fact]
    public void ProgressTracker_Reports_Stuck_After_Timeout_Without_Significant_Movement() {
        var tracker = new SimpleMovementProgressTracker();

        Assert.False(tracker.Update(Vector3.Zero, nowMs: 1_000, movementTolerance: 0.05f, timeoutMs: 500));

        var stuck = tracker.Update(new Vector3(0.01f, 0, 0), nowMs: 1_500, movementTolerance: 0.05f, timeoutMs: 500);

        Assert.True(stuck);
    }

    [Fact]
    public void ProgressTracker_Resets_Timeout_When_Position_Changes_Significantly() {
        var tracker = new SimpleMovementProgressTracker();

        Assert.False(tracker.Update(Vector3.Zero, nowMs: 1_000, movementTolerance: 0.05f, timeoutMs: 500));
        Assert.False(tracker.Update(new Vector3(0.10f, 0, 0), nowMs: 1_400, movementTolerance: 0.05f, timeoutMs: 500));

        var stuck = tracker.Update(new Vector3(0.11f, 0, 0), nowMs: 1_800, movementTolerance: 0.05f, timeoutMs: 500);

        Assert.False(stuck);
    }

    [Theory]
    [InlineData(SimpleMovementMode.Continuous, SimpleMovementMode.Precise)]
    [InlineData(SimpleMovementMode.Forward, SimpleMovementMode.Precise)]
    [InlineData(SimpleMovementMode.Natural, SimpleMovementMode.Natural)]
    public void AutoFormationSettings_Loads_Obsolete_Modes_As_Precise(SimpleMovementMode saved, SimpleMovementMode expected) {
        var settings = new MasterOfPuppets.Formations.AutoFormationSettings { MovementMode = saved };

        Assert.Equal(expected, settings.MovementMode);
    }
}
