using Ares.Common.GameData;
using Ares.Raid.World.Enemies;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.Tests.World;

public sealed class VaporizerBeamTests
{
    [Fact]
    public void Beam_telegraphs_for_extracted_charge_and_ready_time_then_sweeps_and_completes()
    {
        VaporizerBeamTiming timing = new(ChargeSeconds: 1.5, SweepSeconds: 2.0, ReadySeconds: 0.23);
        Assert.Equal(1.73, timing.TotalTelegraphSeconds, precision: 6);
        Assert.Equal(3.73, timing.TotalSeconds, precision: 6);

        VaporizerBeam beam = new(timing);
        Vector3D start = new(0, 0, 100);
        Vector3D end = new(1000, 500, 100);

        VaporizerBeamState started = beam.Start(10.0, start, end);
        Assert.Equal(VaporizerBeamPhase.Telegraphing, started.Phase);
        Assert.False(started.IsFiring);
        Assert.Equal(start, started.AimPoint);

        VaporizerBeamState midCharge = beam.Advance(10.865);
        Assert.Equal(VaporizerBeamPhase.Telegraphing, midCharge.Phase);
        Assert.False(midCharge.IsFiring);
        Assert.Equal(0.5, midCharge.ChargeProgress, precision: 3);
        Assert.Equal(0, midCharge.SweepProgress);

        VaporizerBeamState sweepStart = beam.Advance(11.73);
        Assert.Equal(VaporizerBeamPhase.Sweeping, sweepStart.Phase);
        Assert.True(sweepStart.IsFiring);
        Assert.Equal(1, sweepStart.ChargeProgress);
        Assert.Equal(0, sweepStart.SweepProgress, precision: 3);

        VaporizerBeamState midSweep = beam.Advance(12.73);
        Assert.Equal(VaporizerBeamPhase.Sweeping, midSweep.Phase);
        Assert.True(midSweep.IsFiring);
        Assert.Equal(0.5, midSweep.SweepProgress, precision: 3);
        Assert.Equal(500, midSweep.AimPoint.X, precision: 3);
        Assert.Equal(250, midSweep.AimPoint.Y, precision: 3);

        VaporizerBeamState done = beam.Advance(13.73);
        Assert.Equal(VaporizerBeamPhase.Completed, done.Phase);
        Assert.False(done.IsFiring);
        Assert.Equal(1, done.SweepProgress);
        Assert.Equal(end, done.AimPoint);
    }

    [Fact]
    public void Beam_cancels_immediately_on_stagger_during_telegraph_and_sweep()
    {
        VaporizerBeamTiming timing = new(ChargeSeconds: 1.0, SweepSeconds: 2.0);
        Vector3D start = new(0, 0, 100);
        Vector3D end = new(1000, 0, 100);

        VaporizerBeam duringCharge = new(timing);
        duringCharge.Start(0, start, end);
        VaporizerBeamState chargeCancelled = duringCharge.Advance(0.5, staggered: true);
        Assert.Equal(VaporizerBeamPhase.Cancelled, chargeCancelled.Phase);
        Assert.False(chargeCancelled.IsFiring);
        Assert.Equal(VaporizerBeamPhase.Cancelled, duringCharge.Advance(1.5).Phase);

        VaporizerBeam duringSweep = new(timing);
        duringSweep.Start(0, start, end);
        Assert.Equal(VaporizerBeamPhase.Sweeping, duringSweep.Advance(1.5).Phase);
        VaporizerBeamState sweepCancelled = duringSweep.Advance(2.0, staggered: true);
        Assert.Equal(VaporizerBeamPhase.Cancelled, sweepCancelled.Phase);
        Assert.False(sweepCancelled.IsFiring);
        Assert.Equal(VaporizerBeamPhase.Cancelled, duringSweep.Advance(3.0).Phase);
    }

    [Fact]
    public void SampleSweep_interpolates_multi_leg_swipe_and_clamps_to_final_leg()
    {
        ArcLaserSwipeLeg[] legs =
        [
            new(-200, 200, 1.0),
            new(200, 600, 2.0),
        ];

        Assert.Equal(-200, VaporizerBeam.SampleSweep(legs, 0), precision: 6);
        Assert.Equal(0, VaporizerBeam.SampleSweep(legs, 0.5), precision: 6);
        Assert.Equal(200, VaporizerBeam.SampleSweep(legs, 1.0), precision: 6);
        Assert.Equal(400, VaporizerBeam.SampleSweep(legs, 2.0), precision: 6);
        Assert.Equal(600, VaporizerBeam.SampleSweep(legs, 5.0), precision: 6);
    }
}
