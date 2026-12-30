using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.Game.Players;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Physics;

namespace Ares.Raid.Tests.World;

/// <summary>A Pop on a floor among scripted players, through the raid's ARCs.</summary>
public sealed class PopTests
{
    private const double Step = 1.0 / 30;
    private const ulong Target = 0x5151;
    private const double FloorHeight = 500;

    private static readonly Vector3D s_pop = new(100000, 100000, FloorHeight + 200);
    private static readonly Vector3D s_feet = new(101500, 100000, FloorHeight);

    private static ArcExplosion Explosion => Assert.Single(TestGameData.Raid.Data.ArcExplosions.ByClass[Arcs.Pop.Class.Class].Explosions);

    [Fact]
    public void A_placed_pop_drops_to_the_floor()
    {
        Yard yard = new();
        yard.Run(2);

        ArcPose pose = yard.Pose(yard.Pop);
        Assert.InRange(pose.Location.Z, FloorHeight + 27.5, FloorHeight + 30.5);
        Assert.False(pose.Flying);
    }

    [Fact]
    public void One_that_falls_out_of_the_map_is_gone()
    {
        Yard yard = new();
        WorldArc beyond = yard.Arcs.Spawn(Arcs.Pop, s_pop with { X = s_pop.X + 30000 }, default)!;
        yard.Until(() => yard.Arcs.All[beyond.Index].Destroyed, 60);
        yard.Run(1);

        Assert.False(yard.Arcs.All[yard.Pop.Index].Destroyed);
        Assert.Empty(yard.Blasts);
    }

    [Fact]
    public void Idle_it_roams_near_its_home()
    {
        Yard yard = new();
        double farthest = 0;
        yard.Until(() =>
        {
            farthest = Math.Max(farthest, ArcRoutes.Distance(yard.Pose(yard.Pop).Location, s_pop));
            return false;
        }, 60, required: false);

        Assert.InRange(farthest, 200, 2200);
        Assert.Empty(yard.Blasts);
    }

    [Fact]
    public void It_chases_its_target_leaps_at_it_and_explodes_once()
    {
        Yard yard = new();
        yard.Player(s_feet);
        yard.Fight(yard.Pop);
        double fastest = 0;
        double highest = 0;
        double nearest = double.PositiveInfinity;
        double? leapt = null;
        yard.Until(() =>
        {
            ArcPose pose = yard.Pose(yard.Pop);
            if (pose.Location.X > s_pop.X + 1000)
            {
                // As high as clients are told.
                Vector3D shown = ArcGroundTransform.Read(yard.Arcs.State(yard.Pop)[Arcs.Pop.Blackboard.TransformSlot].Value).Location;
                highest = Math.Max(highest, shown.Z - FloorHeight - 28.5);
                leapt ??= pose.Velocity.Z > 50 ? yard.Now : null;
            }

            fastest = Math.Max(fastest, Speed(pose.Velocity));
            nearest = Math.Min(nearest, ArcRoutes.Distance(pose.Location with { Z = 0 }, s_feet with { Z = 0 }));
            return yard.Arcs.IsWreck(yard.Pop);
        }, 15);

        TurretStates states = PopSelfDestruct.States;
        Assert.InRange(fastest, 700, 1250);

        // It takes off within 2 m, bumps into the player and goes off a second after the leap.
        Assert.InRange(highest, 45, 65);
        Assert.InRange(nearest, 45, 75);
        Assert.InRange(yard.Now - leapt!.Value, 0.95, 1.1);
        string told = Assert.Single(yard.Arcs.DamageEvents, entry => entry.Name == ArcSelfDestruct.LeapEventName).Entry;
        Assert.Contains("leapt at its target", told, StringComparison.Ordinal);
        Assert.Contains("ran into a player", told, StringComparison.Ordinal);
        Assert.Equal([states.Windup, states.Ready, states.Shot, states.Wait, states.PatternEnd], yard.States().Select(state => state.State));
        Assert.InRange(yard.Now - yard.States().First().Time, 0.65, 0.8);
        ArcBlastLanding blast = Assert.Single(yard.Blasts);
        Assert.Equal((yard.Pop.Index, Target), (blast.Arc.Index, blast.Player.Target));
        Assert.InRange(blast.Player.Hit.Damage.Sum(part => part.Amount), 48, 60);

        ArcExplosions exploded = ArcExplosions.Read(yard.Arcs.State(yard.Pop)[PopArc.ExplosionsSlot].Value);
        Assert.Equal(PopArc.FramePartId, Assert.Single(exploded.Explosions).AffectedPartId);
        yard.Run(10);
        Assert.Single(yard.Blasts);
    }

