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
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>A Shredder on a floor among scripted players, through the raid's ARCs.</summary>
public sealed class ShredderTests
{
    private const double Step = 1.0 / 30;
    private const ulong Target = 0x5151;
    private const double FloorHeight = 500;

    private const double Height = 75;
    private const double StepUp = 50;

    private static readonly Vector3D s_place = new(100000, 100000, FloorHeight + Height);
    private static readonly AbilityStates s_states = ShredderArc.Class.Shrapnel!.States;

    private static ArcShrapnel Blast => TestGameData.Raid.Data.ArcShrapnel.ByClass[ShredderArc.Class.Class.Class].Blasts[0];

    [Fact]
    public void Idle_it_hovers_from_place_to_place_and_leans_a_little_on_its_way()
    {
        Yard yard = new();
        yard.Run(2);
        double farthest = 0;
        (double least, double most) = (90, 0);
        for (int second = 0; second < 90; second++)
        {
            yard.Run(1);
            Assert.Equal(FloorHeight + Height, yard.Pose.Location.Z, 0);
            Assert.InRange(Speed(yard.Pose.Velocity), 0, 155);
            farthest = Math.Max(farthest, ArcRoutes.Distance(yard.Pose.Location, s_place));
            (least, most) = (Math.Min(least, Lean(yard.Pose)), Math.Max(most, Lean(yard.Pose)));
        }

        Assert.InRange(farthest, 400, 3100);
        Assert.InRange(least, 0, 0.1);
        Assert.InRange(most, 4.9, 5.01);
        yard.Until(() => Speed(yard.Pose.Velocity) > 100, 15);
        Assert.Equal((true, 0b01001100UL), (yard.Pose.Flying, yard.Pose.ThrusterForces));
        Assert.Equal(ArcAnimationPlayMode.Forward, yard.Mode(ShredderArc.IdleAnimation));
        Assert.Equal(ArcAnimationPlayMode.Stopped, yard.Mode(ShredderArc.CombatAnimation));
    }

    [Fact]
    public void In_combat_it_leans_toward_its_target_and_comes_upright_to_throw()
    {
        Yard yard = new();
        yard.Run(1);
        yard.Player(new Vector3D(s_place.X + 4000, s_place.Y, FloorHeight));
        yard.Fight();
        double farthest = 0;
        double fastest = 0;
        double last = Lean(yard.Pose);
        yard.Until(() =>
        {
            // Its nose goes down, as it faces its target.
            Assert.InRange(yard.Pose.Pitch, -Math.PI / 2, 1e-6);
            (farthest, fastest, last) = (Math.Max(farthest, Lean(yard.Pose)), Math.Max(fastest, Lean(yard.Pose) - last), Lean(yard.Pose));
            return yard.States().Contains(s_states.WindUp);
        }, 8);
        Assert.InRange(farthest, 11.5, 12.01);
        Assert.InRange(fastest, 0.1, 34.5 * Step);

        yard.Until(() => yard.Log<ArcShotMessage>().Any(), 3);
        Assert.InRange(Lean(yard.Pose), 0, 3);
    }

    [Fact]
    public void Hovering_in_place_it_pushes_itself_up_for_a_second_every_seven()
    {
        Yard yard = new();
        Assert.True(yard.Arcs.ForceAlertness(yard.Arc, new ArcForcedAlertness(ArcAiState.Alert, 0)));
        List<double> starts = [];
        double pushed = 0;
        bool pushes = false;
        yard.Until(() =>
        {
            bool now = yard.Pose.ThrusterForces == 0b11111111;
            if (now && !pushes)
            {
                starts.Add(yard.Now);
            }

            pushes = now;
            pushed += now ? Step : 0;
            return false;
        }, 21.5, required: false);
        Assert.Equal(3, starts.Count);
        Assert.InRange(starts[0], 5.9, 6.3);
        Assert.Equal([7.0, 7.0], starts.Zip(starts.Skip(1), static (first, second) => Math.Round(second - first, 1)));
        Assert.InRange(pushed, 2.9, 3.1);
    }

    [Fact]
    public void Stunned_it_does_not_push_itself_up()
    {
        Yard yard = new();
        Assert.True(yard.Arcs.ForceAlertness(yard.Arc, new ArcForcedAlertness(ArcAiState.Alert, 0)));
        yard.Run(3);
        Assert.True(yard.Arcs.Stun(yard.Arc, 10, 0.3));
        yard.Until(() =>
        {
            Assert.NotEqual(0b11111111UL, yard.Pose.ThrusterForces);
            return false;
        }, 12.5, required: false);
        yard.Until(() => yard.Pose.ThrusterForces == 0b11111111, 1);
    }

