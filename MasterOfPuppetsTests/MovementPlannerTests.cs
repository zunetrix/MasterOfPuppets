#pragma warning disable CS0618 // the obsolete movement modes still have to work
using System;
using System.Numerics;

using MasterOfPuppets.Movement;

using Xunit;

public class MovementPlannerTests {
    /// <summary>
    /// Walks a point like the game would: full speed at input 1, and the input applied
    /// <paramref name="lagFrames"/> frames after it was read.
    /// </summary>
    private static (MovementStatus Status, float Error, float Seconds) Simulate(
        MovementPlanner planner, int fps, int lagFrames, float maxStep = float.MaxValue, bool snapInput = false) {
        var frame = 1f / fps;
        var position = Vector3.Zero;
        var pending = new System.Collections.Generic.Queue<Vector3>();
        for (var i = 0; i < lagFrames; i++)
            pending.Enqueue(Vector3.Zero);

        for (var i = 0; i < fps * 20; i++) {
            var plan = planner.Plan(position, (long)(i * frame * 1000), frame, walking: false);
            if (plan.Status is MovementStatus.Arrived or MovementStatus.GaveUp)
                return (plan.Status, Vector3.Distance(position, planner.Destination), i * frame);

            var remaining = plan.Target - position;
            var scale = OverrideMovement.GetInputScale(remaining.Length(), plan.ApproachStep);
            if (snapInput)
                scale = 1f;
            var speed = plan.Walk ? MovementPlanner.WalkSpeed : MovementPlanner.RunSpeed;
            pending.Enqueue(remaining == Vector3.Zero
                ? Vector3.Zero
                : Vector3.Normalize(remaining) * MathF.Min(speed * scale * frame, maxStep));
            position += pending.Dequeue();
        }

        return (MovementStatus.Moving, Vector3.Distance(position, planner.Destination), 20f);
    }

