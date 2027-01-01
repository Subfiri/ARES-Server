using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.Game.Players;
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

namespace Ares.Raid.Tests.World;

/// <summary>A Comet on a floor among scripted players, through the raid's ARCs.</summary>
public sealed class CometTests
{
    private const double Step = 1.0 / 30;
    private const ulong Target = 0x5151;
    private const double FloorHeight = 500;

    private static readonly Vector3D s_place = new(100000, 100000, FloorHeight + 60);
    private static readonly Vector3D s_feet = new(101200, 100000, FloorHeight);

    [Fact]
    public void It_drops_to_the_floor_and_notices_a_player_near_it()
    {
        Yard yard = new();
        yard.Run(2);
        Assert.InRange(yard.Pose.Location.Z, FloorHeight + 50, FloorHeight + 56);

        yard.Player(yard.Pose.Location with { X = yard.Pose.Location.X + 400, Z = FloorHeight });
        yard.Until(() => yard.Arcs.Perception(yard.Arc).Alertness == ArcAiState.Combat, 10);
    }

    [Fact]
    public void In_combat_it_stops_winds_up_and_rams_its_target_once()
    {
        Yard yard = new();
        yard.Run(1);
        yard.Player(s_feet);
        yard.Fight();
        yard.Until(() => yard.States().Contains(CometAbilities.Ram.States.WindUp), 3);
        double wound = yard.Now;
        yard.Run(1);
        Assert.InRange(Speed(yard.Pose.Velocity), 0, 30);
        Assert.Empty(yard.Rams);

        yard.Until(() => yard.States().Contains(CometAbilities.Ram.States.Active), 2);
        Assert.InRange(yard.Now - wound, 1.5, 1.7);
        yard.Until(() => yard.Rams.Count > 0, 1.6);

        // It hits with its full reach, as hard as it is fast.
        ArcRamLanding ram = Assert.Single(yard.Rams);
        Assert.Equal((yard.Arc.Index, Target), (ram.Arc.Index, ram.Target));
        PlayerDamagePart damage = Assert.Single(ram.Hit.Damage);
        Assert.Equal(ArcDamageType.Blunt, damage.Type);
        Assert.InRange(damage.Amount, 30, 40);
        yard.Run(1);
        Assert.Single(yard.Rams);
        AbilityStates states = CometAbilities.Ram.States;
        Assert.Equal([states.WindUp, states.Ready, states.Active, states.Success, states.Ending, states.WindDown],
            yard.States().Where(state => state.Levels[0] == states.WindUp.Levels[0]));
        Assert.Contains(yard.Arcs.DamageEvents, entry => entry.Name == ArcRamming.EventName && entry.Entry.Contains("hitting 1 players", StringComparison.Ordinal));
    }

    [Fact]
    public void Its_insides_stay_upright_while_it_stands_and_winds_up_but_not_while_it_charges_or_lies_broken()
    {
        Yard yard = new();
        yard.Run(1);
        Assert.Equal(ArcStatuses.Stabilized, yard.Arcs.Statuses(yard.Arc, yard.Now));
        yard.Player(s_feet);
        yard.Fight();
        yard.Until(() => yard.States().Contains(CometAbilities.Ram.States.Ready), 5);
        Assert.Equal(ArcStatuses.Stabilized, yard.Arcs.Statuses(yard.Arc, yard.Now));
        yard.Until(() => yard.States().Contains(CometAbilities.Ram.States.Active), 1);
        yard.Run(0.2);
        Assert.Equal(ArcStatuses.None, yard.Arcs.Statuses(yard.Arc, yard.Now));
        Assert.True(yard.Arcs.Kill(yard.Arc));
        yard.Run(5);
        Assert.Equal(ArcStatuses.None, yard.Arcs.Statuses(yard.Arc, yard.Now));
    }

    [Fact]
    public void A_player_who_steps_aside_is_missed_by_the_charge()
    {
        Yard yard = new();
        yard.Run(1);
        yard.Player(s_feet);
        yard.Fight();
        yard.Until(() => yard.States().Contains(CometAbilities.Ram.States.Active), 5);
        yard.Players.Clear();
        yard.Player(s_feet with { Y = s_feet.Y + 700 });
        yard.Until(() => yard.States().Contains(CometAbilities.Ram.States.WindDown), 3);
        Assert.Empty(yard.Rams);
        Assert.InRange(yard.Pose.Location.Y, s_place.Y - 100, s_place.Y + 100);
    }