    [Fact]
    public void It_rises_over_a_step_on_its_thrusters()
    {
        Yard yard = new(step: true);
        yard.Player(new Vector3D(s_place.X + 3000, s_place.Y, FloorHeight + StepUp));
        yard.Fight();
        double last = yard.Pose.Location.Z;
        bool pushed = false;
        yard.Until(() =>
        {
            double rise = yard.Pose.Location.Z - last;
            last = yard.Pose.Location.Z;
            Assert.InRange(rise, -1, 0.4 * StepUp);
            pushed |= yard.Pose.ThrusterForces == 0b11111111;
            return last > FloorHeight + StepUp + Height - 2;
        }, 8);
        Assert.True(pushed);
    }

    [Fact]
    public void It_passes_a_crack_in_the_floor_and_slides_along_a_wall()
    {
        Yard yard = new(cracked: true);
        yard.Player(new Vector3D(s_place.X + 3000, s_place.Y + 300, FloorHeight));
        yard.Fight();
        yard.Until(() =>
        {
            Assert.InRange(yard.Pose.Location.Z, FloorHeight + Height - 2, FloorHeight + Height + 2);
            return yard.States().Contains(s_states.WindUp);
        }, 8);
        Assert.True(yard.Pose.Location.X > s_place.X + 2000);
    }

    [Fact]
    public void In_combat_it_closes_in_warns_and_throws_four_waves()
    {
        Yard yard = new();
        yard.Run(1);
        yard.Player(new Vector3D(s_place.X + 3000, s_place.Y, FloorHeight));
        yard.Fight();
        yard.Until(() => yard.States().Contains(s_states.WindUp), 8);
        Assert.Equal(ArcAnimationPlayMode.Forward, yard.Mode(ShredderArc.CombatAnimation));
        double warned = yard.Now;
        yard.Until(() => yard.Log<ArcShotMessage>().Any(), 3);
        Assert.InRange(yard.Now - warned, 1.4, 1.7);

        // It stands still from its warning until its last wave.
        Vector3D at = yard.Pose.Location;
        yard.Run(0.7);
        Assert.InRange(ArcRoutes.Distance(at, yard.Pose.Location), 0, 5);
        double[] waves = [.. yard.Log<ArcCustomActivationMessage>().Select(wave => wave.Time)];
        Assert.Equal(4, waves.Length);
        Assert.All(waves.Zip(waves.Skip(1)), pair => Assert.InRange(pair.Second - pair.First, 0.19, 0.24));
        ArcShotMessage[] fragments = [.. yard.Log<ArcShotMessage>()];
        Assert.Equal(32, fragments.Length);
        Assert.All(waves, wave => Assert.Equal(8, fragments.Count(fragment => fragment.Time.Equals(wave))));
        Assert.All(fragments, fragment =>
        {
            Assert.InRange(fragment.Range, 1500, 3000);
            Assert.InRange(fragment.Velocity.Length(), 14990, 15010);
            Assert.InRange(ArcRoutes.Distance(fragment.Start, at), 80, 93);
        });

        // They go all around it, and a few of them hit.
        Assert.Equal(8, fragments.Select(fragment => (int)Math.Floor(Math.Atan2(fragment.Velocity.Y, fragment.Velocity.X) / (Math.PI / 4))).Distinct().Count());
        Assert.InRange(yard.Bullets.Count, 1, 6);
        Assert.All(yard.Bullets, bullet => Assert.Equal(Target, bullet.Target));

        // Then it winds down, and does it again.
        yard.Until(() => yard.States().Contains(s_states.Idle), 3);
        yard.Until(() => yard.Log<ArcCustomActivationMessage>().Count() > 4, 4);
        Assert.Equal([s_states.WindUp, s_states.Ready, s_states.Active, s_states.Success, s_states.Ending, s_states.WindDown, s_states.WindDown, s_states.Idle],
            yard.States().Take(8));
    }

