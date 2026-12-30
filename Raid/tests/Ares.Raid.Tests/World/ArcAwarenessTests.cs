using System.Collections.Frozen;
using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Sight;
using Ares.Structs.Core;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

/// <summary>
/// A Wasp's awareness with the shipped profile, driven by scripted player tracks: it hovers 5 m above the ground at the
/// origin facing +X and looks every 0.1 s. Timings are compared with what official Wasps show.
/// </summary>
public sealed partial class ArcAwarenessTests
{
    private const ulong Player = 7;
    private const ulong Other = 9;
    private const double Sprint = 650;
    private const double Run = 450;
    private const double Walk = 250;
    private const double Look = 0.1;

    private static readonly ArcPose s_wasp = new(new Vector3D(0, 0, 500), default, 0, 0, true);

    private static ArcAwarenessProfile Profile => ArcAiStates.Wasp;

    [Theory]
    [InlineData(Sprint, LocoMode.Sprinting, 1.5, 2.6)]
    [InlineData(Run, LocoMode.Running, 1.5, 3.2)]
    public void A_player_coming_at_it_in_front_turns_it_yellow_then_red_within_the_official_times(double speed, LocoMode locomotion, double earliest, double latest)
    {
        // From 20 m straight toward it (sprinting from 19 m to 10 m): official Wasps turn alert after 0.3 to
        // 1.4 s and reach full awareness after 1.5 to 2.6 s. Running takes a little longer.
        ArcAwareness wasp = new(Profile);
        (double? alert, double? combat) = Watch(wasp, time => Moving(new Vector3D(2000 - (speed * time), 0, 0), new Vector3D(-speed, 0, 0), locomotion), 5);
        TestContext.Current.TestOutputHelper?.WriteLine(FormattableString.Invariant($"{locomotion}: alert {alert:F1} s, combat {combat:F1} s"));
        Assert.InRange(alert!.Value, 0.3, 1.4);
        Assert.InRange(combat!.Value, earliest, latest);
        Assert.Equal((Player, ArcAiState.FullAwareness), (wasp.Target, wasp.Awareness));
    }

    [Theory]
    [InlineData(Sprint, LocoMode.Sprinting, false, 1.2, 2.0)]
    [InlineData(Walk, LocoMode.Walking, false, 3.0, 4.5)]
    [InlineData(0, LocoMode.Still, false, 5.5, 6.5)]
    [InlineData(0, LocoMode.Still, true, 9.5, 11)]
    public void Inside_its_drawn_sight_cone_it_identifies_a_sprinter_fast_and_a_crouched_player_slowly(double speed, LocoMode locomotion, bool crouched, double earliest, double latest)
    {
        // Fill at 14 m in front (inside the 15.29 m cone clients draw): sprint about 1.7 s, walk about 4 s, standing about
        // 6 s, crouched about 10 s.
        ArcAwareness wasp = new(Profile);
        (_, double? combat) = Watch(wasp, _ => Moving(new Vector3D(1400, 0, 0), new Vector3D(0, speed, 0), locomotion) with { Crouched = crouched }, 15);
        TestContext.Current.TestOutputHelper?.WriteLine(FormattableString.Invariant($"{locomotion}{(crouched ? " crouched" : "")}: combat {combat:F1} s"));
        Assert.InRange(combat!.Value, earliest, latest);
    }

    [Theory]
    [InlineData(2000, Sprint, LocoMode.Sprinting, 0.5, 1.0, 2.5, 3.5)]
    [InlineData(2000, 0, LocoMode.Still, 2.0, 3.0, 11.0, 13.0)]
    [InlineData(3000, Sprint, LocoMode.Sprinting, 1.5, 2.5, 9.0, 11.5)]
    [InlineData(3000, 0, LocoMode.Still, 7, 9, null, null)]
    public void Past_its_drawn_sight_cone_it_notices_slower_and_slower(double distance, double speed, LocoMode locomotion, double alertFrom, double alertTo, double? combatFrom,
        double? combatTo)
    {
        // At 20 m (half the gain) and 30 m (a sixth), in front, crossing or standing; 30 s at most.
        ArcAwareness wasp = new(Profile);
        (double? alert, double? combat) = Watch(wasp, _ => Moving(new Vector3D(distance, 0, 0), new Vector3D(0, speed, 0), locomotion), 30);
        TestContext.Current.TestOutputHelper?.WriteLine(FormattableString.Invariant($"{distance / 100} m {locomotion}: alert {alert:F1} s, combat {combat:F1} s"));
        Assert.InRange(alert!.Value, alertFrom, alertTo);
        if (combatFrom is null)
        {
            Assert.Null(combat);
        }
        else
        {
            Assert.InRange(combat!.Value, combatFrom.Value, combatTo!.Value);
        }
    }