    [Fact]
    public void A_player_who_steps_aside_in_time_is_missed_by_the_leap_and_it_explodes_where_it_lands()
    {
        Yard yard = new();
        yard.Player(s_feet);
        yard.Fight(yard.Pop);
        yard.Until(() => yard.Pose(yard.Pop) is { Velocity.Z: > 50 } pose && pose.Location.X > s_pop.X + 1000, 15);
        Vector3D from = yard.Pose(yard.Pop).Location;
        yard.Players.Clear();
        yard.Player(s_feet with { Y = s_feet.Y + 600 });
        yard.Until(() => yard.Arcs.IsWreck(yard.Pop), 3);

        Vector3D at = yard.Pose(yard.Pop).Location;
        Assert.InRange(at.X - from.X, 330, 460);
        Assert.InRange(at.Y - from.Y, -20, 20);
        Assert.InRange(at.Z, FloorHeight + 27.5, FloorHeight + 35);
        Assert.Empty(yard.Blasts);
    }

    [Fact]
    public void Its_leap_carries_it_on_after_a_player_who_runs_away()
    {
        // Leaping at the runner's own speed it lands as close behind as it took off, then rolls out rather than stopping dead.
        Yard yard = new();
        Vector3D running = new(450, 0, 0);
        yard.Player(s_feet, running, LocoMode.Sprinting);
        yard.Fight(yard.Pop);
        Vector3D? leapt = null;
        yard.Until(() =>
        {
            yard.Players.Clear();
            yard.Player(s_feet with { X = s_feet.X + (450 * yard.Now) }, running, LocoMode.Sprinting);
            ArcPose pose = yard.Pose(yard.Pop);
            leapt ??= pose.Location.X > s_pop.X + 1000 && pose.Velocity.Z > 50 ? pose.Location : null;
            return yard.Arcs.IsWreck(yard.Pop);
        }, 15);

        Assert.InRange(yard.Pose(yard.Pop).Location.X - leapt!.Value.X, 295, 400);
    }

    [Fact]
    public void Out_of_sight_it_hurries_to_where_it_last_saw_the_player_and_their_steps_do_not_set_it_off_there()
    {
        // The player gets behind a wall and keeps sprinting there, within its hearing.
        Yard yard = new((new Vector3D(s_feet.X + 1000, s_pop.Y, FloorHeight), new Vector3(20, 10000, 1000)));
        yard.Player(s_feet);
        yard.Fight(yard.Pop);
        yard.Run(1.5);
        double before = yard.Pose(yard.Pop).Location.X;
        yard.Players.Clear();
        yard.Player(s_feet with { X = s_feet.X + 1300 }, new Vector3D(0, 600, 0), LocoMode.Sprinting);
        double fastest = 0;
        double nearest = double.PositiveInfinity;
        yard.Until(() =>
        {
            ArcPose pose = yard.Pose(yard.Pop);
            fastest = Math.Max(fastest, Speed(pose.Velocity));
            nearest = Math.Min(nearest, ArcRoutes.Distance(pose.Location with { Z = 0 }, s_feet with { Z = 0 }));
            return yard.Arcs.IsWreck(yard.Pop);
        }, 20, required: false);

        ArcPerception perception = yard.Arcs.Perception(yard.Pop);
        Assert.True(before < s_feet.X - 700);
        Assert.False(perception.TargetVisible);
        Assert.True(perception.LastStimulusTime > perception.LastKnownTime + 3);
        Assert.InRange(fastest, 600, 1250);
        Assert.InRange(nearest, 0, 150);
        Assert.False(yard.Arcs.IsWreck(yard.Pop));
        Assert.Empty(yard.States());
    }

