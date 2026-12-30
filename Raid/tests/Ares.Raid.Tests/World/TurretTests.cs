using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Physics;

namespace Ares.Raid.Tests.World;

/// <summary>A Turret or a Sentinel standing in a hall with a floor and a ceiling, among scripted players, through the raid's ARCs.</summary>
public sealed class TurretTests
{
    private const double Step = 1.0 / 30;
    private const ulong Target = 0x5151;
    private const double FloorHeight = 500;
    private const double CeilingHeight = 1500;

    private static readonly Vector3D s_place = new(100000, 100000, FloorHeight);
    private static readonly Vector3D s_feet = new(102000, 100000, FloorHeight);
    private static readonly ArcPost s_ceiling = new(s_place with { Z = CeilingHeight - 80 }, new Rotator(0, 0, 180),
        [new Vector3D(102000, 100000, 600), new Vector3D(100000, 102000, 600), new Vector3D(98000, 100000, 600)], false);

    [Fact]
    public void It_stands_on_the_floor_below_where_it_is_placed()
    {
        Hall hall = new(Arcs.Turret);
        hall.Run(1);

        ArcPose pose = hall.Pose;
        Assert.InRange(pose.Location.Z, FloorHeight - 0.1, FloorHeight + 0.1);
        Assert.False(pose.Flying);
        Assert.Equal(default, pose.Velocity);
    }

    [Fact]
    public void At_a_post_on_the_ceiling_it_hangs_from_it()
    {
        Hall hall = new(Arcs.Turret, s_ceiling);
        hall.Run(1);

        Assert.InRange(hall.Pose.Location.Z, CeilingHeight - 0.1, CeilingHeight + 0.1);
        Assert.InRange(Math.Abs(hall.Arc.Rotation.Roll), 179.9, 180.1);
    }

    [Fact]
    public void Nothing_moves_it()
    {
        Hall hall = new(Arcs.Turret);
        hall.Run(1);
        ArcPose before = hall.Pose;

        Assert.False(hall.Arcs.ApplyBulletHit(hall.Arc, before.Location, new Vector3D(1, 0, 0), ForceMagnitude.VeryHeavy));
        hall.Run(1);
        Assert.Equal(before.Location, hall.Pose.Location);
    }

    [Fact]
    public void Idle_it_looks_at_its_guard_points_there_and_back()
    {
        Hall hall = new(Arcs.Turret, s_ceiling);
        List<Vector3D> looked = [];
        hall.Until(() =>
        {
            ArcGunAim aim = Assert.Single(hall.Aim.Guns);
            Assert.Equal((TurretArc.ArmPartId, ArcTurretAim.Locked, 0UL, 0), (aim.PartId, aim.Mode, aim.Target, aim.UnknownKind));
            if (looked.Count == 0 || looked[^1] != aim.AimPoint)
            {
                looked.Add(aim.AimPoint);
            }

            return looked.Count == 5;
        }, 90);

        IReadOnlyList<Vector3D> guards = s_ceiling.GuardPoints;
        Assert.All(new[] { guards[0], guards[1], guards[2], guards[1], guards[0] }.Zip(looked), pair => Assert.InRange(ArcRoutes.Distance(pair.First, pair.Second), 0, 1));
    }

    [Theory]
    [InlineData(1500, true)]
    [InlineData(-1500, false)]
    [InlineData(5000, false)]
    public void It_notices_a_player_in_front_of_its_gun_within_its_range(double ahead, bool notices)
    {
        // One guard point, straight ahead.
        ArcPost post = new(s_place with { Z = FloorHeight + 50 }, default, [new Vector3D(110000, 100000, FloorHeight + 78)], false);
        Hall hall = new(Arcs.Turret, post);
        hall.Player(s_place with { X = s_place.X + ahead });
        hall.Run(12);

        Assert.Equal(notices, hall.Arcs.Perception(hall.Arc).Alertness == ArcAiState.Combat);
        Assert.Equal(notices, hall.Shots.Count > 0);
    }

    [Fact]
    public void A_turret_fires_burst_after_burst_until_it_loses_its_target()
    {
        Hall hall = new(Arcs.Turret);
        hall.Player(s_feet);
        hall.Fight();
        hall.Run(8);

        // It aims for two seconds, winds up for half of one, then fires every 0.06 s with a few pauses for as long as it sees
        // its target.
        TurretStates states = TurretRifle.States;
        double first = hall.Shots.First().Time;
        Assert.InRange(first, 2.4, 3.2);
        Assert.InRange(hall.Shots.Count(shot => shot.Time < first + 4), 25, 60);
        Assert.Equal([states.Windup, states.Ready, states.Shot], hall.States.Select(state => state.State).Take(3));
        Assert.True(hall.States.Count(state => state.State == states.PatternEnd) >= 2);
        Assert.DoesNotContain(hall.Events, entry => entry.Event.Type == CapabilityEventType.Stop);
        Assert.True(hall.Landed > 0);

        hall.Players.Clear();
        hall.Forget();
        hall.Run(4);
        Assert.Single(hall.Events, entry => entry.Event.Type == CapabilityEventType.Stop);
        double stopped = hall.Now;
        hall.Run(3);
        Assert.DoesNotContain(hall.Shots, shot => shot.Time > stopped);
    }