    [Fact]
    public void It_does_not_charge_when_something_is_in_its_way()
    {
        // Too low to hide the player, too high to roll over.
        Yard yard = new((new Vector3D(100600, 100000, FloorHeight), new Vector3(20, 400, 100)));
        yard.Run(1);
        yard.Player(s_feet);
        yard.Fight();
        yard.Run(2);
        Assert.DoesNotContain(CometAbilities.Ram.States.WindUp, yard.States());
    }

    [Fact]
    public void Beside_its_target_it_blows_itself_up()
    {
        Yard yard = new();
        yard.Run(1);
        yard.Player(s_feet with { X = s_place.X + 200 });
        yard.Fight();
        yard.Until(() => yard.States().Any(), 5);
        double started = yard.Now;
        yard.Until(() => yard.Arcs.IsWreck(yard.Arc), 5);

        // Wound up for a second, then half a second more, then its timer.
        Assert.InRange(yard.Now - started, 1.55, 1.75);
        TurretStates states = CometAbilities.SelfDestruct;
        Assert.Equal([states.Windup, states.Ready, states.Shot, states.Wait, states.PatternEnd], yard.States());
        ArcBlastLanding blast = Assert.Single(yard.Blasts);
        Assert.InRange(blast.Player.Hit.Damage.Sum(part => part.Amount), 55, 75);
        Assert.Equal(CometArc.CenterAxisPartId, Assert.Single(ArcExplosions.Read(yard.Arcs.State(yard.Arc)[CometArc.ExplosionsSlot].Value).Explosions).AffectedPartId);
        yard.Run(5);
        Assert.Single(yard.Blasts);
    }

    [Fact]
    public void After_its_charge_it_goes_after_its_target_and_blows_itself_up()
    {
        Yard yard = new();
        yard.Run(1);
        yard.Player(s_feet);
        yard.Fight();
        yard.Until(() => yard.Arcs.IsWreck(yard.Arc), 20);
        Assert.Single(yard.Rams);
        Assert.Single(yard.Blasts);
    }

    [Fact]
    public void Stunned_while_it_charges_it_comes_to_a_stop_and_goes_on_only_afterwards()
    {
        Yard yard = new();
        yard.Run(1);
        yard.Player(s_feet);
        yard.Fight();
        yard.Until(() => yard.States().Contains(CometAbilities.Ram.States.Active), 5);
        Assert.True(yard.Arcs.Stun(yard.Arc, yard.Now + 7, 0.3));
        yard.Run(3);
        Vector3D stopped = yard.Pose.Location;
        yard.Run(3.5);
        Assert.InRange(ArcRoutes.Distance(stopped, yard.Pose.Location), 0, 10);
        Assert.Empty(yard.Rams);

        yard.Until(() => yard.Arcs.IsWreck(yard.Arc), 25);
        Assert.False(yard.Arcs.IsStunned(yard.Arc));
        Assert.Single(yard.Blasts);
    }

    [Fact]
    public void Stunned_while_it_is_about_to_blow_itself_up_it_does_not_and_starts_over_afterwards()
    {
        Yard yard = new();
        yard.Run(1);
        yard.Player(s_feet with { X = s_place.X + 200 });
        yard.Fight();
        yard.Until(() => yard.States().Any(), 5);
        double over = yard.Now + 7;
        Assert.True(yard.Arcs.Stun(yard.Arc, over, 0.3));
        yard.Run(6.5);
        TurretStates states = CometAbilities.SelfDestruct;
        Assert.Equal([states.Windup, states.Interrupted, states.Interrupted, states.Idle], yard.States());
        Assert.Empty(yard.Blasts);

        yard.Until(() => yard.Arcs.IsWreck(yard.Arc), 10);
        Assert.True(yard.Now > over);
        Assert.Single(yard.Blasts);
    }

    [Fact]
    public void Shot_down_while_it_charges_it_neither_hits_nor_goes_off()
    {
        Yard yard = new();
        yard.Run(1);
        yard.Player(s_feet);
        yard.Fight();
        yard.Until(() => yard.States().Contains(CometAbilities.Ram.States.Active), 5);
        Assert.True(yard.Arcs.Kill(yard.Arc));
        yard.Run(5);

        Assert.True(yard.Arcs.IsWreck(yard.Arc));
        Assert.True(yard.Arcs.WreckAtRest(yard.Arc));
        Assert.Empty(yard.Rams);
        Assert.Empty(yard.Blasts);
    }

    [Fact]
    public void Its_facing_is_told_once()
    {
        Yard yard = new();
        yard.Run(1);
        yard.Player(s_feet);
        yard.Fight();
        yard.Run(1);
        Assert.Equal(CometArc.CenterAxisPartId, Assert.Single(ArcPartFacing.Read(yard.Arcs.State(yard.Arc)[CometArc.Class.Blackboard.TurretAimSlot].Value)).PartId);
        ArcAnimations animations = ArcAnimations.Read(yard.Arcs.State(yard.Arc)[CometArc.AnimationsSlot].Value);
        Assert.Equal(ArcAnimationPlayMode.Forward, animations.Animations[CometArc.CombatAnimation].PlayMode);
    }

