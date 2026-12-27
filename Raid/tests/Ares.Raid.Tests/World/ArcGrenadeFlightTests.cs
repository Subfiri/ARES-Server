using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

public sealed class ArcGrenadeFlightTests
{
    private const double Step = 1.0 / 30;

    private static readonly ArcGrenade s_grenade = new(
        ProjectileClass: "BP_ArcGrenade",
        HopSeconds: 0.4,
        ExplodeSeconds: 0.8,
        RandomSeconds: 0.0,
        Hop: new Vector3D(0, 0, 350),
        MinKeptSpeed: 0.5,
        MaxKeptSpeed: 0.5,
        RepelForce: 0,
        RepelDistance: 0);

    private static readonly ArcGrenadeProfile s_profile = new(Radius: 15, Bounciness: 0.6, Friction: 0.1);

    [Fact]
    public void Grenade_that_never_touches_anything_is_gone_at_missile_lifetime()
    {
        ArcGrenadeFlight flight = new(s_grenade, s_profile, new Vector3D(0, 0, 500), new Vector3D(100, 0, 0), collision: null, new Random(1));

        Assert.Null(flight.Advance(ArcWeaponDefaults.MissileLifetime - 0.1, []));
        Assert.False(flight.Hopped);

        MissileEnd end = Assert.NotNull(flight.Advance(ArcWeaponDefaults.MissileLifetime, []));
        Assert.Equal(MissileEnding.Gone, end.Ending);
        Assert.Equal(ArcWeaponDefaults.MissileLifetime, end.Seconds);
        Assert.False(flight.Hopped);
    }

    [Fact]
    public void Grenade_passes_through_players_without_exploding_early()
    {
        ArcSensedPlayer player = new(1, new Vector3D(0, 0, 500), default, CharacterStance.Stand, false, LocoMode.Still, null)
        {
            Status = PlayerStateStatus.Alive,
        };
        ArcGrenadeFlight flight = new(s_grenade, s_profile, new Vector3D(0, 0, 550), new Vector3D(0, 0, -200), collision: null, new Random(1));

        MissileEnd? midFlight = flight.Advance(1.0, [player]);
        Assert.Null(midFlight);
        Assert.True(flight.Location.Z < player.Location.Z);
    }

    [Fact]
    public void Grenade_bounces_on_floor_hops_after_delay_and_explodes()
    {
        Vector3D start = WalkerYard.Place with { Z = WalkerYard.FloorHeight + 200 };
        ArcGrenadeFlight flight = new(s_grenade, s_profile, start, new Vector3D(200, 0, 0), WalkerYard.Floor(), new Random(42));

        MissileEnd? end = null;
        bool sawHop = false;
        for (int frame = 1; end is null && frame < 300; frame++)
        {
            end = flight.Advance(frame * Step, []);
            if (flight.Hopped)
            {
                sawHop = true;
            }
        }

        Assert.True(sawHop);
        MissileEnd exploded = Assert.NotNull(end);
        Assert.Equal(MissileEnding.Exploded, exploded.Ending);
        Assert.Equal(new Vector3D(0, 0, 1), exploded.Normal);
        Assert.InRange(exploded.Seconds, s_grenade.ExplodeSeconds, 3.0);
    }

    [Fact]
    public void First_touch_scales_velocity_between_min_and_max_kept_speed()
    {
        ArcGrenade scaled = s_grenade with { MinKeptSpeed = 0.25, MaxKeptSpeed = 0.25, HopSeconds = 5.0, ExplodeSeconds = 10.0 };
        ArcGrenade unscaled = s_grenade with { MinKeptSpeed = 1.0, MaxKeptSpeed = 1.0, HopSeconds = 5.0, ExplodeSeconds = 10.0 };
        Vector3D start = WalkerYard.Place with { Z = WalkerYard.FloorHeight + 100 };

        ArcGrenadeFlight slowFlight = new(scaled, s_profile, start, new Vector3D(600, 0, 0), WalkerYard.Floor(), new Random(7));
        ArcGrenadeFlight fastFlight = new(unscaled, s_profile, start, new Vector3D(600, 0, 0), WalkerYard.Floor(), new Random(7));

        slowFlight.Advance(1.0, []);
        fastFlight.Advance(1.0, []);

        Assert.True(slowFlight.Location.X < fastFlight.Location.X);
        Assert.True(Math.Abs(slowFlight.Velocity.X) < Math.Abs(fastFlight.Velocity.X));
    }

    [Fact]
    public void Random_delay_stays_within_random_seconds_bound()
    {
        ArcGrenade jittered = s_grenade with { HopSeconds = 0.2, ExplodeSeconds = 0.5, RandomSeconds = 0.6 };
        Vector3D start = WalkerYard.Place with { Z = WalkerYard.FloorHeight + 50 };
        ArcGrenadeFlight baseFlight = new(s_grenade with { HopSeconds = 0.2, ExplodeSeconds = 0.5, RandomSeconds = 0.0 }, s_profile, start, default, WalkerYard.Floor(), new Random(1));
        ArcGrenadeFlight jitterFlight = new(jittered, s_profile, start, default, WalkerYard.Floor(), new Random(1));

        MissileEnd baseEnd = RunToEnd(baseFlight);
        MissileEnd jitterEnd = RunToEnd(jitterFlight);

        Assert.Equal(MissileEnding.Exploded, baseEnd.Ending);
        Assert.Equal(MissileEnding.Exploded, jitterEnd.Ending);
        Assert.InRange(jitterEnd.Seconds - baseEnd.Seconds, 0.0, jittered.RandomSeconds + 1e-9);
    }

    private static MissileEnd RunToEnd(ArcGrenadeFlight flight)
    {
        MissileEnd? end = null;
        for (int frame = 1; end is null && frame < 300; frame++)
        {
            end = flight.Advance(frame * Step, []);
        }

        return Assert.NotNull(end);
    }
}
