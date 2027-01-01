using Ares.Common.GameData;
using Ares.Raid.World.Enemies;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Vector3 = System.Numerics.Vector3;

namespace Ares.Raid.Tests.World;

/// <summary>The homing missiles of the Matriarch.</summary>
public sealed class MatriarchMissileTests
{
    private const double Tick = 1.0 / 30;

    [Theory]
    [InlineData(3000)]
    [InlineData(9000)]
    [InlineData(18000)]
    public void Three_missiles_climb_and_come_down_on_its_target(double away)
    {
        WalkerYard yard = Yard();
        yard.Player(away);
        yard.Fight();
        List<double> shots = Shots(yard, 3, 15);
        Assert.InRange(shots[1] - shots[0], 0.75 - Tick, 0.75 + (3 * Tick));
        Assert.InRange(shots[2] - shots[1], 0.75 - Tick, 0.75 + (3 * Tick));
        WorldMissile last = yard.Arcs.Missiles[^1];
        double highest = double.MinValue;
        yard.Until(() =>
        {
            highest = Math.Max(highest, last.Location.Z);
            return last.EndedAt is not null;
        }, 10);

        Assert.InRange(highest - last.Muzzle.Z, 200, 4000);
        Assert.InRange(Level(yard.Players[0].Location, last.Location), 0, 200);
        Assert.Equal(3, yard.Arcs.Missiles.Count);
        Assert.Equal(3, yard.Blasts.Count);
        Assert.All(yard.Blasts, blast => Assert.Equal(ArcDamageType.Explosive, Assert.Single(blast.Player.Hit.Damage).Type));
    }

    [Fact]
    public void Each_missile_leaves_from_another_socket_on_its_head()
    {
        WalkerYard yard = Yard();
        yard.Player(9000);
        yard.Fight();
        _ = Shots(yard, 3, 15);
        Vector3D[] places = [.. yard.Arcs.Missiles.Select(missile => missile.Muzzle)];
        Assert.All(places, place => Assert.InRange(place.Z - yard.Pose.Location.Z, 500, 1000));
        Assert.True(Level(places[0], places[1]) > 100 && Level(places[1], places[2]) > 100);
        Assert.All(yard.Arcs.Missiles, missile => Assert.True(missile.InitialVelocity.Z > 0));
        double speed = yard.Arcs.Missiles[0].InitialVelocity.Length();
        Assert.Equal(TestGameData.Arc(Arcs.Matriarch).Profile.Shooting!.Missiles!.Speed, speed, 0.5);
    }

    [Fact]
    public void With_four_targets_it_fires_six()
    {
        // All near enough to be noticed from where it stands.
        WalkerYard yard = Yard();
        yard.Player(6500);
        foreach ((ulong target, double aside) in (ReadOnlySpan<(ulong, double)>)[(11, -2500), (12, 2500), (13, 4000)])
        {
            yard.Players.Add(yard.Players[0] with { Target = target, Location = yard.Players[0].Location with { Y = yard.Players[0].Location.Y + aside } });
        }

        yard.Fight();

        // It may not have noticed all of them yet when it starts for the first time.
        yard.Until(() => yard.States().Contains(MatriarchMissiles.States.Crowded!.Shot), 40);
        yard.Run(8);
        Assert.Equal(6, yard.States().Count(state => state == MatriarchMissiles.States.Crowded!.Shot));
    }

    [Fact]
    public void Under_a_roof_it_fires_none()
    {
        WalkerYard yard = Yard((WalkerYard.Place with { Z = WalkerYard.FloorHeight + 4000 }, new Vector3(15000, 15000, 50)));
        yard.Player(9000);
        yard.Fight();
        yard.Run(15);
        Assert.Equal(ArcAiState.Combat, yard.Arcs.Perception(yard.Arc).Alertness);
        Assert.Empty(yard.Arcs.Missiles);
    }

