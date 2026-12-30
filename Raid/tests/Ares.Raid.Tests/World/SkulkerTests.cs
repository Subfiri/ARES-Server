using System.Numerics;
using Ares.Common.Game.Enemies;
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

/// <summary>A Skulker on a floor among scripted players, through the raid's ARCs.</summary>
public sealed class SkulkerTests
{
    private const double Step = 1.0 / 30;
    private const ulong Target = 0x5151;
    private const double FloorHeight = 500;
    private const double Height = 20;

    private static readonly Vector3D s_place = new(100000, 100000, FloorHeight + Height);

    [Fact]
    public void Idle_it_glides_from_place_to_place()
    {
        Yard yard = new();
        double farthest = 0;
        for (int second = 0; second < 90; second++)
        {
            yard.Run(1);
            Assert.Equal(FloorHeight + Height, yard.Pose.Location.Z, 0);
            Assert.InRange(ArcRoutes.Distance(default, yard.Pose.Velocity), 0, 255);
            farthest = Math.Max(farthest, ArcRoutes.Distance(yard.Pose.Location, s_place));
        }

        Assert.InRange(farthest, 700, 6100);
        Assert.Equal(ArcAnimationPlayMode.Stopped, yard.GunRaised);
    }

    [Theory]
    [InlineData(900, 39, 0.27)]
    [InlineData(1700, 53, 0.42)]
    [InlineData(2700, 65, 0.53)]
    public void It_fires_slower_the_farther_its_target_is(double distance, byte turret, double shortest)
    {
        Yard yard = new();
        yard.Run(0.1);
        yard.Player(new Vector3D(s_place.X + distance, s_place.Y, FloorHeight));
        yard.Fight();
        yard.Until(() => yard.States().Any(), 4);
        TurretStates states = SkulkerGun.States.Nearer.Append(SkulkerGun.States).Single(mode => mode.Shot.Levels[0] == turret);
        Assert.Equal(states.Windup, yard.States().First());
        yard.Until(() => yard.States().Contains(states.Idle), 9);
        Assert.Equal([states.Windup, states.Ready], yard.States().Take(2));
        Assert.All(yard.States(), state => Assert.Equal(turret, state.Levels[0]));

        double[] shots = [.. yard.Log<ArcShotMessage>().Select(shot => shot.Time)];
        Assert.InRange(shots.Length, 2, 14);
        Assert.All(shots.Zip(shots.Skip(1), (first, second) => second - first), gap => Assert.True(gap >= shortest, $"{gap}"));
    }

    [Fact]
    public void It_stands_and_faces_its_target_while_it_shoots()
    {
        Yard yard = new();
        yard.Run(0.1);
        yard.Player(new Vector3D(s_place.X, s_place.Y + 1000, FloorHeight));
        yard.Fight();
        yard.Until(() => yard.States().Any(), 6);
        Assert.Equal(ArcAnimationPlayMode.Forward, yard.GunRaised);
        Vector3D at = yard.Pose.Location;
        Assert.InRange(yard.Pose.Yaw * 180 / Math.PI, 74, 106);
        yard.Until(() => yard.States().Contains(SkulkerGun.States.Nearer[0].Cooldown), 6);
        Assert.InRange(ArcRoutes.Distance(at, yard.Pose.Location), 0, 60);
        yard.Until(() => yard.GunRaised == ArcAnimationPlayMode.Backward, 2);
        Assert.NotEmpty(yard.Bullets);
        Assert.All(yard.Bullets, bullet => Assert.Equal((Target, 12.0), (bullet.Target, bullet.Weapon.Damage.Amount)));
    }

    [Fact]
    public void After_a_burst_it_slips_out_of_sight_and_comes_back_for_the_next()
    {
        Yard yard = new(walls: true);
        yard.Run(0.1);
        Vector3D target = new(s_place.X + 1500, s_place.Y, FloorHeight);
        yard.Player(target);
        yard.Fight();
        bool hidden = false;
        double shotAt = 0;
        int bursts = 0;
        double farthest = 0;
        for (int step = 0; step < 90 / Step; step++)
        {
            yard.Run(Step);
            bool idle = !yard.Shoots;
            Vector3D eye = yard.Pose.Location with { Z = yard.Pose.Location.Z + 30 };
            bool seen = yard.Sees(eye, target with { Z = FloorHeight + 100 });
            hidden |= idle && bursts > 0 && !seen && yard.Now - shotAt > 0.5;
            bursts += !idle && yard.Now - shotAt > 1.5 ? 1 : 0;
            shotAt = idle ? shotAt : yard.Now;
            farthest = Math.Max(farthest, ArcRoutes.Distance(yard.Pose.Location, target));
        }

        Assert.True(hidden);
        Assert.InRange(bursts, 6, 25);
        Assert.InRange(farthest, 1500, 6500);
    }

