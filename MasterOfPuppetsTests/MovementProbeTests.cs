using System;
using System.Numerics;

using MasterOfPuppets.Movement;

using Xunit;

public class MovementProbeTests {
    [Fact]
    public void Update_Measures_OnceTheCharacterStandsStill() {
        var probe = new MovementProbe();
        probe.Begin("test", Vector3.Zero, 0f, new Vector3(0f, 0f, 2f), 90.Degrees(), nowMs: 0);

        Assert.Null(probe.Update(new Vector3(0f, 0f, 1f), 0f, busy: true, nowMs: 100));
        Assert.Null(probe.Update(new Vector3(0f, 3f, 1.9f), MathF.PI / 2f, busy: false, nowMs: 400));
        Assert.Null(probe.Update(new Vector3(0f, 3f, 1.9f), MathF.PI / 2f, busy: false, nowMs: 800));
        var result = probe.Update(new Vector3(0f, 3f, 1.9f), MathF.PI / 2f, busy: false, nowMs: 900);

        Assert.NotNull(result);
        Assert.Equal(2f, result.Value.Distance, 3);
        Assert.Equal(0.1f, result.Value.Error, 3);
        Assert.Equal(0f, result.Value.FacingErrorDegrees!.Value, 2);
        Assert.Equal(0.4f, result.Value.Seconds, 3);
        Assert.False(probe.IsRunning);
    }

    [Fact]
    public void Update_Waits_WhileTheMoveIsBusy() {
        var probe = new MovementProbe();
        probe.Begin("test", Vector3.Zero, 0f, Vector3.UnitZ, null, nowMs: 0);

        Assert.Null(probe.Update(Vector3.Zero, 0f, busy: true, nowMs: 5000));
        Assert.NotNull(probe.Update(Vector3.Zero, 0f, busy: false, nowMs: 5016));
    }
}