    [Fact]
    public void Destroyed_before_it_explodes_it_does_not_go_off()
    {
        Yard yard = new();
        yard.Player(s_feet);
        yard.Fight(yard.Pop);
        yard.Until(() => yard.States().Any(), 15);
        Assert.True(yard.Arcs.Kill(yard.Pop));
        yard.Run(5);

        Assert.True(yard.Arcs.IsWreck(yard.Pop));
        Assert.True(yard.Arcs.WreckAtRest(yard.Pop));
        Assert.Empty(yard.Blasts);
        Assert.Empty(ArcExplosions.Read(yard.Arcs.State(yard.Pop)[PopArc.ExplosionsSlot].Value).Explosions);
        Assert.Contains(yard.Arcs.DamageEvents, entry => entry.Entry.Contains("cause Operator", StringComparison.Ordinal));
    }

    [Fact]
    public void A_player_who_gets_out_of_its_sight_and_hearing_is_lost_and_it_does_not_explode()
    {
        // The player gets behind a wall while it is still on its way, and keeps quiet there.
        Yard yard = new((new Vector3D(s_feet.X + 1500, s_pop.Y, FloorHeight), new Vector3(20, 10000, 1000)));
        Vector3D seen = s_feet with { X = s_feet.X + 1000 };
        yard.Player(seen);
        yard.Until(() => yard.Arcs.Perception(yard.Pop).Alertness == ArcAiState.Combat, 20);
        Assert.InRange(seen.X - yard.Pose(yard.Pop).Location.X, 700, 3000);
        yard.Players.Clear();
        yard.Player(s_feet with { X = s_feet.X + 1800 });
        yard.Until(() => yard.Arcs.Perception(yard.Pop) is { Alertness: ArcAiState.Idle, Target: 0 }, 90);

        Assert.False(yard.Arcs.IsWreck(yard.Pop));
        Assert.Empty(yard.States());
        Assert.Empty(yard.Blasts);
    }

    [Fact]
    public void One_that_rolls_into_another_knocks_it_away_and_neither_goes_off()
    {
        Yard yard = new();
        WorldArc other = yard.Arcs.Spawn(Arcs.Pop, s_pop with { X = s_pop.X + 150 }, default)!;
        yard.Run(1);
        double before = yard.Pose(other).Location.X;
        Assert.True(yard.Arcs.ApplyBulletHit(yard.Pop, yard.Pose(yard.Pop).Location, new Vector3D(1, 0, 0), ForceMagnitude.Medium));
        double closest = double.MaxValue;
        double fastest = 0;
        yard.Until(() =>
        {
            closest = Math.Min(closest, yard.Apart(yard.Pop, other));
            fastest = Math.Max(fastest, yard.Pose(other).Velocity.X);
            return false;
        }, 2, required: false);

        Assert.InRange(closest, (2 * ArcRollingProfile.Default.Contact.Radius) - 1, 200);
        Assert.True(fastest > 100);
        Assert.True(yard.Pose(other).Location.X > before + 40);
        Assert.Empty(yard.States());
        Assert.False(yard.Arcs.IsWreck(yard.Pop) || yard.Arcs.IsWreck(other));
    }

