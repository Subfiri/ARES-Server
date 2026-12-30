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
    [Fact]
    public void Direct_cancel_and_state_property_reflect_cancelled_phase()
    {
        VaporizerBeam beam = new(new VaporizerBeamTiming(ChargeSeconds: 1.0, SweepSeconds: 2.0));
        Assert.Equal(VaporizerBeamPhase.Idle, beam.State.Phase);

        beam.Start(0, new Vector3D(0, 0, 100), new Vector3D(1000, 0, 100));
        VaporizerBeamState cancelled = beam.Cancel(0.4);
        Assert.Equal(VaporizerBeamPhase.Cancelled, cancelled.Phase);
        Assert.Equal(cancelled, beam.State);
        Assert.False(beam.State.IsFiring);
        Assert.Equal(0.4, beam.State.ElapsedSeconds, precision: 6);
        Assert.Equal(cancelled, beam.Cancel(1.0));
    }

    [Fact]
    public void Timing_from_laser_uses_swipe_duration_or_beam_seconds()
    {
        ArcLaserSwipeLeg[] legs = [new(-100, 100, 0.8), new(100, 300, 1.2)];
        ArcLaser withSwipe = new(
            CapabilityId: 1,
            Name: "Beam",
            PartIds: [0],
            RequiredIntactness: 0,
            StateMachineClass: "SM",
            WindUpSeconds: 1.5,
            WindDownSeconds: 0.5,
            Beams: 1,
            BeamGapSeconds: 0,
            BeamSeconds: 0.5,
            AbilityClass: "GA",
            Radius: 10,
            Beyond: 500,
            ShootPast: 0,
            HitsOwner: false,
            OncePerBeam: false,
            DamageEffect: "GE",
            Damage: [],
            DamageGapSeconds: 0.1,
            DamageOnTouch: true,
            Muzzles: [])
        {
            Swipe = legs,
        };
        VaporizerBeamTiming swipeTiming = VaporizerBeamTiming.FromLaser(withSwipe);
        Assert.Equal(1.5, swipeTiming.ChargeSeconds, precision: 6);
        Assert.Equal(2.0, swipeTiming.SweepSeconds, precision: 6);

        ArcLaser noSwipe = withSwipe with { Swipe = null, BeamSeconds = 3.0 };
        VaporizerBeamTiming beamTiming = VaporizerBeamTiming.FromLaser(noSwipe);
        Assert.Equal(3.0, beamTiming.SweepSeconds, precision: 6);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Advance_and_cancel_ignore_non_finite_timestamps(double badTime)
    {
        VaporizerBeam beam = new(new VaporizerBeamTiming(ChargeSeconds: 1.0, SweepSeconds: 2.0));
        beam.Start(10.0, new Vector3D(0, 0, 100), new Vector3D(1000, 0, 100));

        VaporizerBeamState progressed = beam.Advance(10.5);
        Assert.Equal(0.5, progressed.ElapsedSeconds, precision: 6);

        VaporizerBeamState unchanged = beam.Advance(badTime);
        Assert.Equal(progressed, unchanged);

        VaporizerBeamState cancelled = beam.Cancel(badTime);
        Assert.Equal(VaporizerBeamPhase.Cancelled, cancelled.Phase);
        Assert.False(cancelled.IsFiring);
        Assert.Equal(0.5, cancelled.ElapsedSeconds, precision: 6);
    }

    [Fact]
    public void Advance_and_cancel_do_not_regress_elapsed_on_backward_timestamp()
    {
        VaporizerBeam beam = new(new VaporizerBeamTiming(ChargeSeconds: 1.0, SweepSeconds: 2.0));
        beam.Start(10.0, new Vector3D(0, 0, 100), new Vector3D(1000, 0, 100));

        VaporizerBeamState advanced = beam.Advance(10.6);
        Assert.Equal(0.6, advanced.ElapsedSeconds, precision: 6);

        VaporizerBeamState backward = beam.Advance(10.2);
        Assert.Equal(0.6, backward.ElapsedSeconds, precision: 6);
        Assert.Equal(0.6, backward.ChargeProgress, precision: 6);

        VaporizerBeamState cancelled = beam.Cancel(10.1);
        Assert.Equal(VaporizerBeamPhase.Cancelled, cancelled.Phase);
        Assert.Equal(0.6, cancelled.ElapsedSeconds, precision: 6);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(-1.0)]
    [InlineData(0.0)]
    public void SampleSweep_returns_initial_point_for_nan_or_non_positive_elapsed(double elapsed)
    {
        ArcLaserSwipeLeg[] legs =
        [
            new(-200, 200, 1.0),
            new(200, 600, 2.0),
        ];

        Assert.Equal(-200, VaporizerBeam.SampleSweep(legs, elapsed), precision: 6);
    }
}
