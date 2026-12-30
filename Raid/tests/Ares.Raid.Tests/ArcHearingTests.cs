using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.Tests;

/// <summary>Tests for <see cref="ArcHearing"/> priority, distance, and recency ranking.</summary>
public sealed class ArcHearingTests
{
    private static readonly Vector3D s_origin = new(0, 0, 0);

    [Fact]
    public void Higher_priority_noise_overrides_closer_lower_priority_noise()
    {
        ArcNoiseEvent footsteps = ArcNoiseEvent.Create(ArcNoiseKind.Footsteps, new Vector3D(100, 0, 0), radiusCm: 500, timestamp: 10.0);
        ArcNoiseEvent lureTrap = ArcNoiseEvent.Create(ArcNoiseKind.LureTrap, new Vector3D(400, 0, 0), radiusCm: 1000, timestamp: 10.0);
        ArcNoiseEvent gunfire = ArcNoiseEvent.Create(ArcNoiseKind.Gunfire, new Vector3D(1200, 0, 0), radiusCm: 2000, timestamp: 10.0);

        ArcHearingDecision? decision = ArcHearing.SelectBest(s_origin, [footsteps, lureTrap, gunfire]);

        Assert.NotNull(decision);
        Assert.Equal(ArcNoiseKind.Gunfire, decision.Event.Kind);
        Assert.True(decision.OverridesPatrol);
        Assert.Equal(1200, decision.DistanceCm, precision: 3);
    }

    [Fact]
    public void Closer_noise_wins_when_priority_matches()
    {
        ArcNoiseEvent farShot = ArcNoiseEvent.Create(ArcNoiseKind.Gunfire, new Vector3D(900, 0, 0), radiusCm: 1500, timestamp: 12.0);
        ArcNoiseEvent nearShot = ArcNoiseEvent.Create(ArcNoiseKind.Gunfire, new Vector3D(300, 0, 0), radiusCm: 1500, timestamp: 11.0);

        ArcHearingDecision? decision = ArcHearing.SelectBest(s_origin, [farShot, nearShot]);

        Assert.NotNull(decision);
        Assert.Equal(300, decision.DistanceCm, precision: 3);
    }

    [Fact]
    public void Lure_trap_overrides_active_footstep_investigation_but_footsteps_do_not_override_gunfire()
    {
        ArcNoiseEvent footsteps = ArcNoiseEvent.Create(ArcNoiseKind.Footsteps, new Vector3D(150, 0, 0), radiusCm: 500, timestamp: 5.0);
        ArcNoiseEvent lure = ArcNoiseEvent.Create(ArcNoiseKind.LureTrap, new Vector3D(400, 0, 0), radiusCm: 800, timestamp: 6.0);
        ArcNoiseEvent gunfire = ArcNoiseEvent.Create(ArcNoiseKind.Gunfire, new Vector3D(600, 0, 0), radiusCm: 1200, timestamp: 5.0);

        ArcHearingDecision? upgraded = ArcHearing.SelectBest(s_origin, [lure], activeInvestigation: footsteps);
        Assert.NotNull(upgraded);
        Assert.Equal(ArcNoiseKind.LureTrap, upgraded.Event.Kind);
        Assert.True(upgraded.OverridesPatrol);

        ArcHearingDecision? kept = ArcHearing.SelectBest(s_origin, [footsteps], activeInvestigation: gunfire);
        Assert.NotNull(kept);
        Assert.Equal(ArcNoiseKind.Gunfire, kept.Event.Kind);
        Assert.False(kept.OverridesPatrol);
    }

    [Fact]
    public void Out_of_range_noise_returns_null()
    {
        ArcNoiseEvent distant = ArcNoiseEvent.Create(ArcNoiseKind.Gunfire, new Vector3D(5000, 0, 0), radiusCm: 1000, timestamp: 1.0);

        Assert.Null(ArcHearing.SelectBest(s_origin, [distant]));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(0.0)]
    [InlineData(-100.0)]
    public void Invalid_radius_noise_events_are_ignored(double badRadius)
    {
        ArcNoiseEvent bad = ArcNoiseEvent.Create(ArcNoiseKind.Gunfire, new Vector3D(10, 0, 0), radiusCm: badRadius, timestamp: 5.0);
        ArcNoiseEvent valid = ArcNoiseEvent.Create(ArcNoiseKind.Footsteps, new Vector3D(200, 0, 0), radiusCm: 500, timestamp: 5.0);

        ArcHearingDecision? decision = ArcHearing.SelectBest(s_origin, [bad, valid]);
        Assert.NotNull(decision);
        Assert.Equal(ArcNoiseKind.Footsteps, decision.Event.Kind);
        Assert.Null(ArcHearing.SelectBest(s_origin, [bad]));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_listener_origin_or_timestamp_is_safely_ignored(double badValue)
    {
        ArcNoiseEvent valid = ArcNoiseEvent.Create(ArcNoiseKind.Footsteps, new Vector3D(100, 0, 0), radiusCm: 500, timestamp: 1.0);
        ArcNoiseEvent badOrigin = ArcNoiseEvent.Create(ArcNoiseKind.Gunfire, new Vector3D(badValue, 0, 0), radiusCm: 1000, timestamp: 2.0);
        ArcNoiseEvent badTime = ArcNoiseEvent.Create(ArcNoiseKind.Gunfire, new Vector3D(50, 0, 0), radiusCm: 1000, timestamp: badValue);

        Assert.Null(ArcHearing.SelectBest(new Vector3D(badValue, 0, 0), [valid]));

        ArcHearingDecision? decision = ArcHearing.SelectBest(s_origin, [badOrigin, badTime, valid]);
        Assert.NotNull(decision);
        Assert.Equal(ArcNoiseKind.Footsteps, decision.Event.Kind);

        // Non-finite active investigation should be cleanly overridden by a valid stimulus.
        ArcHearingDecision? replaced = ArcHearing.SelectBest(s_origin, [valid], activeInvestigation: badOrigin);
        Assert.NotNull(replaced);
        Assert.True(replaced.OverridesPatrol);
        Assert.Equal(ArcNoiseKind.Footsteps, replaced.Event.Kind);
    }
}