    [Fact]
    public void Made_to_fire_a_turret_fires_one_burst_and_calms_down()
    {
        Hall hall = new(Arcs.Turret);
        hall.Player(s_feet);
        hall.Run(0.1);
        Assert.True(hall.Arcs.ForceFire(hall.Arc, hall.Players[0].Target));
        hall.Until(() => hall.Shots.Count > 0, 10);
        hall.Players.Clear();
        hall.Player(s_feet with { X = s_feet.X + 500000 });
        hall.Run(20);
        int fired = hall.Shots.Count;
        hall.Run(20);
        Assert.Equal(fired, hall.Shots.Count);
        Assert.NotEqual(ArcAiState.Combat, hall.Arcs.Perception(hall.Arc).Alertness);
    }

    [Fact]
    public void Its_gun_takes_time_to_turn_to_a_target_behind_it()
    {
        Hall ahead = new(Arcs.Sentinel);
        ahead.Player(s_feet);
        ahead.Fight();
        ahead.Until(() => ahead.Shots.Count > 0, 15);

        Hall behind = new(Arcs.Sentinel);
        behind.Player(s_place with { X = s_place.X - 2000 });
        behind.Fight();
        behind.Until(() => behind.Shots.Count > 0, 15);

        Assert.True(behind.Now > ahead.Now + 0.4, $"{ahead.Now:0.00} s ahead, {behind.Now:0.00} s behind");
        ArcShotMessage shot = behind.Shots.First();
        Assert.True(shot.Velocity.X < 0);
        Assert.InRange(shot.Start.X, s_place.X - 250, s_place.X - 100);
    }

    [Fact]
    public void A_sentinel_fires_single_heavy_shots_far_apart()
    {
        Hall hall = new(Arcs.Sentinel);
        hall.Player(s_place with { X = s_place.X + 9000 });
        hall.Fight();
        hall.Run(25);

        double[] shots = [.. hall.Shots.Select(shot => shot.Time)];
        Assert.InRange(shots.Length, 2, 5);
        Assert.All(shots.Zip(shots.Skip(1)), pair => Assert.True(pair.Second - pair.First >= 5));
        TurretStates states = SentinelRifle.States;
        Assert.Equal([states.Windup, states.Ready, states.Shot, states.Wait, states.PatternEnd, states.Cooldown], hall.States.Select(state => state.State).Take(6));
    }