    [Fact]
    public void Off_to_the_side_far_away_or_behind_it_notices_slowly_or_not_at_all()
    {
        // 50 degrees off its heading at 14 m: a tenth of the gain, so still idle after 10 s and short of combat after 30 s.
        ArcAwareness side = new(Profile);
        Vector3D aside = new(1400 * Math.Cos(50 * Math.PI / 180), 1400 * Math.Sin(50 * Math.PI / 180), 0);
        (double? sideAlert, double? sideCombat) = Watch(side, _ => Still(aside), 30);
        Assert.InRange(sideAlert!.Value, 10, 15);
        Assert.Null(sideCombat);

        // 34 m in front, standing: still idle after 5 s.
        ArcAwareness far = new(Profile);
        Assert.Equal((null, null), Watch(far, _ => Still(new Vector3D(3400, 0, 0)), 5));
        Assert.InRange(far.Awareness, 25, 40);

        // 40 m in front sprinting across, or 10 m behind it standing: nothing at all, and no target.
        ArcAwareness beyond = new(Profile);
        Watch(beyond, time => Moving(new Vector3D(4000, Sprint * time, 0), new Vector3D(0, Sprint, 0), LocoMode.Sprinting), 10);
        ArcAwareness behind = new(Profile);
        Watch(behind, _ => Still(new Vector3D(-1000, 0, 0)), 20);
        Assert.Equal((0, 0UL, ArcAiState.Idle), (beyond.Awareness, beyond.Target, beyond.Alertness));
        Assert.Equal((0, 0UL, ArcAiState.Idle), (behind.Awareness, behind.Target, behind.Alertness));
    }

    [Fact]
    public void Steps_it_hears_make_it_look_and_turn_alert_but_never_bring_it_into_combat()
    {
        // Walking 10 m behind it: the first step makes the player its target and gives it the steps' source to look at,
        // close enough to fly to; the fourth step (a step every 0.5 s, 15 each) makes it alert; steps raise its awareness
        // only to the hearing cap.
        ArcAwareness wasp = new(Profile);
        wasp.Look(s_wasp, [Moving(new Vector3D(-1000, 0, 0), new Vector3D(0, Walk, 0), LocoMode.Walking)], null, 0);
        Assert.Equal((ArcAiState.Idle, Player, (int)Profile.Hearing.Bump), (wasp.Alertness, wasp.Target, wasp.Awareness));
        (double? alert, double? combat) = Watch(wasp, _ => Moving(new Vector3D(-1000, 0, 0), new Vector3D(0, Walk, 0), LocoMode.Walking), 30);
        Assert.Equal(1.5, alert!.Value, 1e-9);
        Assert.Null(combat);
        Assert.Equal(Player, wasp.Target);
        Assert.InRange(wasp.Awareness, Profile.Hearing.Bump, Profile.Hearing.MaxAwareness);
        ArcPerception heard = wasp.Perception;
        Assert.True(heard is { Investigate: true, TargetVisible: false, Stimulus: not null, LastKnownLocation: not null });

        // A heard player is not located live: no target location, the last known location is the latest step's source.
        Assert.True(heard is { TargetLocation: null, LastKnownLocation.X: -1000 });
        Assert.Equal(heard.Stimulus, heard.LastKnownLocation);

        // Landing from a jump 20 m away is heard; still in the air, nothing.
        ArcAwareness landing = new(Profile);
        landing.Look(s_wasp, [Still(new Vector3D(-2000, 0, 0)) with { Stance = CharacterStance.InAir }], null, 1);
        Assert.Equal(0UL, landing.Target);
        landing.Look(s_wasp, [Still(new Vector3D(-2000, 0, 0)) with { Landed = true }], null, 1.1);
        Assert.Equal((Player, new Vector3D(-2000, 0, 0)), (landing.Target, landing.Perception.Stimulus!.Value));
    }

