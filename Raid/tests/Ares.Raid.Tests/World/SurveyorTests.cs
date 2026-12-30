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
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.Tests.World;

/// <summary>A Surveyor on a floor among scripted players, through the raid's ARCs.</summary>
public sealed class SurveyorTests
{
    private const double Step = 1.0 / 30;
    private const ulong Target = 0x5151;
    private const double FloorHeight = 500;

    private static readonly Vector3D s_place = new(100000, 100000, FloorHeight + 80);
    private static readonly Vector3D s_feet = new(101500, 100000, FloorHeight);

    [Fact]
    public void Between_two_ways_it_lies_on_a_side_and_opens_it_for_ten_seconds()
    {
        Yard yard = new();
        List<(int Side, double Opened, double Closed, double Up)> stops = [];
        (int Side, double At, double Up)? open = null;
        for (double end = yard.Now + 180; yard.Now < end;)
        {
            yard.Run(Step);
            int[] sides = [.. Enumerable.Range(0, 3).Where(side => yard.Mode(side) == ArcAnimationPlayMode.Forward)];
            Assert.InRange(sides.Length, 0, 1);
            switch (sides.Length)
            {
                case 1 when open is null:
                    open = (sides[0], yard.Now, yard.Up(sides[0]));
                    break;
                case 0 when open is { } was:
                    stops.Add((was.Side, was.At, yard.Now, was.Up));
                    open = null;
                    break;
            }

            if (open is not null)
            {
                Assert.InRange(Speed(yard.Pose.Velocity), 0, 5);
            }
        }

        // It rolls to somewhere else in between, and the side it opens points up.
        Assert.True(stops.Count >= 4, $"{stops.Count} stops");
        Assert.All(stops, stop => Assert.InRange(stop.Closed - stop.Opened, 9.9, 10.1));
        Assert.All(stops, stop => Assert.InRange(stop.Up, 0.98, 1));
        Assert.All(stops.Zip(stops.Skip(1)), pair => Assert.True(pair.Second.Opened - pair.First.Closed > 2));
        Assert.True(stops.Select(stop => stop.Side).Distinct().Count() > 1);
    }

    [Fact]
    public void Alerted_it_closes_stays_where_it_is_and_faces_what_it_noticed()
    {
        Yard yard = new();
        yard.Until(() => Enumerable.Range(0, 3).Any(side => yard.Mode(side) == ArcAnimationPlayMode.Forward), 120);
        Vector3D at = yard.Pose.Location;
        yard.Player(new Vector3D(at.X, at.Y + 1500, FloorHeight));
        Assert.True(yard.Arcs.ForceAlertness(yard.Arc, new ArcForcedAlertness(ArcAiState.Alert, Target)));
        yard.Run(4);

        Assert.DoesNotContain(Enumerable.Range(0, 3), side => yard.Mode(side) == ArcAnimationPlayMode.Forward);
        Assert.Equal(ArcAnimationPlayMode.Forward, yard.Mode(SurveyorArc.AlertedAnimation));
        Assert.InRange(ArcRoutes.Distance(at, yard.Pose.Location), 0, 100);
        Assert.InRange(yard.Pose.Yaw * 180 / Math.PI, 80, 100);
    }

    [Fact]
    public void In_combat_it_rams_keeps_away_and_rams_again()
    {
        Yard yard = new();
        yard.Run(1);
        yard.Player(s_feet);
        yard.Fight();
        yard.Until(() => yard.Rams.Count > 0, 6);
        AbilityStates states = SurveyorArc.Class.Ram!.States;
        double hit = yard.Now;
        Assert.Contains(states.WindUp, yard.States());
        PlayerDamagePart damage = Assert.Single(yard.Rams[0].Hit.Damage);
        Assert.Equal(ArcDamageType.Blunt, damage.Type);
        Assert.InRange(damage.Amount, 20, 40);

        // It is well away from its target before it comes back.
        yard.Run(8);
        Assert.InRange(ArcRoutes.Distance(yard.Pose.Location, s_feet), 1200, 3000);
        Assert.InRange(Speed(yard.Pose.Velocity), 0, 50);
        Assert.Single(yard.Rams);
        yard.Until(() => yard.Rams.Count > 1, 15);
        Assert.InRange(yard.Now - hit, 11, 20);
        Assert.Equal(2, yard.States().Count(state => state == states.Active));
    }

    [Fact]
    public void From_a_target_too_near_to_ram_it_backs_off_and_then_rams()
    {
        Yard yard = new();
        yard.Run(1);
        Vector3D at = yard.Pose.Location;
        Vector3D feet = new(at.X + 350, at.Y, FloorHeight);
        yard.Player(feet);
        yard.Fight();
        double farthest = 0;
        yard.Until(
            () =>
            {
                farthest = Math.Max(farthest, ArcRoutes.Distance(yard.Pose.Location, feet));
                return yard.Rams.Count > 0;
            },
            20);

        // It takes a run-up instead of turning around as soon as it may charge.
        Assert.InRange(farthest, 1200, 3000);
    }

