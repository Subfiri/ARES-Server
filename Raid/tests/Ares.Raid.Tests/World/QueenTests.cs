using Ares.Common.Game.Players;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Vector3 = System.Numerics.Vector3;

namespace Ares.Raid.Tests.World;

/// <summary>What the Queen fires and lets out, on a floor among scripted players.</summary>
public sealed class QueenTests
{
    private const double Tick = 1.0 / 30;

    [Fact]
    public void It_lobs_three_grenades_and_then_waits()
    {
        WalkerYard yard = Raining();
        yard.Player(9000);
        yard.Fight();
        List<double> shots = Shots(yard, 4, 30);

        Assert.InRange(shots[1] - shots[0], 0.5 - Tick, 0.5 + Tick);
        Assert.InRange(shots[2] - shots[1], 0.5 - Tick, 0.5 + Tick);

        // Ten seconds of wind-down and two of wind-up. It chooses them again right away, as it has nothing better here.
        Assert.InRange(shots[3] - shots[2], 12, 13.5);
        Assert.Contains(QueenGrenades.States.Shot, yard.States());
        Assert.DoesNotContain(QueenGrenades.States.Crowded!.Shot, yard.States());
    }

    [Fact]
    public void Its_first_grenade_comes_down_on_its_target_and_none_near_itself()
    {
        WalkerYard yard = Raining();
        yard.Player(9000);
        yard.Fight();
        _ = Shots(yard, 3, 15);
        WorldMissile[] grenades = [.. yard.Arcs.Missiles];
        yard.Until(() => grenades.All(grenade => grenade.EndedAt is not null), 15);

        Assert.Equal(WalkerYard.Target, yard.Blasts[0].Player.Target);
        Assert.Equal(ArcDamageType.Explosive, Assert.Single(yard.Blasts[0].Player.Hit.Damage).Type);
        double[] off = [.. grenades.Select(grenade => Level(yard.Players[0].Location, grenade.Location))];

        // The second may land 15 meters off and the third 30.
        Assert.InRange(off[0], 0, 200);
        Assert.InRange(off[1], 0, 1700);
        Assert.InRange(off[2], 0, 3200);
        Assert.All(grenades, grenade => Assert.True(Level(yard.Pose.Location, grenade.Location) > 1000));
    }

    [Fact]
    public void Under_a_roof_its_grenade_comes_in_low()
    {
        WalkerYard yard = Raining((WalkerYard.Place with { X = WalkerYard.Place.X + 9000, Z = WalkerYard.FloorHeight + 600 }, new Vector3(400, 400, 10)));
        yard.Player(9000);
        yard.Fight();
        _ = Shots(yard, 1, 15);
        WorldMissile grenade = Assert.Single(yard.Arcs.Missiles);
        Assert.InRange(Angle(grenade), 29, 31);
        yard.Until(() => grenade.EndedAt is not null, 8);

        Assert.InRange(Level(yard.Players[0].Location, grenade.Location), 0, 200);
        Assert.InRange(grenade.Location.Z, WalkerYard.FloorHeight, WalkerYard.FloorHeight + 300);
    }

    [Fact]
    public void Over_a_wall_before_its_target_it_lobs_its_grenade_more_steeply()
    {
        // The flattest way ends at the wall, the next one passes over it.
        WalkerYard yard = Raining((WalkerYard.Place with { X = WalkerYard.Place.X + 8400, Z = WalkerYard.FloorHeight + 600 }, new Vector3(50, 3000, 600)));
        yard.Player(9000);
        yard.Fight();
        _ = Shots(yard, 1, 15);
        WorldMissile grenade = Assert.Single(yard.Arcs.Missiles);
        Assert.InRange(Angle(grenade), 69, 71);
        yard.Until(() => grenade.EndedAt is not null, 10);

        Assert.InRange(Level(yard.Players[0].Location, grenade.Location), 0, 200);
    }

    [Fact]
    public void A_wall_too_high_for_its_grenades_keeps_them_off_its_target()
    {
        WalkerYard yard = Raining((WalkerYard.Place with { X = WalkerYard.Place.X + 8400, Z = WalkerYard.FloorHeight + 4000 }, new Vector3(50, 6000, 4000)));
        yard.Player(9000);
        yard.Fight();
        _ = Shots(yard, 3, 15);
        WorldMissile[] grenades = [.. yard.Arcs.Missiles];
        yard.Until(() => grenades.All(grenade => grenade.EndedAt is not null), 15);

        Assert.Empty(yard.Blasts);
    }

    [Fact]
    public void Game_data_without_its_attacks_is_told_from_a_queen_that_has_them()
    {
        SkipWithout(new WalkerYard(Arcs.Queen, shutIn: false));
        Assert.False(TestGameData.Arc(Arcs.Queen).LacksAttacks);
        Assert.True(TestGameData.Arc(Arcs.Queen).Armed(Arcs.Queen, []).LacksAttacks);
    }