    [Fact]
    public void Out_of_range_it_comes_closer_first()
    {
        Yard yard = new();
        yard.Run(0.1);
        Vector3D target = new(s_place.X + 5000, s_place.Y, FloorHeight);
        yard.Player(target);
        yard.Fight();
        yard.Until(() => yard.States().Any(), 12);
        Assert.InRange(ArcRoutes.Distance(yard.Pose.Location, target), 500, 3001);
    }

    [Fact]
    public void Without_its_gun_or_destroyed_it_does_not_shoot()
    {
        Yard yard = new();
        yard.Run(0.1);
        yard.Player(new Vector3D(s_place.X + 1000, s_place.Y, FloorHeight));
        yard.Fight();
        yard.Until(() => yard.States().Any(), 6);
        Assert.NotNull(yard.Arcs.Break(yard.Arc, "Barrel_01"));
        yard.Run(1);
        int shots = yard.Log<ArcShotMessage>().Count();
        yard.Run(8);
        Assert.Equal(shots, yard.Log<ArcShotMessage>().Count());
        Assert.False(yard.Arcs.IsWreck(yard.Arc));

        Assert.True(yard.Arcs.Kill(yard.Arc));
        yard.Run(4);
        Assert.True(yard.Arcs.IsWreck(yard.Arc) && yard.Arcs.WreckAtRest(yard.Arc));
        Assert.Equal(shots, yard.Log<ArcShotMessage>().Count());
        Assert.InRange(yard.Pose.Location.Z, FloorHeight - 30, FloorHeight + Height + 5);
        Assert.Equal(SkulkerArc.FramePartId, yard.Arcs.SearchedPartId(yard.Arc));
        Assert.Contains(SkulkerArc.ArmPartId, ArcDebrisList.FromValue(yard.Arcs.State(yard.Arc)[SkulkerArc.Class.Blackboard.DebrisSlot].Value).Entries.Select(entry => entry.PartId));
    }

    [Theory]
    [InlineData(828, "Thruster_L_01")]
    [InlineData(552, "Thruster_L_01", "Thruster_R_02")]
    [InlineData(276, "Thruster_L_01", "Thruster_R_02", "Thruster_R_01")]
    [InlineData(552, "LegLower_L_01")]
    [InlineData(552, "LegUpper_L_01")]
    [InlineData(552, "LegLower_L_01", "Thruster_L_01")]
    [InlineData(1200, "LegArmor_L_01")]
    public void It_slows_down_as_it_loses_thrusters(double fastest, params string[] parts)
    {
        Yard yard = new();
        yard.Run(0.1);
        Assert.All(parts, part => Assert.NotNull(yard.Arcs.Break(yard.Arc, part)));
        yard.Player(new Vector3D(s_place.X + 6000, s_place.Y, FloorHeight));
        yard.Fight();
        double top = 0;
        for (int step = 0; step < 4 / Step; step++)
        {
            yard.Run(Step);
            top = Math.Max(top, ArcRoutes.Distance(default, yard.Pose.Velocity));
        }

        Assert.InRange(top, fastest * 0.98, fastest * 1.01);
    }

    [Fact]
    public void Without_thrusters_it_stops_and_shows_none_pushing()
    {
        Yard yard = new();
        yard.Run(0.1);
        yard.Player(new Vector3D(s_place.X + 6000, s_place.Y, FloorHeight));
        yard.Fight();
        yard.Until(() => ArcRoutes.Distance(default, yard.Pose.Velocity) > 800, 4);
        Assert.NotNull(yard.Arcs.Break(yard.Arc, "Thruster_L_02"));
        Assert.Equal(0b01000000UL, yard.Pose.ThrusterForces);
        Assert.NotNull(yard.Arcs.Break(yard.Arc, "Thruster_L_01"));
        Assert.NotNull(yard.Arcs.Break(yard.Arc, "LegLower_R_01"));
        Assert.Equal(0UL, yard.Pose.ThrusterForces);
        yard.Run(1.5);
        Vector3D at = yard.Pose.Location;
        yard.Run(10);
        Assert.Equal(at, yard.Pose.Location);
        Assert.False(yard.Arcs.IsWreck(yard.Arc));
    }