    [Theory]
    [InlineData(Walk, LocoMode.Walking, true, 550, 700)]
    [InlineData(Walk, LocoMode.Walking, false, 1300, 1500)]
    [InlineData(Run, LocoMode.Running, false, 2000, 2200)]
    [InlineData(Sprint, LocoMode.Sprinting, false, 2850, 3000)]
    public void Steps_carry_a_short_way_behind_it(double speed, LocoMode locomotion, bool crouched, double heard, double unheard)
    {
        // Behind it, 5 m below: crouch-walking 8 m, walking 15 m, running 22 m, sprinting 30 m (from its body to the feet).
        ArcAwareness near = new(Profile);
        ArcAwareness away = new(Profile);
        Watch(near, _ => Moving(new Vector3D(-heard, 0, 0), new Vector3D(0, speed, 0), locomotion) with { Crouched = crouched }, 1);
        Watch(away, _ => Moving(new Vector3D(-unheard, 0, 0), new Vector3D(0, speed, 0), locomotion) with { Crouched = crouched }, 1);
        Assert.Equal((Player, 0UL), (near.Target, away.Target));
    }

    [Fact]
    public void A_wall_blocks_its_sight_but_not_its_hearing()
    {
        SightLines wall = new(Wall(), null);

        // Standing 15 m in front behind a wall: unseen.
        ArcAwareness hidden = new(Profile);
        Assert.Equal((null, null), Watch(hidden, _ => Still(new Vector3D(1500, 0, 0)), 20, wall));
        Assert.Equal(0, hidden.Awareness);
        Assert.False(hidden.Perception.TargetVisible);

        // Sprinting behind it: heard, so alert, but never in combat.
        ArcAwareness heard = new(Profile);
        (double? alert, double? combat) = Watch(heard, time => Moving(new Vector3D(1500, Sprint * time / 10, 0), new Vector3D(0, Sprint, 0), LocoMode.Sprinting), 20, wall);
        Assert.NotNull(alert);
        Assert.Null(combat);
        Assert.False(heard.Perception.TargetVisible);
    }

    [Fact]
    public void A_bush_hides_a_player_by_how_much_of_it_the_sight_line_crosses()
    {
        // Crouched still 14 m in front: about 2 s to alert in the open; 120 cm of bush hides 60 %, 250 cm all of it.
        Vector3D feet = new(1400, 0, 0);
        Vector3D chest = feet with { Z = Profile.Sight.CrouchedHeight };
        (double? open, _) = Watch(new ArcAwareness(Profile), _ => Still(feet) with { Crouched = true }, 30);
        (double? edge, _) = Watch(new ArcAwareness(Profile), _ => Still(feet) with { Crouched = true }, 30, new SightLines(null, Bush(chest, 120)));
        ArcAwareness deep = new(Profile);
        Assert.Equal((null, null), Watch(deep, _ => Still(feet) with { Crouched = true }, 30, new SightLines(null, Bush(chest, 250))));
        Assert.InRange(open!.Value, 1.8, 2.4);
        Assert.InRange(edge!.Value / open.Value, 2.2, 2.8);
        Assert.Equal(0, deep.Awareness);
    }

    [Fact]
    public void Point_blank_in_its_cone_it_identifies_at_once_but_not_behind_it()
    {
        ArcAwareness front = new(Profile);
        Assert.Equal(Look, Watch(front, _ => Still(new Vector3D(300, 0, 0)), 1).Combat!.Value, 1e-9);

        ArcAwareness behind = new(Profile);
        Assert.Equal((null, null), Watch(behind, _ => Still(new Vector3D(-300, 0, 0)), 1));
    }

    [Fact]
    public void A_fresh_spawn_fades_in_and_a_downed_or_dead_player_is_never_perceived()
    {
        ArcAwareness spawn = new(Profile);
        Watch(spawn, _ => Still(new Vector3D(1500, 0, 0)) with { SpawnedAt = 0 }, 5);
        Assert.InRange(spawn.Awareness, 0, 5);

        // Crawling point blank in front of it, or lying dead there: neither seen nor heard.
        foreach (PlayerStateStatus status in (PlayerStateStatus[])[PlayerStateStatus.Dbno, PlayerStateStatus.Dead])
        {
            ArcAwareness wasp = new(Profile);
            Watch(wasp, _ => Moving(new Vector3D(300, 0, 0), new Vector3D(100, 0, 0), LocoMode.Walking) with { Stance = CharacterStance.Dbno, Status = status }, 10);
            Assert.Equal((ArcAiState.Idle, 0UL, 0), (wasp.Alertness, wasp.Target, wasp.Awareness));
        }
    }