    [Fact]
    public void With_four_targets_it_lobs_six_grenades()
    {
        // All near enough to be noticed from where it stands.
        WalkerYard yard = Raining();
        yard.Player(6500);
        foreach ((ulong target, double aside) in (ReadOnlySpan<(ulong, double)>)[(11, -2500), (12, 2500), (13, 4000)])
        {
            yard.Players.Add(yard.Players[0] with { Target = target, Location = yard.Players[0].Location with { Y = yard.Players[0].Location.Y + aside } });
        }

        yard.Fight();

        // It may not have noticed all of them yet when it starts for the first time.
        yard.Until(() => yard.States().Contains(QueenGrenades.States.Crowded!.Shot), 30);
        double first = yard.Now;
        yard.Until(() => yard.States().Count(state => state == QueenGrenades.States.Crowded!.Shot) == 6, 5);
        Assert.InRange(yard.Now - first, 2.5 - Tick, 2.5 + (5 * Tick));
        yard.Run(5);
        Assert.Equal(6, yard.States().Count(state => state == QueenGrenades.States.Crowded!.Shot));
    }

    [Fact]
    public void Someone_right_beside_it_gets_a_shockwave_and_no_grenades()
    {
        WalkerYard yard = Waving();
        yard.Player(900);
        yard.Fight();
        yard.Until(() => yard.Blasts.Count == 1, 6);
        ArcBlastLanding wave = yard.Blasts[0];

        // It takes off shields only and stuns, and throws whoever it reaches.
        Assert.Equal(ElectrifiedEffects.GiantStun.EffectClass, wave.Effect);
        PlayerDamagePart damage = Assert.Single(wave.Player.Hit.Damage);
        Assert.Equal(ArcDamageType.ArmorOnly, damage.Type);
        Assert.InRange(damage.Amount, 180, 200);
        Assert.NotEqual(Push.None, wave.Player.Push);
        Assert.Empty(yard.Arcs.Missiles);

        // Another is worth nothing while it goes on sensing them.
        yard.Run(15);
        Assert.Single(yard.Blasts);
    }

    [Theory]
    [InlineData(9000)]
    [InlineData(900)]
    public void Stunned_it_starts_neither_attack_until_that_is_over(double ahead)
    {
        WalkerYard yard = Waving();
        yard.Player(ahead);
        Assert.True(yard.Arcs.Stun(yard.Arc, yard.Now + 10, 1));
        yard.Fight();
        yard.Run(9.9);

        Assert.Empty(yard.States());
        Assert.Empty(yard.Arcs.Missiles);
        Assert.Empty(yard.Blasts);

        yard.Until(() => yard.States().Count > 0, 5);
    }

    [Fact]
    public void Stunned_in_its_rain_it_lobs_no_more_and_the_grenade_in_the_air_still_comes_down()
    {
        WalkerYard yard = Raining();
        yard.Player(9000);
        yard.Fight();
        _ = Shots(yard, 1, 15);
        WorldMissile grenade = Assert.Single(yard.Arcs.Missiles);
        Assert.True(yard.Arcs.Stun(yard.Arc, yard.Now + 10, 1));
        yard.Until(() => grenade.EndedAt is not null, 8);

        Assert.InRange(Level(yard.Players[0].Location, grenade.Location), 0, 200);
        Assert.Equal(WalkerYard.Target, Assert.Single(yard.Blasts).Player.Target);
        Assert.Single(yard.States(), QueenGrenades.States.Shot);
    }

    [Fact]
    public void Stunned_while_it_winds_up_it_lets_out_no_shockwave()
    {
        WalkerYard yard = Waving();
        yard.Player(900);
        yard.Fight();
        yard.Until(() => yard.States().Contains(Arcs.Queen.Shockwaves[0].States.WindUp), 5);
        Assert.True(yard.Arcs.Stun(yard.Arc, yard.Now + 6, 1));
        yard.Run(5.9);

        Assert.Empty(yard.Blasts);
        Assert.Equal(Arcs.Queen.Shockwaves[0].States.Idle, yard.States()[^1]);
    }

    [Fact]
    public void Its_shockwave_does_not_pass_a_high_wall()
    {
        WalkerYard yard = new(Arcs.Queen, shutIn: false, NeverStomps, (WalkerYard.Place with { Y = WalkerYard.Place.Y + 2700 }, new Vector3(6000, 50, 4000)));
        SkipWithout(yard);
        yard.Player(1100);

        // One player behind the wall, and one as far away on the other side of it.
        yard.Players.Add(yard.Players[0] with { Target = 11, Location = yard.Players[0].Location with { Y = yard.Players[0].Location.Y + 3000 } });
        yard.Players.Add(yard.Players[0] with { Target = 12, Location = yard.Players[0].Location with { Y = yard.Players[0].Location.Y - 3000 } });
        yard.Fight();
        yard.Until(() => yard.Blasts.Count > 0, 6);

        ulong[] reached = [.. yard.Blasts.Select(blast => blast.Player.Target).Order()];
        Assert.Equal([12, WalkerYard.Target], reached);
    }