    [Fact]
    public void Without_its_front_thrusters_its_nose_goes_down_and_its_legs_stay_level()
    {
        Yard yard = new();
        yard.Run(0.1);
        Assert.Equal((0.0, 0.0, ArcLegAngles.AtRest), (yard.Pose.Pitch, yard.Pose.Roll, Legs()));
        Assert.NotNull(yard.Arcs.Break(yard.Arc, "Thruster_L_01"));
        Assert.NotNull(yard.Arcs.Break(yard.Arc, "Thruster_R_01"));
        yard.Run(2);
        Assert.Equal(-20, yard.Pose.Pitch * 180 / Math.PI, 0.1);
        Assert.InRange(yard.Pose.Location.Z, FloorHeight, FloorHeight + 10);
        Assert.Equal((20.0, 20.0), (Math.Round(Legs().LeftPitch), Math.Round(Legs().RightPitch)));
        return;

        ArcLegAngles Legs() => ArcLegAngles.FromValue(yard.Arcs.State(yard.Arc)[SkulkerArc.LegAnglesSlot].Value);
    }

    [Fact]
    public void Shipped_skulker_profile_has_valid_movement_and_combat_bounds()
    {
        Ares.Common.Game.Enemies.ArcProfile profile = ShippedContent.Value.ArcProfiles[Arcs.Skulker];
        Assert.NotNull(profile.Movement);
        Assert.NotNull(profile.Awareness);
        Assert.NotNull(profile.Damage);
        Assert.True(profile.Movement!.Mass > 0);
        Assert.True(profile.Movement.IdleSpeed > 0);
    }

    [RealDataFact]
    public void On_the_dam_it_roams_and_shoots_from_places_it_can_reach()
    {
        RaidGameData game = TestGameData.Raid;
        CollisionWorld world = new(RealMaps.Trees(game.Map.WorldName));
        GroundNavigation ways = new(game.GroundMeshes[GroundAgents.Small]);
        List<ArcSensedPlayer> players = [];
        WorldArcs arcs = new ArcYard { Game = game, Collision = world, Ways = game.GroundPaths(), Players = () => players }.Build();

        // The Dam has no spawner of its own for it, so it takes the Shredder's.
        (int frame, int seen, int hunts, int hunted, int moved) = (0, 0, 0, 0, 0);
        foreach (ArcSpawner spawner in game.ArcSpawners.Where(spawner => spawner.EnemyTypes.Contains(Arcs.Shredder.EnemyType)))
        {
            if (ways.Nearest(spawner.Location, 300) is not { } home)
            {
                continue;
            }

            seen++;
            WorldArc skulker = arcs.Spawn(Arcs.Skulker, home with { Z = home.Z + Height }, default)!;
            Run(30);
            Assert.False(arcs.All[skulker.Index].Destroyed);
            Vector3D at = arcs.Pose(skulker).Location;
            Vector3D[] near = [.. new Vector3D[] { new(1500, 0, 0), new(0, 1500, 0), new(-1500, 0, 0), new(0, -1500, 0) }
                .Select(offset => ways.Nearest(new Vector3D(at.X + offset.X, at.Y + offset.Y, at.Z), 500)).OfType<Vector3D>()
                .Where(place => ways.Find(at with { Z = at.Z - Height }, place) is [.., var last] && ArcRoutes.Distance(last, place) < 50)];
            if (near.Length > 0)
            {
                hunts++;
                players.Add(Sensed(near[0]));
                Assert.True(arcs.ForceAlertness(skulker, new ArcForcedAlertness(ArcAiState.Combat, Target)));
                Run(40);
                ArcShotMessage[] shots = [.. arcs.FireLog(skulker).Since(0).OfType<ArcShotMessage>()];
                hunted += shots.Length > 0 ? 1 : 0;
                moved += shots.Any(shot => ArcRoutes.Distance(shot.Start, shots[0].Start) > 300) ? 1 : 0;
                TestContext.Current.TestOutputHelper?.WriteLine($"{spawner.Label}: {shots.Length} shots");
            }

            players.Clear();
            arcs.Kill(skulker);
        }

        TestContext.Current.TestOutputHelper?.WriteLine($"{seen} seen, {hunted} of {hunts} shot at their target, {moved} from more than one place");
        Assert.True(seen >= 8 && hunts >= 5 && hunted >= hunts - 1 && moved >= hunted / 2);
        return;

        void Run(double seconds)
        {
            for (int end = frame + (int)(seconds / Step); frame < end; frame++)
            {
                arcs.Advance(frame * Step);
            }
        }
    }