    [Theory]
    [InlineData(100, 15, 25)]
    [InlineData(500, 0, 0)]
    public void Its_shockwave_hurts_who_is_close(double distance, double least, double most)
    {
        Yard yard = new();
        yard.Run(0.1);
        yard.Player(new Vector3D(s_place.X + distance, s_place.Y, FloorHeight));
        yard.Fight();
        yard.Until(() => yard.Log<ArcCustomActivationMessage>().Count() == 4, 5);
        if (most == 0)
        {
            Assert.Empty(yard.Shockwaves);
            return;
        }

        Assert.Equal(4, yard.Shockwaves.Count);
        Assert.All(yard.Shockwaves, wave =>
        {
            PlayerDamagePart damage = Assert.Single(wave.Player.Hit.Damage);
            Assert.Equal(ArcDamageType.Blunt, damage.Type);
            Assert.InRange(damage.Amount, least, most);
        });
    }

    [Fact]
    public void Only_the_first_wave_of_a_blast_that_reaches_a_player_pushes_them()
    {
        Assert.NotNull(Blast.Push);
        Yard yard = new();
        yard.Run(0.1);
        yard.Player(new Vector3D(s_place.X + 100, s_place.Y, FloorHeight));
        yard.Fight();
        yard.Until(() => yard.Shockwaves.Count == 8, 12);
        Assert.Equal([true, false, false, false, true, false, false, false], yard.Shockwaves.Select(wave => wave.Player.Push.Counts));
    }

    [Fact]
    public void Its_shockwave_hurts_less_who_is_half_covered()
    {
        CollisionWorld wall = new(Walls());
        ArcExplosion wave = new(0, "Shrapnel", [21], 1, false, "", 0, 0, "", 0, "", [Blast.ShockwaveDamage], Blast.Shockwave, []);
        ArcBlast blast = new(wall, PlayerStartCapsule.Group);
        ArcSensedPlayer player = Sensed(new Vector3D(s_place.X + 150, s_place.Y, FloorHeight));
        double open = Assert.Single(new ArcBlast(null, PlayerStartCapsule.Group).Resolve(wave, s_place, [player], []).Players).Share;
        double half = Assert.Single(blast.Resolve(wave, s_place, [player], []).Players).Share;
        Assert.InRange(half / open, 0.1, 0.9);
    }

    [Theory]
    [InlineData(789, "Thruster_02_C_01")]
    [InlineData(473, "Thruster_02_C_01", "Thruster_02_L_01")]
    [InlineData(276, "Thruster_02_C_01", "Thruster_02_L_01", "Thruster_02_R_01")]
    public void It_slows_down_once_it_lost_two_thrusters(double fastest, params string[] parts)
    {
        Yard yard = new();
        yard.Run(1);
        Assert.All(parts, part => Assert.NotNull(yard.Arcs.Break(yard.Arc, part)));
        yard.Player(new Vector3D(s_place.X + 5000, s_place.Y, FloorHeight));
        yard.Fight();
        double top = 0;
        for (int step = 0; step < 4 / Step; step++)
        {
            yard.Run(Step);
            top = Math.Max(top, Speed(yard.Pose.Velocity));
        }

        Assert.InRange(top, fastest * 0.98, fastest * 1.01);
    }

    [Theory]
    [InlineData(300, 1)]
    [InlineData(1200, 0)]
    public void It_does_not_aim_at_a_target_it_lost_sight_of(double side, int known)
    {
        Yard yard = new(wall: true);
        yard.Run(1);
        yard.Player(new Vector3D(s_place.X + 500, s_place.Y, FloorHeight));
        yard.Fight();
        yard.Until(() => yard.States().Contains(s_states.WindUp), 4);
        yard.Moved(new Vector3D(yard.Pose.Location.X, s_place.Y + side, FloorHeight));
        yard.Until(() => yard.Log<ArcShotMessage>().Any(), 4);
        Assert.Contains(yard.Arcs.DamageEvents, entry => entry.Entry.Contains($"throws shrapnel at {known} players", StringComparison.Ordinal));
    }

    [Fact]
    public void Without_its_weapon_or_destroyed_it_throws_nothing()
    {
        Yard yard = new();
        yard.Run(1);
        yard.Player(new Vector3D(s_place.X + 500, s_place.Y, FloorHeight));
        yard.Fight();
        yard.Until(() => yard.States().Contains(s_states.WindUp), 4);
        Assert.NotNull(yard.Arcs.Break(yard.Arc, "Weapon_01"));
        yard.Run(4);
        Assert.Empty(yard.Log<ArcShotMessage>());
        Assert.False(yard.Arcs.IsWreck(yard.Arc));

        Assert.True(yard.Arcs.Kill(yard.Arc));
        yard.Run(4);
        Assert.True(yard.Arcs.IsWreck(yard.Arc));
        Assert.True(yard.Arcs.WreckAtRest(yard.Arc));
        Assert.Empty(yard.Log<ArcShotMessage>());
        Assert.InRange(yard.Pose.Location.Z, FloorHeight - 45, FloorHeight + Height - 20);
        Assert.Equal(ShredderArc.RootPartId, yard.Arcs.SearchedPartId(yard.Arc));
    }