    [Fact]
    public void It_uses_one_attack_at_a_time()
    {
        WalkerYard yard = Waving();
        yard.Player(2000);
        yard.Fight();
        int before = 0;
        for (int second = 0; second < 60; second++)
        {
            yard.Run(1);

            // It walks up to its target, who goes back as far each time.
            yard.Players[0] = yard.Players[0] with { Location = yard.Players[0].Location with { X = yard.Pose.Location.X + 2000 } };

            // A shockwave is only worth it while it has not sensed someone for long, so they hide for a while.
            if (second != 30)
            {
                continue;
            }

            ArcSensedPlayer[] hidden = [.. yard.Players];
            yard.Players.Clear();
            yard.Run(5);
            yard.Players.AddRange(hidden);
        }

        bool[] waves = [.. yard.States().Select(state => state.Levels[0] == LetOut.Levels[0])];
        Assert.Contains(true, waves);
        Assert.Contains(false, waves);
        for (int index = 1; index < waves.Length; index++)
        {
            // Every change to the other attack comes after this one went idle, or from the grenades while they only cool down.
            if (waves[index] == waves[index - 1])
            {
                continue;
            }

            before++;
            CapabilityStatePath last = yard.States()[index - 1];
            Assert.True(last == Arcs.Queen.Shockwaves[0].States.Idle || last == QueenGrenades.States.Idle || last == QueenGrenades.States.Cooldown, $"{last} was the last of the attack before");
        }

        Assert.True(before >= 2);
    }

    [Fact]
    public void A_giants_stun_lasts_three_seconds_and_takes_the_shield()
    {
        ScriptedPlayer session = new();
        session.Possess();
        session.Settle(30, 100);
        Vector3D place = session.Member.Spawn.Location;
        WorldArc queen = session.Raid.Arcs.Spawn(Arcs.Queen, place with { X = place.X + 2000 }, default)!;
        (double health, double shield) = (session.Member.Vitals.Health, session.Member.Vitals.Shield.Health);
        ArcBlastLanding wave = new(queen, place, new ArcBlastPlayerHit(session.Player.AiTarget, 1, new PlayerHit([new PlayerDamagePart(ArcDamageType.ArmorOnly, 200)], null), new Vector3D(1, 0, 0)))
        {
            Effect = ElectrifiedEffects.GiantStun.EffectClass,
        };

        // Nothing reaches a raider in a pod, who could not get out of it stunned.
        PlayerElectrification shock = session.Member.Electrification;
        session.Member.Sheltered = true;
        Assert.Null(session.Raid.ApplyArcBlast(wave));
        Assert.False(double.IsFinite(shock.StunnedAt));
        session.Member.Sheltered = false;

        Assert.NotNull(session.Raid.ApplyArcBlast(wave));

        Assert.Equal((ElectrifiedEffects.GiantStun, 3.0), (shock.Stun, shock.ImmuneAt - shock.StunnedAt));
        Assert.Equal((health, Math.Max(0, shield - 200)), (session.Member.Vitals.Health, session.Member.Vitals.Shield.Health));

        // One who is stunned already takes nothing of another.
        Assert.Null(session.Raid.ApplyArcBlast(wave));
    }

    private static CapabilityStatePath LetOut => Arcs.Queen.Shockwaves[0].States.Active;

    // Raid clock of each of the next grenades it lobs.
    private static List<double> Shots(WalkerYard yard, int count, double seconds)
    {
        List<double> shots = [];
        yard.Until(
            () =>
            {
                int lobbed = yard.States().Count(state => state == QueenGrenades.States.Shot || state == QueenGrenades.States.Crowded!.Shot);
                shots.AddRange(Enumerable.Repeat(yard.Now, lobbed - shots.Count));
                return shots.Count >= count;
            },
            seconds);
        return shots;
    }

    private static double Level(Vector3D from, Vector3D to) => double.Hypot(to.X - from.X, to.Y - from.Y);

    // How steeply a grenade left, in degrees.
    private static double Angle(WorldMissile grenade) =>
        Math.Atan2(grenade.InitialVelocity.Z, double.Hypot(grenade.InitialVelocity.X, grenade.InitialVelocity.Y)) * 180 / Math.PI;

    private static WalkerYard Raining(params (Vector3D At, Vector3 Half)[] walls)
    {
        WalkerYard yard = new(Arcs.Queen, shutIn: false, NeverStomps, walls);
        SkipWithout(yard);
        yard.Run(1);
        return yard;
    }

    private static WalkerYard Waving() => Raining();

    // GiantStompTests has its stomp, which would come first at a player near its front feet, and QueenLaserTests its lasers.
    // It stays where it is: walking, its feet hurt who is near, and players at a distance soon are at another.
    private static ArcBuild NeverStomps(ArcBuild build) => WalkerYard.StaysThere(build with { Profile = build.Profile with { Stomp = null, Lasers = null } });

    private static void SkipWithout(WalkerYard yard)
    {
        string queen = yard.Arc.Class.Class.Class;
        Assert.SkipUnless(TestGameData.Data.ArcWeapons.ByClass.ContainsKey(queen) && TestGameData.Data.ArcExplosions.ByClass.ContainsKey(queen),
            "The game data was extracted before it had what the Queen fires");
        ArcBuild build = TestGameData.Arc(yard.Arc.Class);
        Assert.NotNull(build.Weapon);
        Assert.False(build.LacksAttacks);
    }
}