    [Fact]
    public void Its_halves_roll_against_each_other_to_turn_it()
    {
        Yard yard = new();
        yard.Run(1);
        Assert.InRange(yard.Transform.LeftTurn, -1, 1);

        // It spawned looking along X and has to turn right by about 50 degrees.
        yard.Player(s_feet with { X = s_place.X + 800, Y = s_place.Y + 950 });
        yard.Fight();
        yard.Run(1.5);
        ArcHeadTransform turned = yard.Transform;
        Assert.InRange(turned.Head.Yaw, 40, 60);
        Assert.InRange(turned.LeftTurn, (-2 * turned.Head.Yaw) - 2.5, (-2 * turned.Head.Yaw) + 2.5);
    }

    [Fact]
    public void Its_transform_tells_where_its_head_looks_alive_and_dead()
    {
        Yard yard = new();
        yard.Run(1);
        yard.Player(s_feet);
        yard.Fight();
        yard.Run(1);
        Rotator facing = Assert.Single(ArcPartFacing.Read(yard.Arcs.State(yard.Arc)[CometArc.Class.Blackboard.TurretAimSlot].Value)).Rotation;
        ArcHeadTransform transform = yard.Transform;

        Assert.InRange(ArcRoutes.Distance(yard.Pose.Location, transform.Location), 0, 0.2);
        Assert.InRange(Math.Abs(Math.IEEERemainder(facing.Yaw - transform.Head.Yaw, 360)), 0, 0.8);
        Assert.InRange(facing.Pitch - transform.Head.Pitch, -0.8, 0.8);

        yard.Arcs.Kill(yard.Arc);
        yard.Run(1);
        Assert.Equal(ArcHeadTransform.DescriptorId, yard.Arcs.State(yard.Arc)[CometArc.TransformSlot].DescriptorId);
    }

    [Fact]
    public void Its_charge_hurts_the_player_it_hits()
    {
        ScriptedPlayer session = new();
        session.Possess();
        session.Settle(30, 100);
        WorldArc comet = session.Raid.Arcs.Spawn(Arcs.Comet, s_place, default)!;
        double before = session.Member.Vitals.Health + session.Member.Vitals.Shield.Health;
        PlayerHit hit = new([new PlayerDamagePart(ArcDamageType.Blunt, 40)], Zone: null);

        Assert.NotNull(session.Raid.ApplyArcRam(new ArcRamLanding(comet, session.Player.AiTarget, s_place, s_feet, hit)));
        Assert.True(session.Member.Vitals.Health + session.Member.Vitals.Shield.Health < before);
        Assert.Null(session.Raid.ApplyArcRam(new ArcRamLanding(comet, 0xdead, s_place, s_feet, hit)));
    }

    [Fact]
    public void Shipped_comet_profile_has_ram_self_destruct_and_valid_movement_bounds()
    {
        Ares.Common.Game.Enemies.ArcProfile profile = ShippedContent.Value.ArcProfiles[Arcs.Comet];
        Assert.NotNull(profile.Movement);
        Assert.NotNull(profile.Ram);
        Assert.NotNull(profile.SelfDestruct);
        Assert.True(profile.Movement!.Mass > 0);
        Assert.True(profile.Movement.IdleSpeed > 0);
    }