    [Fact]
    public void Shipped_shredder_profile_has_valid_movement_and_combat_bounds()
    {
        Ares.Common.Game.Enemies.ArcProfile profile = ShippedContent.Value.ArcProfiles[Arcs.Shredder];
        Assert.NotNull(profile.Movement);
        Assert.NotNull(profile.Awareness);
        Assert.NotNull(profile.Damage);
        Assert.True(profile.Movement!.Mass > 0);
        Assert.True(profile.Movement.IdleSpeed > 0);
    }

    [RealDataFact]
    public void At_its_spawners_on_the_dam_it_roams_and_hunts()
    {
        RaidGameData game = TestGameData.Raid;
        CollisionWorld world = new(RealMaps.Trees(game.Map.WorldName));
        GroundNavigation ways = new(game.GroundMeshes[GroundAgents.Humanoid]);
        List<ArcSensedPlayer> players = [];
        int bullets = 0;
        WorldArcs arcs = new ArcYard { Game = game, Collision = world, Ways = game.GroundPaths(), Players = () => players, BulletLanded = _ => bullets++ }.Build();

        (int frame, int seen, int roamed, int hunts, int hunted) = (0, 0, 0, 0, 0);
        foreach (ArcSpawner spawner in game.ArcSpawners.Where(spawner => spawner.EnemyTypes.Contains(Arcs.Shredder.EnemyType)))
        {
            if (ways.Nearest(spawner.Location, 300) is not { } home)
            {
                continue;
            }

            seen++;
            WorldArc shredder = arcs.Spawn(Arcs.Shredder, home with { Z = home.Z + Height }, default)!;
            Run(60);
            Vector3D at = arcs.Pose(shredder).Location;
            Assert.False(arcs.All[shredder.Index].Destroyed);
            roamed += ArcRoutes.Distance(home, at) > 200 ? 1 : 0;
            Vector3D[] near = [.. new Vector3D[] { new(2000, 0, 0), new(0, 2000, 0), new(-2000, 0, 0), new(0, -2000, 0) }
                .Select(offset => ways.Nearest(new Vector3D(at.X + offset.X, at.Y + offset.Y, at.Z), 500)).OfType<Vector3D>()
                .Where(place => ways.Find(at with { Z = at.Z - Height }, place) is [.., var last] && ArcRoutes.Distance(last, place) < 50)];
            if (near.Length == 0)
            {
                continue;
            }

            hunts++;
            players.Add(Sensed(near[0]));
            Assert.True(arcs.ForceAlertness(shredder, new ArcForcedAlertness(ArcAiState.Combat, Target)));
            Run(20);
            int thrown = arcs.FireLog(shredder).Since(0).OfType<ArcCustomActivationMessage>().Count();
            hunted += thrown > 0 ? 1 : 0;
            players.Clear();
            arcs.Kill(shredder);
            TestContext.Current.TestOutputHelper?.WriteLine($"{spawner.Label}: went {ArcRoutes.Distance(home, at) / 100:0} m, threw {thrown} waves");
        }

        TestContext.Current.TestOutputHelper?.WriteLine($"{seen} seen, {roamed} roamed, {hunted} of {hunts} threw at their target, {bullets} fragments hit");
        Assert.True(seen >= 8 && roamed >= seen - 1 && hunts >= 5 && hunted >= hunts - 1 && bullets > 30);
        return;

        void Run(double seconds)
        {
            for (int end = frame + (int)(seconds / Step); frame < end; frame++)
            {
                arcs.Advance(frame * Step);
            }
        }
    }

    private static double Speed(Vector3D velocity) => ArcRoutes.Distance(default, velocity);

    // How far from upright it is, in degrees.
    private static double Lean(ArcPose pose) => Math.Acos(Math.Clamp(Math.Cos(pose.Pitch) * Math.Cos(pose.Roll), -1, 1)) * 180 / Math.PI;

    private static ArcSensedPlayer Sensed(Vector3D feet) =>
        new(Target, feet, default, CharacterStance.Stand, false, LocoMode.Still, null) { Status = PlayerStateStatus.Alive };

