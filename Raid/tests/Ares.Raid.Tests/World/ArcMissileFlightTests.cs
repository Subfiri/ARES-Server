using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

/// <summary>Focused unit tests for <see cref="ArcMissileFlight"/>.</summary>
public sealed class ArcMissileFlightTests
{
    private static readonly ArcTargetBody s_body = new(MiddleHeight: 90, Radius: 40, HalfHeight: 90);

    private static readonly ArcScatter s_scatter = new(
        MinSeconds: 1.0,
        MaxSeconds: 4.0,
        Distance: 500,
        Count: 5,
        MinSpeed: 300,
        MinDegrees: 10,
        MaxDegrees: 30,
        StartOffset: 20,
        Grenade: new ArcGrenade(
            ProjectileClass: "/Game/Test/BP_Grenade.BP_Grenade_C",
            HopSeconds: 1.0,
            ExplodeSeconds: 2.0,
            RandomSeconds: 0.25,
            Hop: new Vector3D(0, 0, 500),
            MinKeptSpeed: 0.2,
            MaxKeptSpeed: 0.8,
            RepelForce: 0,
            RepelDistance: 0));

    [Fact]
    public void Shot_missile_explodes_where_it_is_with_upward_normal()
    {
        ArcMissileFlight missile = new(StraightFlight(range: 10000));
        Assert.Null(missile.Advance(0.5, []));
        Vector3D before = missile.Location;

        missile.Shoot();
        MissileEnd end = Assert.NotNull(missile.Advance(0.6, []));

        Assert.Equal(MissileEnding.Exploded, end.Ending);
        Assert.Equal(0.6, end.Seconds);
        Assert.Equal(before, end.Point);
        Assert.Equal(new Vector3D(0, 0, 1), end.Normal);
    }

    [Fact]
    public void Missile_without_scatter_explodes_at_world_impact()
    {
        ArcBulletImpact impact = new(new Vector3D(500, 0, 100), new Vector3(-1, 0, 0), new Vector3(1, 0, 0), Seconds: 0.5);
        ArcMissileFlight missile = new(StraightFlight(range: 10000, impact: impact));

        MissileEnd end = Assert.NotNull(missile.Advance(1.0, []));

        Assert.Equal(MissileEnding.Exploded, end.Ending);
        Assert.Equal(impact.Seconds, end.Seconds);
        Assert.Equal(impact.Point, end.Point);
        Assert.Equal(new Vector3D(-1, 0, 0), end.Normal);
    }

    [Fact]
    public void Missile_without_scatter_is_gone_at_max_range_without_impact()
    {
        ArcMissileFlight missile = new(StraightFlight(range: 1000));

        MissileEnd end = Assert.NotNull(missile.Advance(2.0, []));

        Assert.Equal(MissileEnding.Gone, end.Ending);
        Assert.Equal(1.0, end.Seconds, 6);
        Assert.Equal(default, end.Normal);
    }

    [Fact]
    public void Scatter_shell_bursts_on_world_impact()
    {
        ArcBulletImpact impact = new(new Vector3D(500, 0, 100), new Vector3(0, 0, 1), new Vector3(1, 0, 0), Seconds: 0.5);
        ArcMissileFlight shell = new(StraightFlight(range: 10000, impact: impact), s_scatter, target: new Vector3D(2000, 0, 100));

        MissileEnd end = Assert.NotNull(shell.Advance(1.0, []));

        Assert.Equal(MissileEnding.Burst, end.Ending);
        Assert.Equal(impact.Seconds, end.Seconds);
        Assert.Equal(impact.Point, end.Point);
        Assert.Equal(new Vector3D(0, 0, 1), end.Normal);
    }

    [Fact]
    public void Scatter_shell_waits_until_MinSeconds_before_proximity_burst()
    {
        Vector3D target = new(800, 0, 100);
        ArcMissileFlight shell = new(StraightFlight(range: 10000), s_scatter, target);

        // At t=0.8s the shell is right at x=800 (distance 0), but still before MinSeconds (1.0s).
        Assert.Null(shell.Advance(0.8, []));

        // At t=1.0s it is at x=1000 (distance 200 <= 500) and past MinSeconds, so it bursts.
        MissileEnd end = Assert.NotNull(shell.Advance(1.0, []));
        Assert.Equal(MissileEnding.Burst, end.Ending);
        Assert.Equal(1.0, end.Seconds);
        Assert.Equal(default, end.Normal);
    }

    [Fact]
    public void Scatter_shell_bursts_at_MaxSeconds_even_when_far_from_target()
    {
        ArcMissileFlight shell = new(StraightFlight(range: 10000), s_scatter, target: new Vector3D(50000, 0, 100));

        Assert.Null(shell.Advance(3.9, []));
        MissileEnd end = Assert.NotNull(shell.Advance(4.0, []));

        Assert.Equal(MissileEnding.Burst, end.Ending);
        Assert.Equal(4.0, end.Seconds);
        Assert.Equal(default, end.Normal);
    }

    [Fact]
    public void Hitting_a_player_explodes_a_missile_and_bursts_a_scatter_shell()
    {
        ArcSensedPlayer[] players =
        [
            new(
                Target: 99,
                Location: new Vector3D(500, 0, 10),
                Velocity: default,
                Stance: CharacterStance.Stand,
                Crouched: false,
                Locomotion: LocoMode.Still,
                SpawnedAt: 0)
            {
                Status = PlayerStateStatus.Alive,
            },
        ];

        ArcMissileFlight missile = new(StraightFlight(range: 10000));
        MissileEnd missileEnd = Assert.NotNull(missile.Advance(2.0, players));
        Assert.Equal(MissileEnding.Exploded, missileEnd.Ending);

        ArcMissileFlight shell = new(StraightFlight(range: 10000), s_scatter, target: new Vector3D(50000, 0, 100));
        MissileEnd shellEnd = Assert.NotNull(shell.Advance(2.0, players));
        Assert.Equal(MissileEnding.Burst, shellEnd.Ending);
    }

    private static ArcBulletFlight StraightFlight(double range, ArcBulletImpact? impact = null) =>
        new(
            start: new Vector3D(0, 0, 100),
            velocity: new Vector3(1000, 0, 0),
            range: range,
            gravityScale: 0,
            impact: impact,
            body: s_body);
}