    [RealDataFact]
    public void At_its_spawners_on_the_dam_it_gets_to_a_player_and_goes_off_there()
    {
        RaidGameData game = TestGameData.Raid;
        CollisionWorld world = new(RealMaps.Trees(game.Map.WorldName));
        GroundNavigation ways = new(game.GroundMeshes[GroundAgents.Small]);
        List<ArcSensedPlayer> players = [];
        List<ArcBlastLanding> blasts = [];
        List<ArcRamLanding> rams = [];
        WorldArcs arcs = new ArcYard { Game = game, Collision = world, Ways = game.GroundPaths(), Players = () => players, BlastLanded = blasts.Add, RamLanded = rams.Add }.Build();

        (int frame, int chased, int exploded) = (0, 0, 0);
        foreach (ArcSpawner spawner in game.ArcSpawners.Where(spawner => spawner.EnemyTypes.Contains(Arcs.Comet.EnemyType)))
        {
            // Someone stands on the ground some way from it.
            if (chased == 8 || ways.Nearest(spawner.Location, 300) is not { } home)
            {
                continue;
            }

            Vector3D[] near = [.. new Vector3D[] { new(1200, 0, 0), new(0, 1200, 0), new(-1200, 0, 0), new(0, -1200, 0) }
                .Select(offset => ways.Nearest(new Vector3D(home.X + offset.X, home.Y + offset.Y, home.Z), 300)).OfType<Vector3D>()
                .Where(place => ways.Find(home, place) is [.., var last] && ArcRoutes.Distance(last, place) < 50)];
            if (near.Length == 0)
            {
                continue;
            }

            WorldArc comet = arcs.Spawn(Arcs.Comet, home with { Z = home.Z + 60 }, default)!;
            players.Add(new ArcSensedPlayer(Target, near[0], default, CharacterStance.Stand, false, LocoMode.Still, null) { Status = PlayerStateStatus.Alive });
            Assert.True(arcs.ForceAlertness(comet, new ArcForcedAlertness(ArcAiState.Combat, Target)));
            int rammed = rams.Count;
            for (int end = frame + (int)(25 / Step); frame < end && !arcs.IsWreck(comet); frame++)
            {
                arcs.Advance(frame * Step);
            }

            players.Clear();
            chased++;
            exploded += arcs.IsWreck(comet) ? 1 : 0;
            TestContext.Current.TestOutputHelper?.WriteLine($"{spawner.Label}: rammed {rams.Count - rammed}, exploded {arcs.IsWreck(comet)}, "
                + $"{ArcRoutes.Distance(arcs.Pose(comet).Location, near[0]) / 100:0.0} m from the player");
        }

        TestContext.Current.TestOutputHelper?.WriteLine($"{chased} chases, {exploded} explosions, {rams.Count} rams, {blasts.Count} hits");
        Assert.Equal(8, chased);
        Assert.True(exploded >= 7 && blasts.Count >= 6 && rams.Count >= 3);
    }

    private static double Speed(Vector3D velocity) => ArcRoutes.Distance(default, velocity);

    // A large floor with a Comet on it, the raid clock advanced a frame at a time.
    private sealed class Yard
    {
        private int _frame;

        public Yard(params (Vector3D At, Vector3 Half)[] walls)
        {
            Arcs = new ArcYard { Collision = Floor(walls), Players = () => Players, BlastLanded = Blasts.Add, RamLanded = Rams.Add }.Build();
            Arc = Arcs.Spawn(Structs.Game.Enemies.Arcs.Comet, s_place, default)!;
        }

        public WorldArcs Arcs { get; }

        public WorldArc Arc { get; }

        public List<ArcSensedPlayer> Players { get; } = [];

        public List<ArcBlastLanding> Blasts { get; } = [];

        public List<ArcRamLanding> Rams { get; } = [];

        public double Now => _frame * Step;

        public ArcPose Pose => Arcs.Pose(Arc);

        public ArcHeadTransform Transform => ArcHeadTransform.Read(Arcs.State(Arc)[CometArc.TransformSlot].Value);

        public void Fight() => Assert.True(Arcs.ForceAlertness(Arc, new ArcForcedAlertness(ArcAiState.Combat, Target)));

        public void Player(Vector3D feet) =>
            Players.Add(new ArcSensedPlayer(Target, feet, default, CharacterStance.Stand, false, LocoMode.Still, null) { Status = PlayerStateStatus.Alive });

        public IEnumerable<CapabilityStatePath> States() =>
            Arcs.FireLog(Arc).Since(0).OfType<ArcCapabilityStatesMessage>().SelectMany(message => message.States.Select(state => state.State));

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

        private static CollisionWorld Floor((Vector3D At, Vector3 Half)[] walls)
        {
            MapCollisionBuilder builder = SyntheticMaps.Builder();
            int cell = builder.AddCell("/Game/Cell", []);
            builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Floor.SM_Floor", boxes: [SyntheticMaps.Box(new Vector3(20000, 20000, 10))])), cell,
                SyntheticMaps.At((float)s_place.X, (float)s_place.Y, (float)FloorHeight - 10), CollisionChannelMask.Of(GameCollisionChannels.Minion));
            for (int index = 0; index < walls.Length; index++)
            {
                (Vector3D at, Vector3 half) = walls[index];
                builder.AddPlacement(builder.AddBody(SyntheticMaps.Body($"/Game/Test/SM_Wall{index}.SM_Wall{index}", boxes: [SyntheticMaps.Box(half)])), cell,
                    SyntheticMaps.At((float)at.X, (float)at.Y, (float)at.Z), CollisionChannelMask.Of(GameCollisionChannels.Minion));
            }

            return new CollisionWorld(builder.Build());
        }
    }
}