    [Fact]
    public void Between_walls_it_backs_off_as_far_as_it_can_and_rams()
    {
        Yard yard = new(room: 700);
        yard.Run(1);
        Vector3D at = yard.Pose.Location;
        yard.Player(new Vector3D(at.X + 350, at.Y, FloorHeight));
        yard.Fight();
        yard.Until(() => yard.Rams.Count > 0, 20);
    }

    [Theory]
    [InlineData(280, 200, 0)]
    [InlineData(null, 350, 400)]
    public void Without_room_to_charge_or_below_its_target_it_goes_after_it(int? room, double distance, double height)
    {
        Yard yard = new(room);
        yard.Run(1);
        Vector3D at = yard.Pose.Location;
        Vector3D feet = new(at.X + distance, at.Y, FloorHeight + height);
        yard.Player(feet);
        yard.Fight();
        double farthest = 0;
        yard.Until(
            () =>
            {
                farthest = Math.Max(farthest, Away());
                return Away() < 120;
            },
            6);
        yard.Run(1);
        Assert.InRange(farthest, distance - 5, distance + 100);
        return;

        double Away() => ArcRoutes.Distance(yard.Pose.Location with { Z = 0 }, feet with { Z = 0 });
    }

    [Fact]
    public void Without_its_core_it_does_not_ram()
    {
        Yard yard = new();
        yard.Run(1);
        yard.Player(s_feet);
        yard.Fight();
        yard.Until(() => yard.States().Contains(SurveyorArc.Class.Ram!.States.Active), 6);
        Assert.True(yard.Arcs.Kill(yard.Arc));
        yard.Run(8);
        Assert.True(yard.Arcs.IsWreck(yard.Arc));
        Assert.True(yard.Arcs.WreckAtRest(yard.Arc));
        Assert.Empty(yard.Rams);
        Assert.DoesNotContain(Enumerable.Range(0, 3), side => yard.Mode(side) == ArcAnimationPlayMode.Forward);
    }

    [Fact]
    public void Shipped_surveyor_profile_has_ram_and_valid_movement_bounds()
    {
        Ares.Common.Game.Enemies.ArcProfile profile = ShippedContent.Value.ArcProfiles[Arcs.Surveyor];
        Assert.NotNull(profile.Movement);
        Assert.NotNull(profile.Ram);
        Assert.True(profile.Movement!.Mass > 0);
        Assert.True(profile.Movement.IdleSpeed > 0);
        Assert.True(SurveyorArc.FramePartId >= 0);
    }

    [RealDataFact]
    public void A_broken_armor_part_falls_off_it()
    {
        ScriptedPlayer session = new(gameData: TestGameData.Raid);
        WorldArc surveyor = session.Raid.Arcs.Spawn(Arcs.Surveyor, s_place, default)!;
        Assert.NotNull(session.Raid.Arcs.Break(surveyor, "3"));
        ArcDebrisEntry piece = Assert.Single(ArcDebrisList.FromValue(session.Raid.Arcs.State(surveyor)[Arcs.Surveyor.Blackboard.DebrisSlot].Value).Entries);
        Assert.Equal(3, piece.PartId);
        Assert.False(session.Raid.Arcs.IsWreck(surveyor));
        Assert.Equal(SurveyorArc.FramePartId, session.Raid.Arcs.SearchedPartId(surveyor));
    }