    [Fact]
    public void A_dead_turret_drops_from_the_ceiling_with_its_arm()
    {
        Hall hall = new(Arcs.Turret, s_ceiling);
        hall.Run(1);
        Assert.Equal(TurretArc.BodyPartId, hall.Arcs.Break(hall.Arc, "Body_01"));

        Assert.True(hall.Arcs.IsWreck(hall.Arc));
        Assert.Equal([TurretArc.BodyPartId, TurretArc.HeadPartId, TurretArc.ArmPartId], hall.Debris.Select(entry => entry.Id & 0xFF));
        Assert.Equal([ArcDebrisEntry.WreckState, 0, ArcDebrisEntry.WreckState], hall.Debris.Select(entry => entry.UnknownState));
        hall.Run(6);
        Assert.InRange(hall.Debris[0].Location.Z, FloorHeight, FloorHeight + 60);
        Assert.InRange(hall.Debris[2].Location.Z, FloorHeight - 20, FloorHeight + 80);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_dead_turret_is_searched_at_its_arm_and_not_at_the_body_it_fell_off(bool ceiling)
    {
        Hall hall = new(Arcs.Turret, ceiling ? s_ceiling : null);
        hall.Run(1);
        Assert.Equal(TurretArc.BodyPartId, hall.Arcs.Break(hall.Arc, "Body_01"));

        // While they fall, and where they lie: the arm lands well away from the body.
        foreach (double seconds in (double[])[0.5, 6])
        {
            hall.Run(seconds);
            Vector3D searched = hall.Arcs.WreckLocation(hall.Arc, 0);
            Vector3D arm = hall.Debris.Single(entry => entry.PartId == TurretArc.ArmPartId).Location;
            Vector3D center = TurretArc.Class.Pieces.Single(piece => piece.PartId == TurretArc.ArmPartId).Body!.Center;
            Assert.Equal(ArcRoutes.Distance(center, default), ArcRoutes.Distance(searched, arm), 0.5);
            Assert.Equal(center, hall.Arcs.WreckSearchPoint(hall.Arc, 0));
        }

        Assert.True(ArcRoutes.Distance(hall.Arcs.WreckLocation(hall.Arc, 0), hall.Arcs.WreckLocation(hall.Arc)) > 100);
    }

    [Fact]
    public void A_dead_sentinel_is_searched_at_its_body()
    {
        Hall hall = new(Arcs.Sentinel);
        hall.Run(1);
        Assert.Equal(SentinelArc.BodyPartId, hall.Arcs.Break(hall.Arc, "Body"));
        hall.Run(3);
        Assert.Equal(hall.Arcs.WreckLocation(hall.Arc), hall.Arcs.WreckLocation(hall.Arc, 0));
        Assert.Equal(SentinelArc.Class.WreckBody!.Center, hall.Arcs.WreckSearchPoint(hall.Arc, 0));
    }

    [Fact]
    public void A_turret_does_not_outlive_its_arm()
    {
        Hall hall = new(Arcs.Turret);
        hall.Run(1);
        Assert.Equal(TurretArc.ArmPartId, hall.Arcs.Break(hall.Arc, "Arm_01"));

        Assert.True(hall.Arcs.IsWreck(hall.Arc));
        Assert.Equal(1, hall.Arcs.DamageCounts.Deaths);
        Assert.Equal([TurretArc.ArmPartId, TurretArc.BodyPartId], hall.Debris.Select(entry => entry.Id & 0xFF));
        Assert.Equal(1, hall.Deaths);
    }

    [Fact]
    public void Shots_at_its_body_kill_a_turret()
    {
        Hall hall = new(Arcs.Turret);
        hall.Run(1);
        ArcHealth health = hall.Arcs.Health(hall.Arc)!;
        Assert.Equal(80, health.FrameHealth);
        for (int shot = 0; shot < 40 && health.Life != ArcLife.Dead; shot++)
        {
            double before = health.FrameHealth;
            hall.Arcs.Shoot(hall.Arc, "Body_01", ArcDamageSamples.FerroI, 1000, hall.Pose.Location, 7);
            Assert.True(health.FrameHealth < before);
        }

        Assert.Equal(ArcLife.Dead, health.Life);
        hall.Player(s_feet);
        hall.Run(5);
        Assert.Empty(hall.Shots);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Rockets_and_fire_hurt_it_too(bool turret)
    {
        Hall hall = new(turret ? Arcs.Turret : Arcs.Sentinel);
        hall.Run(1);
        ArcHealth health = hall.Arcs.Health(hall.Arc)!;
        double whole = health.FrameHealth;
        ArcExplosion explosion = TestGameData.Raid.Data.ArcExplosions.ByClass[Arcs.Pop.Class.Class].Explosions[0];
        Vector3D beside = hall.Pose.Location with { X = hall.Pose.Location.X + 100, Z = hall.Pose.Location.Z + 50 };
        Assert.Single(hall.Arcs.Explode(explosion with { Damage = [explosion.Damage[0] with { Amount = 4 }] }, beside, new RoundShooter(1, 7, Target, s_feet, false), hall.Now)!.Arcs);
        Assert.InRange(health.FrameHealth, 1, whole - 1);
        Assert.Equal(ArcAiState.Combat, hall.Arcs.Perception(hall.Arc).Alertness);

        double blasted = health.FrameHealth;
        Assert.True(hall.Arcs.Ignite(hall.Arc, health.Model.Parts[health.Model.FramePartId].Bone, BurningEffects.IncendiaryRounds, 7, hall.Now));
        hall.Run(1);
        Assert.InRange(health.FrameHealth, 0, blasted - 0.1);
    }

    [Fact]
    public void A_dead_sentinel_on_the_ground_stays_where_it_stood_and_loses_its_head_there()
    {
        Hall hall = new(Arcs.Sentinel);
        hall.Run(1);
        Vector3D stood = hall.Pose.Location;
        Assert.Equal(SentinelArc.BodyPartId, hall.Arcs.Break(hall.Arc, "Body"));

        // Its head is where it sat, and the server's for one frame; then its place stays, but it is the client's.
        Assert.Equal([SentinelArc.BodyPartId, SentinelArc.HeadPartId], hall.Debris.Select(entry => entry.PartId));
        ArcDebrisEntry head = hall.Debris[1];
        Assert.Equal(ArcDebrisEntry.WreckState, head.UnknownState);
        Assert.InRange(head.Location.Z - stood.Z, 100, 160);
        Assert.InRange(ArcRoutes.Distance(head.Location with { Z = stood.Z }, stood), 0, 60);
        hall.Run(3);
        Assert.Equal(head with { UnknownState = ArcDebrisEntry.ClientState }, hall.Debris[1]);
        Assert.InRange(ArcRoutes.Distance(hall.Debris[0].Location, stood), 0, 3);
        Assert.True(hall.Arcs.WreckAtRest(hall.Arc));
    }

    [Fact]
    public void A_dead_sentinel_lets_go_of_the_ceiling_and_is_searched_where_it_lands()
    {
        Hall hall = new(Arcs.Sentinel, s_ceiling);
        hall.Run(1);
        Assert.Equal(SentinelArc.BodyPartId, hall.Arcs.Break(hall.Arc, "Body"));
        Assert.InRange(hall.Debris[1].Location.Z, CeilingHeight - 160, CeilingHeight - 60);
        hall.Run(6);

        Assert.InRange(hall.Debris[0].Location.Z, FloorHeight, FloorHeight + 60);
        Assert.Equal(hall.Debris[0].Location, hall.Arcs.WreckLocation(hall.Arc, 0));
        Assert.True(hall.Arcs.WreckAtRest(hall.Arc));
    }

    // The hall with one ARC in it, the raid clock advanced a frame at a time.
    private sealed class Hall
    {
        private int _frame;

        public Hall(ArcClass arc, ArcPost? post = null)
        {
            CollisionWorld map = Map();
            Arcs = new ArcYard
            {
                Collision = map,
                Players = () => Players,
                BulletLanded = _ => Landed++,
                Damaged = taken => Deaths += taken.Destroyed ? 1 : 0,
            }.Build();
            if (post is null)
            {
                Arc = Arcs.Spawn(arc, s_place with { Z = FloorHeight + 90 }, default)!;
                return;
            }

            ArcSpawner spawner = new("Hall", "Hall", "BP_Hall", s_place with { X = s_place.X + 9000 }, 0, "None", [arc.EnemyType], [], 1000, 0) { Posts = [post] };
            Arc = Arcs.Spawn(arc, spawner, [], TestGameData.Arc(arc).Profile.Movement!, map, 1)!;
        }

        public WorldArcs Arcs { get; }

        public WorldArc Arc { get; }

        public List<ArcSensedPlayer> Players { get; } = [];

        public int Landed { get; private set; }

        public int Deaths { get; private set; }

        public double Now => _frame * Step;

        public ArcPose Pose => Arcs.Pose(Arc);

        public ArcTurretAim Aim => ArcTurretAim.Read(Arcs.State(Arc)[Arc.Class.Blackboard.TurretAimSlot].Value);

        public IReadOnlyList<ArcDebrisEntry> Debris => Arcs.Health(Arc)!.Debris.Entries;

        public List<ArcShotMessage> Shots { get; } = [];

        public List<ArcCapabilityEventMessage> Events { get; } = [];

        public List<(double Time, CapabilityStatePath State)> States { get; } = [];

        public void Player(Vector3D feet) =>
            Players.Add(new ArcSensedPlayer(Target, feet, default, CharacterStance.Stand, false, LocoMode.Still, null) { Status = PlayerStateStatus.Alive });

        public void Fight() => Assert.True(Arcs.ForceAlertness(Arc, new ArcForcedAlertness(ArcAiState.Combat, Target)));

        public void Forget() => Assert.True(Arcs.ForceAlertness(Arc, null));

        public void Run(double seconds) => Until(() => false, seconds, required: false);

        public void Until(Func<bool> done, double seconds, bool required = true)
        {
            for (int end = _frame + (int)Math.Round(seconds / Step); _frame < end;)
            {
                _frame++;
                long before = Arcs.FireLog(Arc).End;
                Arcs.Advance(_frame * Step);
                foreach (ArcFireMessage message in Arcs.FireLog(Arc).Since(before))
                {
                    switch (message)
                    {
                        case ArcShotMessage shot:
                            Shots.Add(shot);
                            break;
                        case ArcCapabilityEventMessage happened:
                            Events.Add(happened);
                            break;
                        case ArcCapabilityStatesMessage changed:
                            States.AddRange(changed.States.Select(state => (changed.Time, state.State)));
                            break;
                    }
                }

                if (done())
                {
                    return;
                }
            }

            Assert.False(required, $"not reached within {seconds} s");
        }

        private static CollisionWorld Map()
        {
            MapCollisionBuilder builder = SyntheticMaps.Builder();
            int cell = builder.AddCell("/Game/Cell", []);
            int slab = builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Slab.SM_Slab", boxes: [SyntheticMaps.Box(new Vector3(20000, 20000, 10))]));
            foreach (double height in (double[])[FloorHeight - 10, CeilingHeight + 10])
            {
                builder.AddPlacement(slab, cell, SyntheticMaps.At(s_place.X, s_place.Y, height), CollisionChannelMask.Of(GameCollisionChannels.Minion));
            }

            return new CollisionWorld(builder.Build());
        }
    }
}
