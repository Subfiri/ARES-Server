using System.Globalization;
using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

/// <summary>ARCs that sleep while no player is near them, and what wakes them.</summary>
public sealed class ArcDormancyTests
{
    private const double Step = 0.1;
    private const ulong Player = 0x5151;

    private static readonly Vector3D s_arc = new(0, 0, 1000);
    private static readonly Vector3D s_far = new(-1e6, -1e6, 0);

    private Vector3D _player = s_far;

    [Fact]
    public void An_arc_no_player_is_near_sleeps_until_one_comes()
    {
        WorldArcs arcs = Raid();
        WorldArc wasp = arcs.Spawn(Arcs.Wasp, s_arc, default)!;
        double time = Run(arcs, 0, 1);
        Assert.True(arcs.Sleeps(wasp));
        Assert.Equal((ArcAiState.Dormant, 0, 0UL), (arcs.AiState(wasp).Alertness, arcs.AiState(wasp).Awareness, arcs.AiState(wasp).Target));
        Assert.Equal(ArcAiState.Idle, arcs.Perception(wasp).Alertness);
        Assert.Equal(ArcCombatRecord.NeverFought, arcs.CombatRecord(wasp));

        // Awake before the player's client has it.
        _player = s_arc with { X = Arcs.Wasp.NetCullDistance + 1000 };
        time = Run(arcs, time, 1);
        Assert.False(arcs.Sleeps(wasp));
        Assert.Equal(ArcAiState.Idle, arcs.AiState(wasp).Alertness);

        _player = s_far;
        Run(arcs, time, 1);
        Assert.True(arcs.Sleeps(wasp));
    }

    [Fact]
    public void One_on_its_route_stays_where_it_fell_asleep_and_flies_on_once_awake()
    {
        WorldArcs arcs = Raid();
        ArcSpawner spawner = TestGameData.Raid.ArcSpawners.First(item => item is { EnemyTable: "EGT_StaticWorld_WaspSingle", Routes.Count: 1 });
        WorldArc wasp = arcs.Spawn(Arcs.Wasp, spawner, TestGameData.Dam.SplinePaths, TestGameData.Arc(Arcs.Wasp).Profile.Flight!, null, 11)!;
        double time = Run(arcs, 0, 1);
        Vector3D asleep = arcs.Pose(wasp).Location;
        time = Run(arcs, time, 60);
        Assert.Equal(asleep, arcs.Pose(wasp).Location);

        _player = asleep;
        Run(arcs, time, 1);
        Assert.InRange(ArcRoutes.Distance(asleep, arcs.Pose(wasp).Location), 0.01, 3000);
    }

    [Fact]
    public void A_shot_wakes_it_at_once()
    {
        WorldArcs arcs = Raid();
        WorldArc wasp = arcs.Spawn(Arcs.Wasp, s_arc, default)!;
        double time = Run(arcs, 0, 1);
        Assert.True(arcs.Sleeps(wasp));
        arcs.Provoke(wasp, Player, s_arc with { X = 50000 }, time);
        arcs.Advance(time + Step);
        Assert.False(arcs.Sleeps(wasp));
        Assert.Equal(ArcAiState.Combat, arcs.AiState(wasp).Alertness);
    }