    private static ArcSensedPlayer Sensed(Vector3D feet) =>
        new(Target, feet, default, CharacterStance.Stand, false, LocoMode.Still, null) { Status = PlayerStateStatus.Alive };

    // A large floor with a Skulker on it, the raid clock advanced a frame at a time.
    private sealed class Yard
    {
        private readonly CollisionWorld _floor;
        private int _frame;

        public Yard(bool walls = false)
        {
            _floor = Floor(walls);
            Arcs = new ArcYard { Collision = _floor, Players = () => Players, BulletLanded = Bullets.Add }.Build();
            Arc = Arcs.Spawn(Structs.Game.Enemies.Arcs.Skulker, s_place, default)!;
        }

        public WorldArcs Arcs { get; }

        public WorldArc Arc { get; }

        private List<ArcSensedPlayer> Players { get; } = [];

        public List<ArcBulletHit> Bullets { get; } = [];

        public double Now => _frame * Step;

        public ArcPose Pose => Arcs.Pose(Arc);

        public ArcAnimationPlayMode GunRaised => ArcAnimations.Read(Arcs.State(Arc)[SkulkerArc.AnimationsSlot].Value).Animations[SkulkerArc.RaiseWeaponAnimation].PlayMode;

        public bool Shoots => GunRaised == ArcAnimationPlayMode.Forward;

        public bool Sees(Vector3D eye, Vector3D target) =>
            _floor.Raycast(eye, new Vector3((float)(target.X - eye.X), (float)(target.Y - eye.Y), (float)(target.Z - eye.Z)), ArcRoutes.Distance(eye, target),
                GameCollisionChannels.AiVisibility, CollisionComplexity.Simple) is null;

        public void Fight() => Assert.True(Arcs.ForceAlertness(Arc, new ArcForcedAlertness(ArcAiState.Combat, Target)));

        public void Player(Vector3D feet) => Players.Add(Sensed(feet));

        public IEnumerable<T> Log<T>()
            where T : ArcFireMessage => Arcs.FireLog(Arc).Since(0).OfType<T>();

        public IEnumerable<CapabilityStatePath> States() => Log<ArcCapabilityStatesMessage>().SelectMany(message => message.States.Select(state => state.State));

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

        // With walls: a row of them on each side of the way to the target, with gaps between.
        private static CollisionWorld Floor(bool walls)
        {
            MapCollisionBuilder builder = SyntheticMaps.Builder();
            int cell = builder.AddCell("/Game/Cell", []);
            int slab = builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Floor.SM_Floor", boxes: [SyntheticMaps.Box(new Vector3(20000, 20000, 10))]));
            PlacementFlags blocks = CollisionChannelMask.Of(GameCollisionChannels.Minion) | CollisionChannelMask.Of(GameCollisionChannels.AiVisibility);
            builder.AddPlacement(slab, cell, SyntheticMaps.At((float)s_place.X, (float)s_place.Y, (float)FloorHeight - 10), blocks);
            int wall = builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Wall.SM_Wall", boxes: [SyntheticMaps.Box(new Vector3(20, 300, 150))]));
            (int X, int Y)[] places = walls ? [(0, 900), (0, -900), (700, 1500), (700, -1500), (-900, 1000), (-900, -1000)] : [];
            foreach ((int x, int y) in places)
            {
                builder.AddPlacement(wall, cell, SyntheticMaps.At((float)s_place.X + x, (float)s_place.Y + y, (float)FloorHeight + 150), blocks);
            }

            return new CollisionWorld(builder.Build());
        }
    }
}