    [Fact]
    public void A_roof_over_its_target_keeps_the_missiles_off_them()
    {
        // A slab on the way down, with room for the explosion to end before the player.
        WalkerYard yard = Yard((WalkerYard.Place with { X = WalkerYard.Place.X + 7000, Z = WalkerYard.FloorHeight + 700 }, new Vector3(1500, 3000, 20)),
            (WalkerYard.Place with { X = WalkerYard.Place.X + 5500, Z = WalkerYard.FloorHeight + 360 }, new Vector3(20, 3000, 360)));

        // It aims at them while they stand in the open, and then they go under the roof.
        yard.Player(5000);
        yard.Fight();
        yard.Until(() => yard.States().Count > 0, 10);
        yard.Players[0] = yard.Players[0] with { Location = yard.Players[0].Location with { X = WalkerYard.Place.X + 7000 } };
        _ = Shots(yard, 3, 15);
        yard.Until(() => yard.Arcs.Missiles.All(missile => missile.EndedAt is not null), 35);
        Assert.Contains(yard.Arcs.Missiles, missile => missile.Exploded);
        Assert.Empty(yard.Blasts);
    }

    [Fact]
    public void Stunned_it_starts_none()
    {
        WalkerYard yard = Yard();
        yard.Player(9000);
        Assert.True(yard.Arcs.Stun(yard.Arc, yard.Now + 12, 1));
        yard.Fight();
        yard.Run(11.9);
        Assert.Empty(yard.Arcs.Missiles);
        _ = Shots(yard, 1, 15);
    }

    [Fact]
    public void Dead_it_fires_no_more_but_the_missile_in_the_air_still_lands()
    {
        WalkerYard yard = Yard();
        yard.Player(9000);
        yard.Fight();
        _ = Shots(yard, 1, 15);
        WorldMissile missile = Assert.Single(yard.Arcs.Missiles);
        Assert.True(yard.Arcs.Kill(yard.Arc));
        yard.Until(() => missile.EndedAt is not null, 10);
        Assert.Single(yard.Blasts);
        yard.Run(5);
        Assert.Equal(1, yard.States().Count(state => state == MatriarchMissiles.States.Shot));
    }

    [Fact]
    public void Shot_a_missile_explodes_where_it_is_and_hurts_no_one_far_away()
    {
        WalkerYard yard = Yard();
        yard.Player(9000);
        yard.Fight();
        _ = Shots(yard, 1, 15);
        WorldMissile missile = Assert.Single(yard.Arcs.Missiles);
        yard.Run(0.2);
        Assert.Null(missile.EndedAt);
        Assert.Null(yard.Arcs.ShootableMissile(missile.Guid + 1));
        Vector3D there = missile.Location;
        yard.Arcs.ShootableMissile(missile.Guid)!.Shoot();
        yard.Run(Tick);
        Assert.True(missile.Exploded);
        Assert.InRange(Level(there, missile.Location), 0, 1);
        Assert.Null(yard.Arcs.ShootableMissile(missile.Guid));
        Assert.Empty(yard.Blasts);
    }

    [Fact]
    public void Without_its_launch_in_the_content_it_has_a_weapon_it_does_not_fire()
    {
        // A weapon that needs no game data of its own.
        ArcWeapon rockets = TestGameData.Arc(Arcs.Rocketeer).Weapon!;
        ArcWeapon missiles = rockets with
        {
            StateMachineClass = MatriarchMissiles.StateMachineClass,
            Missile = rockets.Missile! with { Homing = ArcHomingFlightTests.Homing },
        };
        ArcBuild shipped = TestGameData.Arc(Arcs.Matriarch).Armed(Arcs.Matriarch, [missiles]);
        Assert.Equal(missiles, shipped.Weapon);
        Assert.Null(shipped.UnknownWeapon);

        ArcBuild without = Unlaunched(shipped).Armed(Arcs.Matriarch, [missiles]);
        Assert.Null(without.Weapon);
        Assert.Equal(missiles, without.UnknownWeapon);
    }