    [Fact]
    public void Several_after_one_player_stay_apart_and_still_get_there()
    {
        // Through a gap in a wall that is too narrow for two of them.
        const double Gap = 60;
        const double Wide = 2000;
        Yard yard = new((new Vector3D(s_feet.X - 600, s_pop.Y - Gap - Wide, FloorHeight), new Vector3(20, (float)Wide, 100)),
            (new Vector3D(s_feet.X - 600, s_pop.Y + Gap + Wide, FloorHeight), new Vector3(20, (float)Wide, 100)));
        WorldArc other = yard.Arcs.Spawn(Arcs.Pop, s_pop with { Y = s_pop.Y + 90 }, default)!;
        yard.Player(s_feet);
        yard.Fight(yard.Pop);
        yard.Fight(other);
        double closest = double.MaxValue;
        yard.Until(() =>
        {
            closest = Math.Min(closest, yard.Apart(yard.Pop, other));
            return yard.Blasts.Count > 0;
        }, 15);

        Assert.InRange(closest, (2 * ArcRollingProfile.Default.Contact.Radius) - 1, 200);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void It_pushes_a_flying_arc_in_its_way_and_a_wreck_too(bool wreck)
    {
        Yard yard = new();
        ArcMovementProfile wasp = TestGameData.Arc(Arcs.Wasp).Profile.Flight!;
        yard.Run(1);
        // Low enough to touch, and close enough that it has no time to give way.
        Vector3D at = yard.Pose(yard.Pop).Location;
        double reach = ArcRollingProfile.Default.Contact.Radius + wasp.Contact.Radius;
        WorldArc other = yard.Arcs.Spawn(Arcs.Wasp, at with { X = at.X + reach + 40, Z = FloorHeight + wasp.BodyRadius + 20 }, default)!;
        if (wreck)
        {
            ArcMeetings.Kill(yard.Arcs, other);
            yard.Run(3);
        }

        double before = yard.Pose(other).Location.X;
        double closest = double.MaxValue;
        Assert.True(yard.Arcs.ApplyBulletHit(yard.Pop, yard.Pose(yard.Pop).Location, new Vector3D(1, 0, 0), ForceMagnitude.Heavy));
        yard.Until(() =>
        {
            closest = Math.Min(closest, yard.Apart(yard.Pop, other));
            return false;
        }, 1, required: false);

        Assert.InRange(closest, reach - 1, reach + 20);
        Assert.True(yard.Pose(other).Location.X > before + 5);
    }

    [Fact]
    public void Its_explosion_destroys_a_pop_beside_it_without_setting_it_off()
    {
        Yard yard = new();
        yard.Player(s_feet);
        yard.Fight(yard.Pop);
        yard.Until(() => yard.States().Any(), 15);
        // Placed this late, it has no time to set itself off first.
        Vector3D beside = yard.Pose(yard.Pop).Location;
        WorldArc other = yard.Arcs.Spawn(Arcs.Pop, beside with { Y = beside.Y + 100 }, default)!;
        yard.Until(() => yard.Arcs.IsWreck(yard.Pop), 2);

        Assert.True(yard.Arcs.IsWreck(other));
        yard.Run(3);
        Assert.Equal(yard.Pop.Index, Assert.Single(yard.Blasts).Arc.Index);
    }

    [Fact]
    public void A_bullet_knocks_it_away()
    {
        Yard yard = new();
        yard.Run(2);
        Assert.True(yard.Arcs.ApplyBulletHit(yard.Pop, yard.Pose(yard.Pop).Location, new Vector3D(0, 1, 0), ForceMagnitude.Small));
        yard.Run(2 * Step);

        Assert.True(yard.Pose(yard.Pop).Velocity.Y > 50);
    }

    [Fact]
    public void What_clients_receive_shows_the_rolling_ball_and_where_it_faces()
    {
        Yard yard = new();
        yard.Player(s_feet);
        yard.Fight(yard.Pop);
        yard.Until(() => Speed(yard.Pose(yard.Pop).Velocity) > 600, 10);
        IReadOnlyDictionary<int, PendulumSlot> state = yard.Arcs.State(yard.Pop);
        ArcPose pose = yard.Pose(yard.Pop);

        ArcGroundTransform transform = ArcGroundTransform.Read(state[Arcs.Pop.Blackboard.TransformSlot].Value);
        Assert.InRange(ArcRoutes.Distance(pose.Location, transform.Location), 0, 0.2);
        // Rolling along X, it spins about Y: forward over the top.
        Assert.InRange(transform.AngularVelocity.Y, pose.Velocity.X / 28.5 * 0.9, pose.Velocity.X / 28.5 * 1.1);
        ArcPartFacing facing = Assert.Single(ArcPartFacing.Read(state[Arcs.Pop.Blackboard.TurretAimSlot].Value));
        Assert.Equal(PopArc.CenterAxisPartId, facing.PartId);
        Assert.InRange(facing.Rotation.Yaw, -15, 15);
        ArcAnimations animations = ArcAnimations.Read(state[PopArc.AnimationsSlot].Value);
        Assert.Equal(ArcAnimationPlayMode.Forward, animations.Animations[PopArc.AlertedAnimation].PlayMode);
    }

    [Fact]
    public void The_shipped_pop_moves_as_its_default_profile_says()
    {
        ArcProfile pop = TestGameData.Arc(Arcs.Pop).Profile;
        ArcRollingProfile shipped = (ArcRollingProfile)pop.Movement!;
        ArcRollingProfile expected = ArcRollingProfile.Default;
        Assert.Equal(expected.HitMultipliers.OrderBy(pair => pair.Key), shipped.HitMultipliers.OrderBy(pair => pair.Key));
        Assert.Equal(expected.SlopeFactors, shipped.SlopeFactors);
        Assert.Equal(expected, shipped with { HitMultipliers = expected.HitMultipliers, SlopeFactors = expected.SlopeFactors });
        Assert.Equal(ArcSelfDestructProfile.Default, pop.SelfDestruct);
        Assert.Equal(300, Explosion.Area.Radius);
    }

    [Fact]
    public void Its_explosion_hurts_the_player_it_reaches()
    {
        ScriptedPlayer session = new();
        session.Possess();
        session.Settle(30, 100);
        WorldArc pop = session.Raid.Arcs.Spawn(Arcs.Pop, s_pop, default)!;
        double before = session.Member.Vitals.Health + session.Member.Vitals.Shield.Health;
        PlayerHit hit = ArcExplosionRules.PlayerHit(Explosion, 1)!;

        Assert.NotNull(session.Raid.ApplyArcBlast(new ArcBlastLanding(pop, s_pop, new ArcBlastPlayerHit(session.Player.AiTarget, 1, hit, new Vector3D(1, 0, 0)))));
        Assert.True(session.Member.Vitals.Health + session.Member.Vitals.Shield.Health < before);
        Assert.Null(session.Raid.ApplyArcBlast(new ArcBlastLanding(pop, default, new ArcBlastPlayerHit(0xdead, 1, hit, default))));
    }

    [RealDataFact]
    public void On_a_hillside_of_the_dam_it_leaps_as_high_from_every_side()
    {
        RaidGameData game = TestGameData.Raid;
        CollisionWorld world = new(RealMaps.Trees(game.Map.WorldName));
        PlacementFlags ground = CollisionChannelMask.Of(GameCollisionChannels.Minion);
        Vector3D feet = Floor(0, 0);
        for (int degrees = 0; degrees < 360; degrees += 30)
        {
            (double sin, double cos) = Math.SinCos(degrees * Math.PI / 180);
            Vector3D start = Floor(700 * cos, 700 * sin);
            List<ArcBlastLanding> blasts = [];
            ArcSensedPlayer player = new(Target, feet, default, CharacterStance.Stand, false, LocoMode.Still, null) { Status = PlayerStateStatus.Alive };
            WorldArcs arcs = new ArcYard { Game = game, Collision = world, Ways = game.GroundPaths(), Players = () => [player], BlastLanded = blasts.Add }.Build();
            WorldArc pop = arcs.Spawn(Arcs.Pop, start with { Z = start.Z + 40 }, default)!;
            Assert.True(arcs.ForceAlertness(pop, new ArcForcedAlertness(ArcAiState.Combat, Target)));
            double highest = 0;
            for (int frame = 0; frame < 20 / Step && !arcs.IsWreck(pop); frame++)
            {
                arcs.Advance(frame * Step);
                Vector3D at = arcs.Pose(pop).Location;
                if (ArcRoutes.Distance(at, feet) >= 200)
                {
                    continue;
                }

                CollisionHit? below = world.SweepSphere(at, at with { Z = at.Z - 300 }, 28, GameCollisionChannels.Minion, CollisionComplexity.Simple);
                highest = Math.Max(highest, below?.Distance ?? 0);
            }

            string told = Assert.Single(arcs.DamageEvents, entry => entry.Name == ArcSelfDestruct.LeapEventName).Entry;
            TestContext.Current.TestOutputHelper?.WriteLine($"{degrees}: {highest:0} cm, {told}");
            Assert.Contains("ran into a player", told, StringComparison.Ordinal);
            Assert.InRange(highest, 40, 85);
            Assert.Single(blasts);
        }

        return;

        Vector3D Floor(double x, double y)
        {
            Vector3D above = new(486707 + x, 603994 + y, -36700);
            return above with { Z = world.Raycast(above, -Vector3.UnitZ, 900, ground)!.Value.Point.Z };
        }
    }

    [RealDataFact]
    public void A_raid_on_the_dam_spawns_them_and_they_chase_players_down()
    {
        RaidGameData game = TestGameData.Raid;
        CollisionWorld world = new(RealMaps.Trees(game.Map.WorldName));
        List<ArcSensedPlayer> players = [];
        List<ArcBlastLanding> blasts = [];
        WorldArcs arcs = new ArcYard { Game = game, Collision = world, Ways = game.GroundPaths(), Players = () => players, BlastLanded = blasts.Add }.Build();
        ArcPopulation population = new(game.ArcPopulation, ArcPopulationRaid.Standard, 1, arcs, world, (_, _) => false);
        ArcSpawner[] spawners = [.. game.ArcSpawners.Where(spawner => spawner.EnemyTypes.Contains(Arcs.Pop.EnemyType))];
        (int frame, int chased) = (0, 0);
        foreach (ArcSpawner spawner in spawners.TakeWhile(_ => chased < 3))
        {
            // Someone comes within reach of the spawner, but not too near.
            int before = arcs.All.Count;
            for (int end = frame + (int)(20 / Step); frame < end; frame++)
            {
                double now = frame * Step;
                population.Advance(now, 60, 1200, [new ArcSpawnObserver(spawner.Location with { X = spawner.Location.X + 6000 }, default)]);
                arcs.Advance(now);
            }

            WorldArc[] pops = [.. arcs.All.Skip(before).Where(arc => arc.Class == Arcs.Pop)];
            Assert.All(pops, pop => Assert.False(pop.Destroyed));
            if (pops.Length == 0)
            {
                continue;
            }

            // Then stands on the ground some way from the first of them.
            WorldArc hunter = pops[0];
            Vector3D from = arcs.Pose(hunter).Location;
            GroundNavigation ways = new(game.GroundMeshes[GroundAgents.ExtraSmall]);
            Vector3D[] near = [.. new Vector3D[] { new(1500, 0, 0), new(0, 1500, 0), new(-1500, 0, 0), new(0, -1500, 0) }
                .Select(offset => ways.Nearest(new Vector3D(from.X + offset.X, from.Y + offset.Y, from.Z), 300)).OfType<Vector3D>()
                .Where(place => ways.Find(from, place) is [.., var last] && ArcRoutes.Distance(last, place) < 50)];
            if (near.Length == 0)
            {
                continue;
            }

            Vector3D feet = near[0];

            players.Add(new ArcSensedPlayer(Target, feet, default, CharacterStance.Stand, false, LocoMode.Still, null) { Status = PlayerStateStatus.Alive });
            Assert.True(arcs.ForceAlertness(hunter, new ArcForcedAlertness(ArcAiState.Combat, Target)));
            for (int end = frame + (int)(20 / Step); frame < end && !arcs.IsWreck(hunter); frame++)
            {
                arcs.Advance(frame * Step);
            }

            players.Clear();
            chased++;
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"{spawner.Label}: {pops.Length} spawned, player {ArcRoutes.Distance(feet, from) / 100:0.0} m away, exploded {arcs.IsWreck(hunter)}, "
                + $"{ArcRoutes.Distance(arcs.Pose(hunter).Location, feet) / 100:0.0} m from the player");
        }

        TestContext.Current.TestOutputHelper?.WriteLine($"{spawners.Length} spawners, {arcs.All.Count(arc => arc.Class == Arcs.Pop)} spawned, {chased} chases, {blasts.Count} hits");
        Assert.Equal(3, chased);
        Assert.Equal(chased, blasts.Select(blast => blast.Arc.Index).Distinct().Count());
    }