    [Fact]
    public void A_hit_brings_it_into_combat_at_once_and_once_out_of_sight_it_calms_down_on_the_official_schedule()
    {
        // Shot from 30 m by a player hiding behind a wall: combat on the shooter at once, looking where the shot came from.
        ArcAwareness wasp = new(Profile);
        SightLines wall = new(Wall(), null);
        Vector3D shooter = new(3000, 0, 0);
        wasp.Provoke(Player, shooter, s_wasp, 0);
        Assert.Equal((ArcAiState.Combat, ArcAiState.FullAwareness, Player), (wasp.Alertness, wasp.Awareness, wasp.Target));
        Assert.Equal(new ArcPerception(ArcAiState.Combat, Player, null, false, shooter, 0, shooter, true), wasp.Perception);

        // It holds combat 10 s after the hit, then drains (22 a second) as alert, idle once empty, the target dropped 1.5 s later.
        List<(double Time, int Alertness, ulong Target)> timeline = [];
        for (double time = Look; time <= 30; time += Look)
        {
            wasp.Look(s_wasp, [Still(shooter)], wall, time);
            timeline.Add((time, wasp.Alertness, wasp.Target));
        }

        double leftCombat = timeline.First(entry => entry.Alertness != ArcAiState.Combat).Time;
        double idle = timeline.First(entry => entry.Alertness == ArcAiState.Idle).Time;
        double dropped = timeline.First(entry => entry.Target == 0).Time;
        TestContext.Current.TestOutputHelper?.WriteLine(FormattableString.Invariant($"left combat {leftCombat:F1} s, idle {idle:F1} s, target dropped {dropped:F1} s"));
        Assert.InRange(leftCombat, 10, 10.3);
        Assert.InRange(idle, 10 + (255 / 25.0), 10 + (255 / 20.0) + 0.3);
        Assert.InRange(dropped - idle, 1, 2);
        Assert.True(timeline.Where(entry => entry.Time > leftCombat && entry.Time < idle).All(entry => entry.Alertness == ArcAiState.Alert));
        Assert.Equal(ArcPerception.None, wasp.Perception);

        // A shot from 100 m is too far to fly to.
        ArcAwareness far = new(Profile);
        far.Provoke(Player, new Vector3D(10000, 0, 0), s_wasp, 0);
        Assert.False(far.Perception.Investigate);
    }

    [Fact]
    public void Running_away_behind_cover_it_keeps_the_last_known_location_and_calms_down()
    {
        // Sprinting at it from 25 m until identified, then gone behind a wall 30 m off and keeping still.
        ArcAwareness wasp = new(Profile);
        SightLines lines = new(Wall(), null);
        double time = Look;
        for (; wasp.Alertness != ArcAiState.Combat; time += Look)
        {
            wasp.Look(s_wasp, [Moving(new Vector3D(2500 - (Sprint * time), 0, 0), new Vector3D(-Sprint, 0, 0), LocoMode.Sprinting)], null, time);
        }

        double seen = time - Look;
        Vector3D last = wasp.Perception.LastKnownLocation!.Value;
        Assert.True(wasp.Perception is { TargetVisible: true, TargetLocation: not null });
        double? calm = null;
        for (; calm is null && time < seen + 30; time += Look)
        {
            wasp.Look(s_wasp, [Still(new Vector3D(3000, 0, 0))], lines, time);
            Assert.Equal(last, wasp.Perception.LastKnownLocation);
            Assert.Null(wasp.Perception.TargetLocation);
            calm = wasp.Alertness == ArcAiState.Idle ? time - seen : null;
        }

        Assert.InRange(calm!.Value, 10 + (255 / 25.0), 10 + (255 / 20.0) + 0.3);
    }