    [Theory]
    [InlineData(nameof(Arcs.Turret))]
    [InlineData(nameof(Arcs.Pop))]
    public void One_asleep_hears_a_gun_farther_away_than_clients_have_it(string name)
    {
        ArcClass type = Arcs.All.Single(item => item.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        WorldArcs arcs = Raid(collision: Floor());
        WorldArc arc = arcs.Spawn(type, s_arc with { Z = 100 }, default)!;
        _player = s_arc with { X = 18000 };
        double time = Until(arcs, 0, 60, () => arcs.Sleeps(arc));
        arcs.HearShot(Player, _player, 1, time);
        arcs.Advance(time + Step);
        Assert.False(arcs.Relevant(arc, _player));
        Assert.False(arcs.Sleeps(arc));
    }

    [Fact]
    public void One_an_operator_holds_stays_awake()
    {
        WorldArcs arcs = Raid();
        WorldArc wasp = arcs.Spawn(Arcs.Wasp, s_arc, default)!;
        arcs.ForceAlertness(wasp, new ArcForcedAlertness(ArcAiState.Idle, 0));
        Run(arcs, 0, 1);
        Assert.False(arcs.Sleeps(wasp));
        Assert.Equal(ArcAiState.Idle, arcs.AiState(wasp).Alertness);
    }

    [Fact]
    public void One_held_idle_in_its_sleep_is_logged_as_dormant_before()
    {
        WorldArcs arcs = Raid();
        WorldArc wasp = arcs.Spawn(Arcs.Wasp, s_arc, default)!;
        Run(arcs, 0, 1);
        Assert.True(arcs.Sleeps(wasp));
        arcs.ForceAlertness(wasp, new ArcForcedAlertness(ArcAiState.Idle, 0));
        ArcAlertnessChange change = arcs.AlertnessEvents[^1].Change;
        Assert.Equal(("dormant", "idle"), (ArcAlertnessChange.Name(change.From), ArcAlertnessChange.Name(change.To)));
    }

    [Fact]
    public void An_arc_with_a_distance_of_its_own_sleeps_in_sight()
    {
        WorldArcs arcs = Raid(profile => profile with { DormantDistance = 3000 });
        WorldArc wasp = arcs.Spawn(Arcs.Wasp, s_arc, default)!;
        _player = s_arc with { X = 3500 };
        double time = Run(arcs, 0, 1);
        Assert.True(arcs.Sleeps(wasp));
        _player = s_arc with { X = 2500 };
        Run(arcs, time, 1);
        Assert.False(arcs.Sleeps(wasp));
    }

    // Clients still have it in its sleep, so it must not freeze on the move there, nor jump when it wakes up.
    [Theory]
    [InlineData(nameof(Arcs.Comet), false)]
    [InlineData(nameof(Arcs.Comet), true)]
    [InlineData(nameof(Arcs.Tick), false)]
    [InlineData(nameof(Arcs.Tick), true)]
    [InlineData(nameof(Arcs.Shredder), false)]
    [InlineData(nameof(Arcs.Shredder), true)]
    public void One_on_the_ground_stops_before_it_sleeps_and_goes_on_from_there(string name, bool shot)
    {
        WorldArcs arcs = Raid(profile => profile with { DormantDistance = 8000 }, Floor());
        ArcClass type = Arcs.All.Single(item => item.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        WorldArc arc = arcs.Spawn(type, s_arc with { Z = 60 }, default)!;
        _player = s_arc with { X = 7000 };
        double time = Until(arcs, 0, 120, () => Speed(arcs.Pose(arc)) > 50);
        Assert.Equal(ArcAiState.Idle, arcs.Perception(arc).Alertness);

        _player = s_far;
        time = Until(arcs, time, 30, () => arcs.Sleeps(arc));
        ArcPose asleep = arcs.Pose(arc);
        Assert.InRange(Speed(asleep), 0, 1);
        time = Run(arcs, time, 60);
        Assert.True(arcs.Sleeps(arc));
        Assert.Equal(asleep, arcs.Pose(arc));

        if (shot)
        {
            arcs.Provoke(arc, Player, s_arc with { X = 50000 }, time);
        }
        else
        {
            _player = s_arc with { X = 7000 };
        }

        time = Until(arcs, time, 1, () => !arcs.Sleeps(arc));
        Run(arcs, time, Step);
        Assert.InRange(ArcRoutes.Distance(asleep.Location, arcs.Pose(arc).Location), 0, 50);
    }

    [Theory]
    [InlineData(nameof(Arcs.Queen), true)]
    [InlineData(nameof(Arcs.Queen), false)]
    [InlineData(nameof(Arcs.Matriarch), true)]
    [InlineData(nameof(Arcs.Matriarch), false)]
    public void A_giant_walks_on_wherever_the_players_are_and_sinks_on_fewer_legs(string name, bool near)
    {
        ArcClass type = Arcs.All.Single(item => item.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        Assert.SkipUnless(TestGameData.Raid.ArcBuilds[type].Walker is not null, "The game data was extracted before it had walkers");
        WorldArcs arcs = new ArcYard { Collision = Floor(), Dormancy = true, Players = () => [], PlayerLocations = () => [_player] }.Build();
        WorldArc giant = arcs.Spawn(type, s_arc with { Z = TestGameData.Raid.ArcBuilds[type].Profile.Movement!.GroundHeight!.Value }, default)!;
        _player = near ? s_arc with { X = 3000 } : s_far;
        double time = Until(arcs, 0, 60, () => Speed(arcs.Pose(giant)) > 100);
        double high = arcs.Pose(giant).Location.Z;

        foreach (int leg in type.Feet!.LowerLegs.Take(3))
        {
            Assert.NotNull(arcs.Break(giant, leg.ToString(CultureInfo.InvariantCulture)));
        }

        time = Run(arcs, time, 20);
        Assert.InRange(arcs.Pose(giant).Location.Z, 0, 0.93 * high);
        Until(arcs, time, 60, () => Speed(arcs.Pose(giant)) > 50);
        Assert.False(arcs.Sleeps(giant));
        Assert.Equal((ArcAiState.Idle, 0UL), (arcs.AiState(giant).Alertness, arcs.AiState(giant).Target));
    }

    [Theory]
    [InlineData(nameof(Arcs.Queen), 1000)]
    [InlineData(nameof(Arcs.Matriarch), 1000)]
    [InlineData(nameof(Arcs.Bastion), 600)]
    [InlineData(nameof(Arcs.Bombardier), 600)]
    [InlineData(nameof(Arcs.Bully), 600)]
    [InlineData(nameof(Arcs.Leaper), 600)]
    public void A_large_arc_is_seen_from_afar_and_awake_there(string name, int metres)
    {
        ArcClass type = Arcs.All.Single(item => item.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        ArcBuild build = TestGameData.Raid.ArcBuilds[type];
        Assert.SkipUnless(build.Walker is not null, "The game data was extracted before it had walkers");
        WorldArcs arcs = Raid(collision: Floor());
        WorldArc arc = arcs.Spawn(type, s_arc with { Z = build.Profile.Movement!.GroundHeight!.Value }, default)!;
        _player = s_arc with { X = (metres * 100) - 1000 };
        double time = Run(arcs, 0, 5);
        Assert.True(arcs.Relevant(arc, _player));
        Assert.False(arcs.Sleeps(arc));

        _player = s_arc with { X = (metres * 100) + 20000 };
        Assert.False(arcs.Relevant(arc, _player));
        if (build.Walker.Moves is null)
        {
            Until(arcs, time, 60, () => arcs.Sleeps(arc));
            return;
        }

        // A giant never does.
        Run(arcs, time, 60);
        Assert.False(arcs.Sleeps(arc));
    }

    [Theory]
    [InlineData(nameof(Arcs.Rocketeer), 600)]
    [InlineData(nameof(Arcs.Snitch), 600)]
    [InlineData(nameof(Arcs.Spotter), 600)]
    [InlineData(nameof(Arcs.Surveyor), 500)]
    [InlineData(nameof(Arcs.Wasp), 300)]
    [InlineData(nameof(Arcs.Comet), 200)]
    [InlineData(nameof(Arcs.Shredder), 200)]
    [InlineData(nameof(Arcs.Pop), 100)]
    [InlineData(nameof(Arcs.Fireball), 100)]
    [InlineData(nameof(Arcs.Turret), 100)]
    [InlineData(nameof(Arcs.Tick), 75)]
    public void A_client_has_an_arc_as_far_away_as_its_class_says(string name, int metres)
    {
        ArcClass type = Arcs.All.Single(item => item.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        WorldArcs arcs = Raid();
        WorldArc arc = arcs.Spawn(type, s_arc, default)!;
        Assert.True(arcs.Relevant(arc, s_arc with { X = (metres * 100) - 100 }));
        Assert.False(arcs.Relevant(arc, s_arc with { X = (metres * 100) + 100 }));
    }

    [Theory]
    [InlineData(nameof(Arcs.Queen), false)]
    [InlineData(nameof(Arcs.Queen), true)]
    [InlineData(nameof(Arcs.Matriarch), false)]
    [InlineData(nameof(Arcs.Matriarch), true)]
    public void A_giant_without_legs_lies_on_its_body_whoever_is_near(string name, bool alone)
    {
        ArcClass type = Arcs.All.Single(item => item.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        ArcBuild build = TestGameData.Raid.ArcBuilds[type];
        Assert.SkipUnless(build.Walker is not null, "The game data was extracted before it had walkers");
        double belly = ((ArcWalkingProfile)build.Profile.Movement!).Belly;
        WorldArcs arcs = Raid(collision: Floor());
        _player = alone ? s_far : s_arc with { X = 50000 };
        WorldArc giant = arcs.Spawn(type, s_arc with { Z = build.Profile.Movement!.GroundHeight!.Value }, default)!;
        double time = Run(arcs, 0, alone ? 30 : 1);

        foreach (int leg in type.Feet!.LowerLegs)
        {
            Assert.NotNull(arcs.Break(giant, leg.ToString(CultureInfo.InvariantCulture)));
        }

        if (build.Walker.Gait is { } gait)
        {
            // What is left of them may still hold it up, until that is gone too.
            time = Run(arcs, time, 10);
            Assert.InRange(arcs.Pose(giant).Location.Z, belly - 5, build.Profile.Movement!.GroundHeight!.Value + 100);
            foreach (int part in gait.Legs.Limbs.Select(static limb => limb.UpperPartId))
            {
                Assert.NotNull(arcs.Break(giant, part.ToString(CultureInfo.InvariantCulture)));
            }
        }

        time = Run(arcs, time, 10);
        Assert.InRange(arcs.Pose(giant).Location.Z, belly - 5, belly + 5);
        Assert.InRange(Speed(arcs.Pose(giant)), 0, 1);

        // It stays down.
        _player = s_arc with { X = 50000 };
        Run(arcs, time, 10);
        Assert.False(arcs.Sleeps(giant));
        Assert.InRange(arcs.Pose(giant).Location.Z, belly - 5, belly + 5);
    }

    [Fact]
    public void A_rocket_or_fire_reaches_a_sleeping_arc()
    {
        WorldArcs arcs = Raid(collision: Floor());
        WorldArc tick = arcs.Spawn(Arcs.Tick, s_arc with { Z = 60 }, default)!;
        WorldArc turret = arcs.Spawn(Arcs.Turret, s_arc with { X = 5000, Z = 60 }, default)!;
        double time = Until(arcs, 0, 30, () => arcs.Sleeps(tick) && arcs.Sleeps(turret));
        ArcHealth health = arcs.Health(turret)!;
        double whole = health.FrameHealth;
        Assert.True(arcs.Ignite(turret, health.Model.Parts[health.Model.FramePartId].Bone, BurningEffects.IncendiaryRounds, 7, time));
        time = Run(arcs, time, 1);
        Assert.InRange(health.FrameHealth, 0, whole - 0.1);

        ArcExplosion explosion = TestGameData.Raid.Data.ArcExplosions.ByClass[Arcs.Pop.Class.Class].Explosions[0];
        Assert.NotNull(arcs.Explode(explosion, arcs.Pose(tick).Location, new RoundShooter(1, 7, Player, s_far, false), time));
        arcs.Advance(time);
        Assert.False(arcs.Sleeps(tick));
        Assert.True(arcs.IsWreck(tick));
    }

    // Clients show a death only when its time is no older than a few seconds.
    [Theory]
    [InlineData(nameof(Arcs.Tick))]
    [InlineData(nameof(Arcs.Shredder))]
    [InlineData(nameof(Arcs.Comet))]
    public void One_killed_in_its_sleep_dies_at_the_time_of_the_kill(string name)
    {
        WorldArcs arcs = Raid(collision: Floor());
        ArcClass type = Arcs.All.Single(item => item.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        WorldArc arc = arcs.Spawn(type, s_arc with { Z = 60 }, default)!;
        double time = Until(arcs, 0, 60, () => arcs.Sleeps(arc));
        time = Run(arcs, time, 60);
        Assert.True(arcs.Sleeps(arc));

        ArcHealth health = arcs.Health(arc)!;
        int frame = health.Model.FramePartId;
        Assert.Equal(frame, arcs.Break(arc, frame.ToString(CultureInfo.InvariantCulture)));
        ArcDamageEntry death = Assert.Single(health.Table.Entries, entry => entry.AffectedPartId == frame);
        Assert.Equal(ArcDamageReason.Destroyed, death.Reason);
        Assert.InRange(death.ServerEventTime, time - (2 * Step), time);
        Assert.DoesNotContain(health.TableBeforeDeath.Entries, entry => entry.AffectedPartId == frame);
    }

    private static double Speed(ArcPose pose) => ArcRoutes.Distance(default, pose.Velocity);

    private static CollisionWorld Floor()
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int body = builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Floor.SM_Floor", boxes: [SyntheticMaps.Box(new Vector3(20000, 20000, 10))]));
        builder.AddPlacement(body, builder.AddCell("/Game/Cell", []), SyntheticMaps.At(0, 0, -10), CollisionChannelMask.Of(GameCollisionChannels.Minion));
        return new CollisionWorld(builder.Build());
    }

    // The raid's ARCs, with one player wherever the test puts them.
    private WorldArcs Raid(Func<ArcAwarenessProfile, ArcAwarenessProfile>? change = null, CollisionWorld? collision = null) => new ArcYard
    {
        Collision = collision,
        Change = change is null ? null : arc => arc with { Profile = arc.Profile with { Awareness = change(arc.Profile.Awareness) } },
        Dormancy = true,
        Players = () => [new ArcSensedPlayer(Player, _player, default, CharacterStance.Stand, false, LocoMode.Still, null)],
    }.Build();

    private static double Until(WorldArcs arcs, double time, double seconds, Func<bool> done)
    {
        for (double end = time + seconds; time < end; time += Step)
        {
            arcs.Advance(time);
            if (done())
            {
                return time + Step;
            }
        }

        throw new InvalidOperationException($"not reached within {seconds} s");
    }

    private static double Run(WorldArcs arcs, double time, double seconds)
    {
        double end = time + seconds;
        for (; time < end; time += Step)
        {
            arcs.Advance(time);
        }

        return time;
    }
}