    [Fact]
    public void Without_its_launch_in_the_content_it_starts_no_salvo_and_still_stomps()
    {
        WalkerYard yard = Yard(static build => Unlaunched(build).Armed(Arcs.Matriarch, build.Weapon is { } weapon ? [weapon] : []));
        yard.Player(1700, 400);
        yard.Fight();
        yard.Run(30);
        IReadOnlyList<CapabilityStatePath> states = yard.States();
        Assert.Contains(Arcs.Matriarch.Stomp!.States.WindUp, states);
        Assert.DoesNotContain(MatriarchMissiles.States.Windup, states);
        Assert.Empty(yard.Arcs.Missiles);
    }

    [Fact]
    public void Game_data_without_its_missiles_is_told_from_one_that_has_them()
    {
        _ = Yard();
        Assert.False(TestGameData.Arc(Arcs.Matriarch).LacksAttacks);
        Assert.True(TestGameData.Arc(Arcs.Matriarch).Armed(Arcs.Matriarch, []).LacksAttacks);
    }

    [Fact]
    public void It_starts_no_stomp_during_a_salvo_and_no_salvo_during_a_stomp()
    {
        // In reach of its right front foot and far enough for its missiles.
        WalkerYard yard = Yard(static build => build);
        yard.Player(1700, 400);
        yard.Fight();
        yard.Run(60);
        CapabilityStatePath[] starts = [Arcs.Matriarch.Stomp!.States.WindUp, MatriarchMissiles.States.Windup];

        // The next may begin while the one before only cools down.
        CapabilityStatePath[] ends = [Arcs.Matriarch.Stomp.States.Idle, Arcs.Matriarch.Stomp.States.WindDown, MatriarchMissiles.States.Idle, MatriarchMissiles.States.Cooldown];

        // Her dome goes up meanwhile whatever else she does.
        AbilityStates dome = Arcs.Matriarch.Shield!.States;
        CapabilityStatePath[] states = [.. yard.States().Where(state => state.Levels[0] != dome.WindUp.Levels[0])];
        Assert.All(starts, start => Assert.Contains(start, states));
        for (int index = 1; index < states.Length; index++)
        {
            Assert.True(!starts.Contains(states[index]) || ends.Contains(states[index - 1]), $"{states[index]} came after {states[index - 1]}");
        }
    }

    // Raid clock of each of the first missiles it fires.
    private static List<double> Shots(WalkerYard yard, int count, double seconds)
    {
        List<double> shots = [];
        yard.Until(() =>
        {
            shots.AddRange(Enumerable.Repeat(yard.Now, yard.Arcs.Missiles.Count - shots.Count));
            return shots.Count >= count;
        }, seconds);
        return shots;
    }

    // A build whose content does not say how its missiles leave.
    private static ArcBuild Unlaunched(ArcBuild build) =>
        build with { Profile = build.Profile with { Shooting = build.Profile.Shooting is { } shooting ? shooting with { Missiles = null } : null } };

    private static double Level(Vector3D from, Vector3D to) => double.Hypot(to.X - from.X, to.Y - from.Y);

    private static WalkerYard Yard(params (Vector3D At, Vector3 Half)[] walls) =>
        Yard(static build => WalkerYard.OnlyUses(build with { Profile = build.Profile with { Stomp = null } }, MatriarchMissiles.CapabilityId), walls);

    // GiantStompTests has its stomp, MatriarchCallTests its calls.
    private static WalkerYard Yard(Func<ArcBuild, ArcBuild> change, params (Vector3D At, Vector3 Half)[] walls)
    {
        WalkerYard yard = new(Arcs.Matriarch, shutIn: false, build => WalkerYard.CallsNoOne(change(build)), walls);
        Assert.SkipUnless(TestGameData.Data.ArcWeapons.ByClass.TryGetValue(Arcs.Matriarch.Class.Class, out ArcWeaponSet? set) && set.Weapons.Any(static weapon => weapon.Missile?.Homing is not null),
            "The game data was extracted before it had the Matriarch's missiles");
        yard.Run(1);
        return yard;
    }
}