    [Fact]
    public void An_identified_player_comes_first_the_nearest_of_them_and_the_current_target_holds_its_place()
    {
        ArcAwareness wasp = new(Profile);
        SightLines lines = new(Wall(300), null);

        // Shot by one player from 30 m behind a narrow wall; another sprints in plain view 22 m off, 20 degrees aside, until
        // identified: 22 m is not near enough to take the place of the target 30 m off.
        wasp.Provoke(Player, new Vector3D(3000, 0, 0), s_wasp, 0);
        Vector3D aside = new(2200 * Math.Cos(20 * Math.PI / 180), 2200 * Math.Sin(20 * Math.PI / 180), 0);
        double time = Look;
        for (; time < 5; time += Look)
        {
            wasp.Look(s_wasp, [Still(new Vector3D(3000, 0, 0)), Moving(aside, new Vector3D(0, Sprint, 0), LocoMode.Sprinting) with { Target = Other }], lines, time);
        }

        Assert.Equal((Player, ArcAiState.Combat), (wasp.Target, wasp.Alertness));
        Assert.Equal(ArcAiState.FullAwareness, wasp.AwarenessOf(Other));

        // Once the other is identified point-blank in front, it is near enough: the target changes at the next pick.
        wasp.Look(s_wasp, [Still(new Vector3D(3000, 0, 0)), Still(new Vector3D(300, 0, 0)) with { Target = Other }], lines, time);
        Assert.Equal(Other, wasp.Target);
    }

    [Fact]
    public void An_alert_of_its_group_fills_its_awareness_toward_the_sender_s_and_an_old_one_is_ignored()
    {
        ArcAwareness sender = new(Profile);
        Vector3D shooter = new(3000, 0, 0);
        sender.Provoke(Player, shooter, s_wasp, 0);
        ArcGroupAlert alert = Assert.IsType<ArcGroupAlert>(sender.Share(0));
        Assert.Null(sender.Share(0.5));
        Assert.Equal(new ArcGroupAlert(Player, shooter, ArcAiState.FullAwareness, 0), alert);

        // The receiver turns alert at once and looks at the last known location; it fills at 80 a second to full, so it
        // joins the fight about 3 s later. The player stays out of its sight and earshot.
        ArcAwareness receiver = new(Profile);
        receiver.Receive(alert, s_wasp, 0.2);
        Assert.Equal((ArcAiState.Alert, Player), (receiver.Alertness, receiver.Target));
        Assert.Equal(shooter, receiver.Perception.LastKnownLocation);
        (_, double? combat) = Watch(receiver, _ => Still(new Vector3D(-1500, 0, 0)), 6, start: 0.2);
        Assert.InRange(combat!.Value, 2.9, 3.6);

        // An alert older than its maximum age is ignored.
        ArcAwareness late = new(Profile);
        late.Receive(alert, s_wasp, Profile.GroupShare.MaxAge + 0.1);
        Assert.Equal((ArcAiState.Idle, 0UL), (late.Alertness, late.Target));
    }

    [RealDataFact]
    public void On_the_dam_a_look_at_four_players_costs_well_under_a_millisecond_per_wasp()
    {
        // A Wasp 3 m above each Wasp spawner, four players standing 10 to 50 m around it in every direction, all in sight
        // range: every look traces a sight line to each player through the Dam's collision and bushes.
        MapData dam = TestGameData.Dam;
        CollisionWorld collision = new(RealMaps.Trees(dam.WorldName));
        SightLines lines = new(collision, new VisibilityBlockerIndex(dam.VisibilityBlockers, ShippedContent.Value.VisibilityBlockers(RealGameData.Data)));
        Random random = new(3);
        List<(ArcAwareness Wasp, ArcPose Pose, ArcSensedPlayer[] Players)> scenes = [.. TestGameData.Raid.ArcSpawners.Where(item => item.EnemyTypes.Contains(Arcs.Wasp.EnemyType)).Select(spawner =>
        {
            ArcPose pose = new(spawner.Location with { Z = spawner.Location.Z + 300 }, default, random.NextDouble() * 2 * Math.PI, 0, true);
            ArcSensedPlayer[] players = [.. Enumerable.Range(0, 4).Select(index =>
            {
                double angle = random.NextDouble() * 2 * Math.PI;
                double distance = 1000 + (random.NextDouble() * 4000);
                Vector3D feet = new(pose.Location.X + (distance * Math.Cos(angle)), pose.Location.Y + (distance * Math.Sin(angle)), pose.Location.Z);
                double ground = collision.GroundHeight(feet.X, feet.Y, feet.Z + 2000, 10000, PlacementFlags.BlocksPawn) ?? spawner.Location.Z;
                return Moving(feet with { Z = ground }, new Vector3D(Walk, 0, 0), LocoMode.Walking) with { Target = 100 + (ulong)index };
            })];
            return (new ArcAwareness(Profile), pose, players);
        })];

        Assert.NotEmpty(scenes);
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        const int Looks = 50;
        for (int look = 1; look <= Looks; look++)
        {
            foreach ((ArcAwareness wasp, ArcPose pose, ArcSensedPlayer[] players) in scenes)
            {
                wasp.Look(pose, players, lines, look * Look);
            }
        }

        double perLook = watch.Elapsed.TotalMilliseconds / (Looks * scenes.Count);
        TestContext.Current.TestOutputHelper?.WriteLine(FormattableString.Invariant($"{scenes.Count} wasps, {perLook:F3} ms per wasp look of 4 players"));
        Assert.True(perLook < 0.5, FormattableString.Invariant($"{perLook:F3} ms per wasp look"));
    }