    [Fact]
    public void Shipped_pop_profile_has_self_destruct_and_valid_movement_bounds()
    {
        Ares.Common.Game.Enemies.ArcProfile profile = ShippedContent.Value.ArcProfiles[Arcs.Pop];
        Assert.NotNull(profile.Movement);
        Assert.NotNull(profile.SelfDestruct);
        Assert.True(profile.Movement!.Mass > 0);
        Assert.True(profile.Movement.IdleSpeed > 0);
    }

    private static double Speed(Vector3D velocity) => ArcRoutes.Distance(default, velocity);

    // A large floor with a Pop above it, the raid clock advanced a frame at a time.
    private sealed class Yard
    {
        private int _frame;

        public Yard(params (Vector3D At, Vector3 Half)[] walls)
        {
            Arcs = new ArcYard { Collision = Floor(walls), Players = () => Players, BlastLanded = Blasts.Add }.Build();
            Pop = Arcs.Spawn(Structs.Game.Enemies.Arcs.Pop, s_pop, default)!;
        }

        public WorldArcs Arcs { get; }

        public WorldArc Pop { get; }

        public List<ArcSensedPlayer> Players { get; } = [];

        public List<ArcBlastLanding> Blasts { get; } = [];

        public double Now => _frame * Step;

        public ArcPose Pose(WorldArc arc) => Arcs.Pose(arc);