    [Theory]
    [InlineData(15, 0)]
    [InlineData(15, 1)]
    [InlineData(30, 1)]
    [InlineData(60, 0)]
    [InlineData(60, 1)]
    [InlineData(144, 1)]
    public void Precise_ArrivesWithinTheGoal_AtAnyFrameRate(int fps, int lagFrames) {
        var planner = new MovementPlanner([new Vector3(3f, 0f, 4f)], SimpleMovementMode.Precise, 0.1f);

        var (status, error, seconds) = Simulate(planner, fps, lagFrames);

        Assert.Equal(MovementStatus.Arrived, status);
        Assert.True(error <= MovementPlanner.GoalTolerance, $"error {error}");
        Assert.True(seconds < 2.5f, $"took {seconds}s");
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    public void Precise_StillArrivesWithinThePrecision_WhenTheGameIgnoresTheInputStrength(int fps) {
        var planner = new MovementPlanner([new Vector3(3f, 0f, 4f)], SimpleMovementMode.Precise, 0.1f);

        var (status, error, _) = Simulate(planner, fps, lagFrames: 0, snapInput: true);

        Assert.Equal(MovementStatus.Arrived, status);
        Assert.True(error <= 0.1f, $"error {error}");
    }

    [Fact]
    public void Precise_GivesUp_WhenBlockedNearTheDestination() {
        var planner = new MovementPlanner([new Vector3(0f, 0f, 0.5f)], SimpleMovementMode.Precise, 0.1f);

        var (status, _, seconds) = Simulate(planner, 60, 0, maxStep: 0f);

        Assert.Equal(MovementStatus.GaveUp, status);
        Assert.InRange(seconds, 2.9f, 3.2f);
    }

    [Fact]
    public void Precise_AcceptsThePrecision_WhenBlockedInsideIt() {
        var planner = new MovementPlanner([new Vector3(0f, 0f, 0.2f)], SimpleMovementMode.Precise, 0.3f);

        var (status, _, seconds) = Simulate(planner, 60, 0, maxStep: 0f);

        Assert.Equal(MovementStatus.Arrived, status);
        Assert.True(seconds < 0.5f);
    }

    [Fact]
    public void Precise_KeepsRunning_WhileFar() {
        var planner = new MovementPlanner([new Vector3(0f, 0f, 5f)], SimpleMovementMode.Precise, 0.1f);

        var plan = planner.Plan(Vector3.Zero, 0, 1f / 60f, walking: false);

        Assert.False(plan.Walk);
        Assert.Equal(0f, plan.ApproachStep);
    }

    [Fact]
    public void Precise_IgnoresTheHeight() {
        var planner = new MovementPlanner([new Vector3(1f, 30f, 1f)], SimpleMovementMode.Precise, 0.1f);

        Assert.Equal(MovementStatus.Arrived, planner.Plan(new Vector3(1f, 0f, 1f), 0, 1f / 60f, false).Status);
    }

    [Fact]
    public void InReach_EndsTheMove_BeforeTheCenterOfASolidObject() {
        var inReach = false;
        var planner = new MovementPlanner([new Vector3(0f, 0f, 20f)], SimpleMovementMode.Precise, 0.3f, () => inReach);

        Assert.Equal(MovementStatus.Moving, planner.Plan(new Vector3(0f, 0f, 5f), 0, 1f / 60f, false).Status);
        inReach = true;
        Assert.Equal(MovementStatus.Arrived, planner.Plan(new Vector3(0f, 0f, 14f), 16, 1f / 60f, false).Status);
    }

    [Fact]
    public void WalkZone_GrowsWithSlowerFrames() {
        Assert.Equal(MovementPlanner.MinWalkZone, MovementPlanner.GetWalkZone(1f / 60f), 3);
        Assert.True(MovementPlanner.GetWalkZone(1f / 15f) > 1f);
        Assert.Equal(MovementPlanner.MaxWalkZone, MovementPlanner.GetWalkZone(1f));
    }

    [Fact]
    public void Continuous_NeverWalks_AndEndsOnceItPassesThePoint() {
        var planner = new MovementPlanner([new Vector3(0f, 0f, 1f)], SimpleMovementMode.Continuous, 0.05f);

        Assert.False(planner.Plan(new Vector3(0f, 0f, 0f), 0, 1f / 60f, false).Walk);
        Assert.Equal(MovementStatus.Moving, planner.Plan(new Vector3(0f, 0f, 0.9f), 16, 1f / 60f, false).Status);
        Assert.Equal(MovementStatus.Arrived, planner.Plan(new Vector3(0f, 0f, 1.2f), 32, 1f / 60f, false).Status);
    }

    [Fact]
    public void Natural_HoldsOnTheSlot_AndResumesWhenItMoves() {
        var planner = new MovementPlanner([new Vector3(0f, 0f, 1f)], SimpleMovementMode.Natural, 0.1f);

        Assert.Equal(MovementStatus.Moving, planner.Plan(Vector3.Zero, 0, 1f / 60f, false).Status);
        Assert.Equal(MovementStatus.Holding, planner.Plan(new Vector3(0f, 0f, 0.95f), 16, 1f / 60f, false).Status);

        planner.UpdateDestination(new Vector3(0f, 0f, 3f));

        Assert.Equal(MovementStatus.Moving, planner.Plan(new Vector3(0f, 0f, 0.95f), 32, 1f / 60f, false).Status);
    }

    [Theory]
    [InlineData(60, false)]
    [InlineData(60, true)]
    [InlineData(20, false)]
    [InlineData(20, true)]
    public void Natural_KeepsGoingBehindAMovingSlot_AndHoldsOnceItStops(int fps, bool walking) {
        var frame = 1f / fps;
        var speed = walking ? MovementPlanner.WalkSpeed : MovementPlanner.RunSpeed;
        var slot = new Vector3(0f, 0f, 1f);
        var planner = new MovementPlanner([slot], SimpleMovementMode.Natural, 0.1f);
        var position = Vector3.Zero;
        var pending = Vector3.Zero;
        var plan = default(MovementPlan);
        for (var i = 0; i < fps * 6; i++) {
            position += pending;
            var leaderMoves = i < fps * 4;
            if (leaderMoves)
                slot.Z += MovementPlanner.WalkSpeed * frame;
            planner.UpdateDestination(slot);
            plan = planner.Plan(position, (long)(i * frame * 1000), frame, walking);
            var distance = Vector3.Distance(position, slot);
            if (leaderMoves) {
                Assert.Equal(MovementStatus.Moving, plan.Status);
                // far enough to turn to where it goes, and behind the slot, not past it
                Assert.True(slot.Z - position.Z > 0.05f, $"{slot.Z - position.Z} at {i}");
            }
            var scale = OverrideMovement.GetInputScale(distance, plan.ApproachStep);
            pending = plan.Status == MovementStatus.Holding || distance < 0.001f || scale < 0.3f
                ? Vector3.Zero
                : Vector3.Normalize(slot - position) * scale * frame * (plan.Walk ? MovementPlanner.WalkSpeed : speed);
        }
        Assert.Equal(MovementStatus.Holding, plan.Status);
    }

    /// <summary>Walks to a slot like the game would: the input a frame late, and ignored when it is too weak.</summary>
    [Theory]
    [InlineData(144)]
    [InlineData(60)]
    [InlineData(30)]
    [InlineData(20)]
    [InlineData(15)]
    [InlineData(10)]
    public void Natural_ReachesAStillSlot_EvenIfTheGameIgnoresAWeakInput(int fps) {
        const float deadZone = 0.36f;
        var frame = 1f / fps;
        var slot = new Vector3(0f, 0f, 3f);
        var planner = new MovementPlanner([slot], SimpleMovementMode.Natural, 0.1f);
        var position = Vector3.Zero;
        var pending = Vector3.Zero;
        var plan = default(MovementPlan);
        for (var i = 0; i < fps * 6; i++) {
            position += pending;
            planner.UpdateDestination(slot);
            plan = planner.Plan(position, (long)(i * frame * 1000), frame, false);
            var distance = Vector3.Distance(position, slot);
            var scale = OverrideMovement.GetInputScale(distance, plan.ApproachStep);
            pending = plan.Status == MovementStatus.Holding || scale < deadZone
                ? Vector3.Zero
                : Vector3.Normalize(slot - position) * scale * frame * (plan.Walk ? MovementPlanner.WalkSpeed : MovementPlanner.RunSpeed);
        }
        Assert.Equal(MovementStatus.Holding, plan.Status);
        Assert.InRange(Vector3.Distance(position, slot), 0f, 0.25f);
    }

    [Fact]
    public void Natural_DoesNotWalk_BehindASlotThatKeepsMoving() {
        var planner = new MovementPlanner([new Vector3(0f, 0f, 0.5f)], SimpleMovementMode.Natural, 0.1f);
        for (var i = 0; i < 300; i++) {
            // always half a yalm behind
            var position = new Vector3(0f, 0f, i * 0.04f);
            planner.UpdateDestination(position + new Vector3(0f, 0f, 0.5f));
            Assert.False(planner.Plan(position, i * 16, 1f / 60f, false).Walk);
        }
    }

    [Fact]
    public void Path_GoesToTheNextWaypoint_OnceItPassesOne() {
        var corner = new Vector3(0f, 0f, 5f);
        var end = new Vector3(5f, 0f, 5f);
        var planner = new MovementPlanner([corner, end], SimpleMovementMode.Precise, 0.1f);

        Assert.Equal(corner, planner.Plan(Vector3.Zero, 0, 1f / 60f, false).Target);
        // half a yalm to the side of the corner, already past it
        Assert.Equal(end, planner.Plan(new Vector3(0.5f, 0f, 5.1f), 16, 1f / 60f, false).Target);
    }

    [Theory]
    [InlineData(1f, 0f, 1f)]
    [InlineData(1f, 0.04f, 1f)]
    [InlineData(0.04f, 0.04f, 0.5f)]
    [InlineData(0f, 0.04f, 0f)]
    public void InputScale_CoversHalfTheDistancePerFrame(float distance, float approachStep, float expected) {
        Assert.Equal(expected, OverrideMovement.GetInputScale(distance, approachStep), 4);
    }

    [Fact]
    public void ShouldHold_ToleratesALittleMore_OnceHolding() {
        Assert.True(MovementPlanner.ShouldHold(0.09f, 0.1f, wasHolding: false));
        Assert.False(MovementPlanner.ShouldHold(0.15f, 0.1f, wasHolding: false));
        Assert.True(MovementPlanner.ShouldHold(0.15f, 0.1f, wasHolding: true));
        Assert.False(MovementPlanner.ShouldHold(0.19f, 0.1f, wasHolding: true));
    }
}