    [Fact]
    public void Synthetic_wasp_look_over_four_surrounding_players_in_open_air_returns_finite_perception()
    {
        ArcAwareness wasp = new(Profile);
        ArcPose pose = new(new Vector3D(0, 0, 300), default, 0, 0, true);
        SightLines lines = new(new CollisionWorld(SyntheticMaps.Builder().Build()), null);
        ArcSensedPlayer[] players =
        [
            .. Enumerable.Range(0, 4).Select(index =>
            {
                double angle = index * Math.PI / 2;
                Vector3D feet = new(1500 * Math.Cos(angle), 1500 * Math.Sin(angle), 0);
                return Moving(feet, new Vector3D(Walk, 0, 0), LocoMode.Walking) with { Target = 100 + (ulong)index };
            }),
        ];

        wasp.Look(pose, players, lines, Look);

        Assert.True(wasp.Alertness >= ArcAiState.Idle);
        Assert.True(wasp.Perception.TargetVisible || wasp.Perception.Target == 0 || players.Any(player => player.Target == wasp.Perception.Target));
    }

    // Looks every 0.1 s for some seconds after a start, the player on its track from the start; when it first turned
    // alert and when it went into combat, in seconds after the start.
    private static (double? Alert, double? Combat) Watch(ArcAwareness wasp, Func<double, ArcSensedPlayer> track, double seconds, SightLines? lines = null, double start = 0)
    {
        double? alert = null;
        double? combat = null;
        for (int step = 1; step * Look <= seconds + 1e-9; step++)
        {
            double elapsed = step * Look;
            wasp.Look(s_wasp, [track(elapsed)], lines, start + elapsed);
            alert ??= wasp.Alertness >= ArcAiState.Alert ? elapsed : null;
            combat ??= wasp.Alertness == ArcAiState.Combat ? elapsed : null;
        }

        return (alert, combat);
    }

    private static ArcSensedPlayer Moving(Vector3D feet, Vector3D velocity, LocoMode locomotion) =>
        new(Player, feet, velocity, CharacterStance.Stand, false, locomotion, null);

    private static ArcSensedPlayer Still(Vector3D feet) => Moving(feet, default, LocoMode.Still);

    // A wall 10 m tall and 2 m thick across the +X axis 12 m out, reaching a half width either way, that blocks AI sight.
    private static CollisionWorld Wall(float halfWidth = 2000)
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Wall.SM_Wall", boxes: [SyntheticMaps.Box(new Vector3(100, halfWidth, 500))])), cell,
            SyntheticMaps.At(1200, 0, 500), CollisionChannelMask.Of(GameCollisionChannels.AiVisibility));
        return new CollisionWorld(builder.Build());
    }

    // One bush of a radius around a point.
    private static VisibilityBlockerIndex Bush(Vector3D centre, double radius)
    {
        const string Tag = GameNames.SocketTags.AiVisibilityBlocker + ".Sphere.Small";
        VisibilityBlockerRadii radii = new(radius, new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase).ToFrozenDictionary(StringComparer.OrdinalIgnoreCase));
        MapVisibilityBlockers blockers = new(GameBuild.GameDataBuildId, "Test_P", [Tag], [],
            [new VisibilityBlocker(0, MapVisibilityBlockers.BaseMap, new Vector3((float)centre.X, (float)centre.Y, (float)centre.Z), Vector3.One)]);
        return new VisibilityBlockerIndex(blockers, radii);
    }
}
