using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.Tests;

/// <summary>Tests for <see cref="SecurityPanelAlarm"/> reset timeout and ARC reinforcement trigger.</summary>
public sealed class SecurityPanelAlarmTests
{
    private static readonly SecurityPanelConfig s_config = new(AlarmDurationSeconds: 15.0, ReinforcementCooldownSeconds: 30.0);
    private static readonly Vector3D s_location = new(100, 200, 50);

    [Fact]
    public void Failed_breach_triggers_alarm_and_reinforcements_then_silences_on_timeout()
    {
        SecurityPanelAlarm panel = new(panelId: 1, s_location, s_config);
        List<(Vector3D Location, double Time)> calls = [];

        Assert.True(panel.OnFailedBreach(10.0, (loc, t) => calls.Add((loc, t))));
        Assert.True(panel.AlarmActive);
        Assert.Equal(SecurityPanelPhase.Alarming, panel.Phase);
        Assert.Equal(25.0, panel.ResetAt);
        Assert.Single(calls);
        Assert.Equal((s_location, 10.0), calls[0]);

        Assert.False(panel.Advance(24.9));
        Assert.True(panel.AlarmActive);

        Assert.True(panel.Advance(25.0));
        Assert.False(panel.AlarmActive);
        Assert.Equal(SecurityPanelPhase.Idle, panel.Phase);
        Assert.Null(panel.ResetAt);
    }

    [Fact]
    public void Reinforcement_cooldown_prevents_spam_while_extending_alarm_timer()
    {
        SecurityPanelAlarm panel = new(panelId: 2, s_location, s_config);
        int triggers = 0;

        panel.OnFailedBreach(0.0, (_, _) => triggers++);
        panel.OnFailedBreach(10.0, (_, _) => triggers++);

        Assert.Equal(1, triggers);
        Assert.Equal(25.0, panel.ResetAt);

        panel.OnFailedBreach(30.0, (_, _) => triggers++);
        Assert.Equal(2, triggers);
    }

    [Fact]
    public void Manual_reset_and_unlock_silence_active_alarm()
    {
        SecurityPanelAlarm panel = new(panelId: 3, s_location, s_config);
        panel.OnFailedBreach(5.0, static (_, _) => { });

        Assert.True(panel.Reset());
        Assert.False(panel.AlarmActive);
        Assert.Equal(SecurityPanelPhase.Idle, panel.Phase);

        panel.OnFailedBreach(40.0, static (_, _) => { });
        Assert.True(panel.AlarmActive);

        panel.Unlock();
        Assert.False(panel.AlarmActive);
        Assert.Equal(SecurityPanelPhase.Unlocked, panel.Phase);
        Assert.False(panel.OnFailedBreach(50.0, static (_, _) => { }));
    }

    [Theory]
    [InlineData(double.NaN, 10.0)]
    [InlineData(double.PositiveInfinity, 10.0)]
    [InlineData(double.NegativeInfinity, 10.0)]
    [InlineData(10.0, double.NaN)]
    [InlineData(10.0, double.PositiveInfinity)]
    [InlineData(10.0, double.NegativeInfinity)]
    public void Config_validate_rejects_non_finite_values(double duration, double cooldown)
    {
        SecurityPanelConfig config = new(duration, cooldown);
        Assert.Throws<ArgumentOutOfRangeException>(config.Validate);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_now_throws_without_mutating_state(double badNow)
    {
        SecurityPanelAlarm panel = new(panelId: 4, s_location, s_config);
        int triggers = 0;

        Assert.Throws<ArgumentOutOfRangeException>(() => panel.OnFailedBreach(badNow, (_, _) => triggers++));
        Assert.Equal(0, triggers);
        Assert.Equal(SecurityPanelPhase.Idle, panel.Phase);
        Assert.False(panel.AlarmActive);
        Assert.Null(panel.ResetAt);

        Assert.True(panel.OnFailedBreach(10.0, (_, _) => triggers++));
        Assert.Throws<ArgumentOutOfRangeException>(() => panel.Advance(badNow));
        Assert.True(panel.AlarmActive);
        Assert.Equal(25.0, panel.ResetAt);
    }
}