        public double Apart(WorldArc one, WorldArc other) => ArcRoutes.Distance(Pose(one).Location, Pose(other).Location);

        public void Fight(WorldArc arc) => Assert.True(Arcs.ForceAlertness(arc, new ArcForcedAlertness(ArcAiState.Combat, Target)));

        public void Player(Vector3D feet, Vector3D velocity = default, LocoMode locomotion = LocoMode.Still) =>
            Players.Add(new ArcSensedPlayer(Target, feet, velocity, CharacterStance.Stand, false, locomotion, null) { Status = PlayerStateStatus.Alive });

        public IEnumerable<(double Time, CapabilityStatePath State)> States() => Arcs.FireLog(Pop).Since(0).OfType<ArcCapabilityStatesMessage>()
            .SelectMany(message => message.States.Select(state => (message.Time, state.State)));

        public void Run(double seconds) => Until(() => false, seconds, required: false);

        public void Until(Func<bool> done, double seconds, bool required = true)
        {
            for (int end = _frame + (int)Math.Round(seconds / Step); _frame < end;)
            {
                _frame++;
                Arcs.Advance(_frame * Step);
                if (done())
                {
                    return;
                }
            }

            Assert.False(required, $"not reached within {seconds} s");
        }

        // A floor, and on it walls that block sight.
        private static CollisionWorld Floor((Vector3D At, Vector3 Half)[] walls)
        {
            MapCollisionBuilder builder = SyntheticMaps.Builder();
            int cell = builder.AddCell("/Game/Cell", []);
            builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Floor.SM_Floor", boxes: [SyntheticMaps.Box(new Vector3(20000, 20000, 10))])), cell,
                SyntheticMaps.At((float)s_pop.X, (float)s_pop.Y, (float)FloorHeight - 10), CollisionChannelMask.Of(GameCollisionChannels.Minion));
            for (int index = 0; index < walls.Length; index++)
            {
                (Vector3D at, Vector3 half) = walls[index];
                builder.AddPlacement(builder.AddBody(SyntheticMaps.Body($"/Game/Test/SM_Wall{index}.SM_Wall{index}", boxes: [SyntheticMaps.Box(half)])), cell,
                    SyntheticMaps.At((float)at.X, (float)at.Y, (float)at.Z),
                    CollisionChannelMask.Of(GameCollisionChannels.Minion) | CollisionChannelMask.Of(GameCollisionChannels.AiVisibility));
            }

            return new CollisionWorld(builder.Build());
        }
    }
}
