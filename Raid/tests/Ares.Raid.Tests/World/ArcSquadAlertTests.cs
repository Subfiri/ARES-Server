using Ares.Raid.World.Enemies;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.Tests.World;

/// <summary>Tests for <see cref="ArcSquadAlert"/> radial propagation and anti-spam cooldown guards.</summary>
public sealed class ArcSquadAlertTests
{
    private static ArcGroupAlert SampleAlert(double at = 1.0) =>
        new(Target: 0x42, LastKnownLocation: new Vector3D(0, 0, 0), Awareness: 1.0, SensedAt: at);

    [Fact]
    public void PropagatesAcrossChainAndConvergesWithoutInfiniteLoop()
    {
        ArcSquadAlert coordinator = new(new ArcSquadAlertRules(Radius: 500, CooldownSeconds: 5.0, MaxHops: 10));
        // Fully connected triangle + distant outlier.
        ArcAlertUnit[] units =
        [
            new(0, new Vector3D(0, 0, 0), Alive: true),
            new(1, new Vector3D(300, 0, 0), Alive: true),
            new(2, new Vector3D(150, 260, 0), Alive: true),
            new(3, new Vector3D(700, 0, 0), Alive: true),
            new(4, new Vector3D(2000, 0, 0), Alive: true),
        ];

        List<ArcAlertEvent> events = [];
        int count = coordinator.Propagate(0, SampleAlert(), units, now: 10.0, events.Add);

        Assert.Equal(3, count);
        Assert.Equal(3, events.Count);
        Assert.Equal([1, 2, 3], events.Select(e => e.ReceiverIndex).OrderBy(i => i).ToArray());
        Assert.DoesNotContain(events, e => e.ReceiverIndex == 0);
        Assert.DoesNotContain(events, e => e.ReceiverIndex == 4);
        Assert.Equal(2, events.Single(e => e.ReceiverIndex == 3).Hop);
    }

    [Fact]
    public void CooldownBlocksImmediateRebroadcastAndAllowsAfterExpiry()
    {
        ArcSquadAlert coordinator = new(new ArcSquadAlertRules(Radius: 500, CooldownSeconds: 4.0));
        ArcAlertUnit[] units =
        [
            new(0, new Vector3D(0, 0, 0), Alive: true),
            new(1, new Vector3D(200, 0, 0), Alive: true),
        ];

        Assert.Equal(1, coordinator.Propagate(0, SampleAlert(10.0), units, now: 10.0));
        // Within cooldown: neither unit can trigger or receive again.
        Assert.Equal(0, coordinator.Propagate(0, SampleAlert(11.0), units, now: 11.0));
        Assert.Equal(0, coordinator.Propagate(1, SampleAlert(12.0), units, now: 12.0));
        Assert.True(coordinator.OnCooldown(0, 13.99));

        // After cooldown expires: propagation works again.
        Assert.False(coordinator.OnCooldown(0, 14.0));
        Assert.Equal(1, coordinator.Propagate(0, SampleAlert(14.0), units, now: 14.0));
    }

    [Fact]
    public void SkipsDeadUnitsAndRespectsMaxHops()
    {
        ArcSquadAlert coordinator = new(new ArcSquadAlertRules(Radius: 400, CooldownSeconds: 1.0, MaxHops: 1));
        ArcAlertUnit[] units =
        [
            new(0, new Vector3D(0, 0, 0), Alive: true),
            new(1, new Vector3D(300, 0, 0), Alive: false),
            new(2, new Vector3D(350, 0, 0), Alive: true),
            new(3, new Vector3D(700, 0, 0), Alive: true),
        ];

        List<ArcAlertEvent> events = [];
        int count = coordinator.Propagate(0, SampleAlert(), units, now: 5.0, events.Add);

        Assert.Equal(1, count);
        Assert.Equal(2, events[0].ReceiverIndex);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Ignores_non_finite_timestamps_and_unit_locations(double badValue)
    {
        ArcSquadAlert coordinator = new(new ArcSquadAlertRules(Radius: 500, CooldownSeconds: 4.0));
        ArcAlertUnit[] units =
        [
            new(0, new Vector3D(0, 0, 0), Alive: true),
            new(1, new Vector3D(badValue, 0, 0), Alive: true),
            new(2, new Vector3D(200, 0, 0), Alive: true),
        ];

        Assert.Equal(0, coordinator.Propagate(0, SampleAlert(), units, now: badValue));
        Assert.False(coordinator.OnCooldown(0, badValue));

        List<ArcAlertEvent> events = [];
        int count = coordinator.Propagate(0, SampleAlert(10.0), units, now: 10.0, events.Add);
        Assert.Equal(1, count);
        Assert.Equal(2, events[0].ReceiverIndex);
    }
}