    [RealDataFact]
    public void At_its_spawners_on_the_dam_it_rolls_opens_and_hunts()
    {
        RaidGameData game = TestGameData.Raid;
        CollisionWorld world = new(RealMaps.Trees(game.Map.WorldName));
        GroundNavigation ways = new(game.GroundMeshes[GroundAgents.Small]);
        List<ArcSensedPlayer> players = [];
        List<ArcRamLanding> rams = [];
        WorldArcs arcs = new ArcYard { Game = game, Collision = world, Ways = game.GroundPaths(), Players = () => players, RamLanded = rams.Add }.Build();

        (int frame, int seen, int opened, int hunted) = (0, 0, 0, 0);
        foreach (ArcSpawner spawner in game.ArcSpawners.Where(spawner => spawner.EnemyTypes.Contains(Arcs.Surveyor.EnemyType)))
        {
            if (seen == 8 || ways.Nearest(spawner.Location, 300) is not { } home)
            {
                continue;
            }

            seen++;
            WorldArc surveyor = arcs.Spawn(Arcs.Surveyor, home with { Z = home.Z + 80 }, default)!;
            HashSet<int> sides = [];
            for (int end = frame + (int)(120 / Step); frame < end; frame++)
            {
                arcs.Advance(frame * Step);
                IReadOnlyList<ArcAnimation> animations = ArcAnimations.Read(arcs.State(surveyor)[SurveyorArc.AnimationsSlot].Value).Animations;
                sides.UnionWith(Enumerable.Range(0, 3).Where(side => animations[side].PlayMode == ArcAnimationPlayMode.Forward));
            }

            opened += sides.Count > 0 ? 1 : 0;
            Vector3D at = arcs.Pose(surveyor).Location;
            Assert.False(arcs.All[surveyor.Index].Destroyed);
            if (ways.Nearest(at with { X = at.X + 1500 }, 500) is not { } feet)
            {
                continue;
            }

            players.Add(new ArcSensedPlayer(Target, feet, default, CharacterStance.Stand, false, LocoMode.Still, null) { Status = PlayerStateStatus.Alive });
            Assert.True(arcs.ForceAlertness(surveyor, new ArcForcedAlertness(ArcAiState.Combat, Target)));
            int before = rams.Count;
            for (int end = frame + (int)(40 / Step); frame < end; frame++)
            {
                arcs.Advance(frame * Step);
            }

            hunted += rams.Count > before ? 1 : 0;
            players.Clear();
            arcs.Kill(surveyor);
            TestContext.Current.TestOutputHelper?.WriteLine($"{spawner.Label}: opened {sides.Count} sides, went {ArcRoutes.Distance(home, at) / 100:0} m, rammed {rams.Count - before} times");
        }

        TestContext.Current.TestOutputHelper?.WriteLine($"{seen} seen, {opened} opened, {hunted} hit their target, {rams.Count} rams");
        Assert.Equal(8, seen);
        Assert.True(opened >= 7 && hunted >= 4);
    }

    private static double Speed(Vector3D velocity) => ArcRoutes.Distance(default, velocity);

    // A large floor with a Surveyor on it, in the middle of a square room of a half size if given, the raid clock advanced a frame at a time.
    private sealed class Yard
    {
        private int _frame;

        public Yard(int? room = null)
        {
            Arcs = new ArcYard { Collision = Floor(room), Players = () => Players, RamLanded = Rams.Add }.Build();
            Arc = Arcs.Spawn(Structs.Game.Enemies.Arcs.Surveyor, s_place, default)!;
        }

        public WorldArcs Arcs { get; }

        public WorldArc Arc { get; }

        private List<ArcSensedPlayer> Players { get; } = [];

        public List<ArcRamLanding> Rams { get; } = [];

        public double Now => _frame * Step;

        public ArcPose Pose => Arcs.Pose(Arc);

        public ArcAnimationPlayMode Mode(int animation) => ArcAnimations.Read(Arcs.State(Arc)[SurveyorArc.AnimationsSlot].Value).Animations[animation].PlayMode;

        // How far up a side of its ball points: 1 straight up.
        public double Up(int side)
        {
            // As clients are told how the ball is turned.
            (double x, double y, double z, double w) =
                PendulumRotations.Components(ArcGroundTransform.Read(Arcs.State(Arc)[SurveyorArc.TransformSlot].Value).Rotation, ArcGroundTransform.RotationField);
            Vector3D up = SurveyorArc.Class.Animations!.Sides[side].Up;
            return Vector3.Transform(new Vector3((float)up.X, (float)up.Y, (float)up.Z), new System.Numerics.Quaternion((float)x, (float)y, (float)z, (float)w)).Z;
        }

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

        private static CollisionWorld Floor(int? room)
        {
            MapCollisionBuilder builder = SyntheticMaps.Builder();
            int cell = builder.AddCell("/Game/Cell", []);
            builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Floor.SM_Floor", boxes: [SyntheticMaps.Box(new Vector3(20000, 20000, 10))])), cell,
                SyntheticMaps.At((float)s_place.X, (float)s_place.Y, (float)FloorHeight - 10), CollisionChannelMask.Of(GameCollisionChannels.Minion));
            (int X, int Y)[] walls = room is { } half ? [(half, 0), (-half, 0), (0, half), (0, -half)] : [];
            foreach ((int x, int y) in walls)
            {
                Vector3 size = new(x == 0 ? Math.Abs(y) : 10, y == 0 ? Math.Abs(x) : 10, 300);
                builder.AddPlacement(builder.AddBody(SyntheticMaps.Body($"/Game/Test/SM_Wall{x}_{y}.SM_Wall{x}_{y}", boxes: [SyntheticMaps.Box(size)])), cell,
                    SyntheticMaps.At((float)s_place.X + x, (float)s_place.Y + y, (float)FloorHeight + 300), CollisionChannelMask.Of(GameCollisionChannels.Minion));
            }

            return new CollisionWorld(builder.Build());
        }
    }
}
