using System.Runtime.CompilerServices;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.Tests.World;

public sealed class PanelProbeAndBeaconDropEdgeTests
{
    private static readonly Vector3D s_origin = new(0, 0, 0);

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(0)]
    [InlineData(-5)]
    public void SecurityPanelConfig_Validate_rejects_invalid_alarm_duration(double bad)
    {
        SecurityPanelConfig config = new(bad, 10);
        Assert.Throws<ArgumentOutOfRangeException>(() => config.Validate());
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-1)]
    public void SecurityPanelConfig_Validate_rejects_invalid_reinforcement_cooldown(double bad)
    {
        SecurityPanelConfig config = new(10, bad);
        Assert.Throws<ArgumentOutOfRangeException>(() => config.Validate());
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void SecurityPanelAlarm_rejects_non_finite_time_without_poisoning_state(double bad)
    {
        SecurityPanelAlarm panel = new(1, s_origin, new SecurityPanelConfig(AlarmDurationSeconds: 10, ReinforcementCooldownSeconds: 30));
        int waves = 0;

        Assert.Throws<ArgumentOutOfRangeException>(() => panel.OnFailedBreach(bad, (_, _) => waves++));
        Assert.Equal(SecurityPanelPhase.Idle, panel.Phase);
        Assert.Equal(0, waves);

        Assert.True(panel.OnFailedBreach(10, (_, _) => waves++));
        Assert.Equal(SecurityPanelPhase.Alarming, panel.Phase);
        Assert.Equal(20, panel.ResetAt);
        Assert.Equal(1, waves);

        Assert.Throws<ArgumentOutOfRangeException>(() => panel.Advance(bad));
        Assert.Equal(SecurityPanelPhase.Alarming, panel.Phase);

        Assert.True(panel.OnFailedBreach(15, (_, _) => waves++));
        Assert.Equal(1, waves);
        Assert.True(panel.Advance(25));
        Assert.Equal(SecurityPanelPhase.Idle, panel.Phase);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void ProbeAlarms_Advance_rejects_non_finite_world_time(double bad)
    {
        ProbeAlarms alarms = (ProbeAlarms)RuntimeHelpers.GetUninitializedObject(typeof(ProbeAlarms));
        Assert.Throws<ArgumentOutOfRangeException>(() => alarms.Advance(bad));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void BeaconDrops_Advance_and_Release_reject_non_finite_world_time(double bad)
    {
        BeaconDrops drops = (BeaconDrops)RuntimeHelpers.GetUninitializedObject(typeof(BeaconDrops));
        Assert.Throws<ArgumentOutOfRangeException>(() => drops.Advance(bad));
        Assert.Throws<ArgumentOutOfRangeException>(() => drops.Release(drop: 0, player: 1, bad));
    }
}