    // A floor with a knee-high wall right in front of the place it stands.
    private static MapCollision Walls()
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Wall.SM_Wall", boxes: [SyntheticMaps.Box(new Vector3(5, 500, 40))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex }), cell,
            SyntheticMaps.At((float)s_place.X + 75, (float)s_place.Y, (float)FloorHeight + 40), CollisionChannelMask.Of(ArcExplosionDefaults.OcclusionTraceChannel));
        return builder.Build();
    }

    // A large floor with a Shredder on it, the raid clock advanced a frame at a time.
    private sealed class Yard
    {
        private int _frame;

        public Yard(bool step = false, bool cracked = false, bool wall = false)
        {
            Arcs = new ArcYard
            {
                Collision = cracked ? Cracked() : Floor(step, wall),
                Players = () => Players,
                BlastLanded = Shockwaves.Add,
                BulletLanded = Bullets.Add,
            }.Build();
            Arc = Arcs.Spawn(Structs.Game.Enemies.Arcs.Shredder, s_place, default)!;
        }

        public WorldArcs Arcs { get; }

        public WorldArc Arc { get; }

        private List<ArcSensedPlayer> Players { get; } = [];

        public List<ArcBlastLanding> Shockwaves { get; } = [];

        public List<ArcBulletHit> Bullets { get; } = [];

        public double Now => _frame * Step;

        public ArcPose Pose => Arcs.Pose(Arc);

        public ArcAnimationPlayMode Mode(int animation) => ArcAnimations.Read(Arcs.State(Arc)[ShredderArc.AnimationsSlot].Value).Animations[animation].PlayMode;

        public void Fight() => Assert.True(Arcs.ForceAlertness(Arc, new ArcForcedAlertness(ArcAiState.Combat, Target)));

        public void Player(Vector3D feet) => Players.Add(Sensed(feet));

        public void Moved(Vector3D feet) => Players[0] = Sensed(feet);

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

        // Two floors 3 cm apart, with a wall beside the way over the crack.
        private static CollisionWorld Cracked()
        {
            MapCollisionBuilder builder = SyntheticMaps.Builder();
            int cell = builder.AddCell("/Game/Cell", []);
            int slab = builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Floor.SM_Floor", boxes: [SyntheticMaps.Box(new Vector3(20000, 20000, 10))]));
            int wall = builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Wall.SM_Wall", boxes: [SyntheticMaps.Box(new Vector3(500, 10, 200))]));
            PlacementFlags blocks = CollisionChannelMask.Of(GameCollisionChannels.Minion);
            builder.AddPlacement(slab, cell, SyntheticMaps.At((float)s_place.X - 19500, (float)s_place.Y, (float)FloorHeight - 10), blocks);
            builder.AddPlacement(slab, cell, SyntheticMaps.At((float)s_place.X + 20503, (float)s_place.Y, (float)FloorHeight - 10), blocks);
            builder.AddPlacement(wall, cell, SyntheticMaps.At((float)s_place.X + 600, (float)s_place.Y + 90, (float)FloorHeight + 200), blocks);
            return new CollisionWorld(builder.Build());
        }

        // With a wall: one it does not see through, 9 m to its side.
        private static CollisionWorld Floor(bool step, bool wall)
        {
            MapCollisionBuilder builder = SyntheticMaps.Builder();
            int cell = builder.AddCell("/Game/Cell", []);
            int slab = builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Floor.SM_Floor", boxes: [SyntheticMaps.Box(new Vector3(20000, 20000, 10))]));
            PlacementFlags blocks = CollisionChannelMask.Of(GameCollisionChannels.Minion);
            builder.AddPlacement(slab, cell, SyntheticMaps.At((float)s_place.X, (float)s_place.Y, (float)FloorHeight - 10), blocks);
            if (wall)
            {
                int side = builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Wall.SM_Wall", boxes: [SyntheticMaps.Box(new Vector3(3000, 10, 400))]));
                builder.AddPlacement(side, cell, SyntheticMaps.At((float)s_place.X, (float)s_place.Y + 900, (float)FloorHeight + 400),
                    CollisionChannelMask.Of(GameCollisionChannels.AiVisibility));
            }

            if (step)
            {
                builder.AddPlacement(slab, cell, SyntheticMaps.At((float)s_place.X + 20500, (float)s_place.Y, (float)(FloorHeight + StepUp) - 10), blocks);
            }

            return new CollisionWorld(builder.Build());
        }
    }
}
