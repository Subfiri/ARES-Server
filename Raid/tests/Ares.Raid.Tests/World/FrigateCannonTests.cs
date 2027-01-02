using System.Numerics;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

/// <summary>The Frigate's cannon, hanging upside down high above flat ground, among scripted players.</summary>
public sealed class FrigateCannonTests
{
    private const double Step = 1.0 / 30;
    private const double GroundHeight = 500;
    private const double MountHeight = 5500;

    // How far in front of the cannon a player is about 30 degrees below it.
    private const double Ahead = 8000;

    private static readonly Vector3D s_mount = new(100000, 100000, MountHeight);

    [Fact]
    public void It_marks_every_place_then_shells_each()
    {
        Sky sky = new();
        sky.Player(1, Ahead);
        sky.Run(20);

        ArcTargetEventMessage[] warnings = [.. sky.Events(CapabilityTargetEventType.Warning).Take(16)];
        ArcTargetEventMessage[] shots = [.. sky.Events(CapabilityTargetEventType.Shot)];
        Assert.Equal(16, warnings.Length);
        Assert.Equal(warnings.Select(warning => warning.Location), shots.Select(shot => shot.Location));

        // The marks come 0.25 s apart. The first shell comes 1.75 s after the last; the others 0.35 s apart, and 0.5 s for a new row.
        ArcWarningsOverMessage over = Assert.Single(sky.Messages.OfType<ArcWarningsOverMessage>());
        Assert.Equal(warnings[^1].Time, over.Time);
        Assert.All(warnings.Zip(warnings.Skip(1)), pair => Assert.InRange(pair.Second.Time - pair.First.Time, 0.25 - Step, 0.25 + Step));
        Assert.InRange(shots[0].Time - over.Time, 1.75 - Step, 1.75 + Step);
        Assert.All(Enumerable.Range(1, 15), shot =>
            Assert.InRange(shots[shot].Time - shots[shot - 1].Time, (shot % 4 == 0 ? 0.5 : 0.35) - Step, (shot % 4 == 0 ? 0.5 : 0.35) + Step));
    }

    [Fact]
    public void The_places_lie_in_a_grid_around_the_player_on_the_ground()
    {
        Sky sky = new();
        sky.Player(1, Ahead);
        sky.Run(5);

        Vector3D[] places = [.. sky.Events(CapabilityTargetEventType.Warning).Select(warning => warning.Location!.Value)];
        Assert.All(places, place => Assert.InRange(place.Z, GroundHeight - 1, GroundHeight + 1));

        // Four rows of four, 16 m apart, each place up to 0.96 m off; the middle at most 5 m from the player. Away from the
        // cannon row by row, and along a row there and back.
        Vector3D centre = Assert.Single(sky.Messages.OfType<ArcEffectCentreMessage>()).Location;
        Assert.InRange(Flat(centre, s_mount with { X = s_mount.X + Ahead }), 0, 500 + 96);
        Assert.All(Enumerable.Range(1, 3), row => Assert.InRange(places[4 * row].X - places[(4 * row) - 1].X, 1600 - 500, 1600 + 500));
        Assert.All(Enumerable.Range(0, 16).Where(place => place % 4 != 0), place => Assert.InRange(Flat(places[place], places[place - 1]), 1600 - 280, 1600 + 280));
        Assert.True((places[1].Y - places[0].Y) * (places[5].Y - places[4].Y) < 0);
    }

    [Fact]
    public void The_shells_burst_on_their_places()
    {
        Sky sky = new();
        sky.Player(1, Ahead);
        sky.Run(20);

        WorldMissile[] shells = [.. sky.Shells.Values];
        Vector3D[] places = [.. sky.Events(CapabilityTargetEventType.Shot).Select(shot => shot.Location!.Value)];
        Assert.Equal(16, shells.Length);
        Assert.All(shells.Zip(places), pair =>
        {
            Assert.Equal(MissileKind.Shell, pair.First.Kind);
            Assert.True(pair.First.Exploded);
            Assert.InRange(ArcRoutes.Distance(pair.First.Location, pair.Second), 0, 100);
        });
    }

    [Fact]
    public void A_shell_hurts_who_is_within_eight_metres_of_a_marked_place()
    {
        Sky sky = new();
        sky.Player(1, Ahead);
        sky.Until(() => sky.Messages.OfType<ArcWarningsOverMessage>().Any(), 6);

        // One on a mark, one a few metres beside another, one behind the last row.
        Vector3D[] places = [.. sky.Events(CapabilityTargetEventType.Warning).Select(warning => warning.Location!.Value)];
        sky.Players.Clear();
        sky.Players.AddRange([Sky.At(1, places[5]), Sky.At(2, places[13] with { X = places[13].X + 500 }), Sky.At(3, places[13] with { X = places[13].X + 1000 })]);
        sky.Until(() => sky.Shells.Count == 16, 10);
        sky.Run(3);
        Assert.Equal([1UL, 2UL], sky.Landed.Select(landed => landed.Player.Target));
        Assert.InRange(sky.Landed[0].Player.Share, 0.95, 1);
        Assert.InRange(sky.Landed[1].Player.Share, 0.5, 0.95);
    }

    [Fact]
    public void A_player_who_leaves_the_grid_gets_away()
    {
        Sky sky = new();
        sky.Player(1, Ahead);
        sky.Until(() => sky.Events(CapabilityTargetEventType.Warning).Any(), 2);
        sky.Players.Clear();
        sky.Player(1, Ahead + 6000);
        sky.Run(13);
        Assert.Equal(16, sky.Shells.Count);
        Assert.Empty(sky.Landed);
    }

    /// <summary>It reaches from 15 to 60 degrees below itself and 200 m far; the cannon is 49 m above the middle of a player.</summary>
    /// <param name="ahead">How far ahead of it the player is.</param>
    /// <param name="fires">Whether it fires.</param>
    [Theory]
    [InlineData(2600, false)]
    [InlineData(3000, true)]
    [InlineData(17500, true)]
    [InlineData(18800, false)]
    public void It_reaches_only_so_steep_and_so_far(double ahead, bool fires)
    {
        Sky sky = new();
        sky.Player(1, ahead);
        sky.Run(3);
        Assert.Equal(fires, sky.Events(CapabilityTargetEventType.Warning).Any());
    }

    [Fact]
    public void Only_a_player_who_is_up_and_not_cloaked_draws_its_fire()
    {
        Sky sky = new();
        sky.Player(1, Ahead, player => player with { Status = PlayerStateStatus.Dbno });
        sky.Player(2, Ahead, player => player with { Cloaked = true });
        sky.Player(3, Ahead, player => player with { Covered = true });
        sky.Run(3);
        Assert.Empty(sky.Messages.OfType<ArcTargetEventMessage>());
    }

    [Fact]
    public void A_roof_hides_a_player_until_two_seconds_after_they_left_it()
    {
        Sky sky = new(roofAt: Ahead);
        sky.Player(1, Ahead);
        sky.Run(5);
        Assert.Empty(sky.Messages.OfType<ArcTargetEventMessage>());

        sky.Players.Clear();
        sky.Player(1, Ahead + 4000);
        double left = sky.Now;
        sky.Until(() => sky.Events(CapabilityTargetEventType.Warning).Any(), 4);
        Assert.InRange(sky.Now - left, 1.5, 2.7);
    }

    [Fact]
    public void It_fires_at_the_most_players_who_are_together()
    {
        Sky sky = new();
        sky.Player(1, 5000);
        sky.Player(2, 14000);
        sky.Player(3, 14500);
        sky.Run(5);
        Assert.InRange(Flat(Assert.Single(sky.Messages.OfType<ArcEffectCentreMessage>()).Location, s_mount with { X = s_mount.X + 14250 }), 0, 600);
    }

    [Fact]
    public void Its_barrels_take_turns_and_each_kicks()
    {
        Sky sky = new();
        sky.Player(1, Ahead);
        sky.Until(() => sky.Shells.Count == 4, 12);

        // There is one on each side of the way the gun points.
        double[] sides = [.. sky.Shells.Values.Select(Side)];
        Assert.True(sides[0] * sides[1] < 0 && sides[1] * sides[2] < 0 && sides[2] * sides[3] < 0);
        IReadOnlyList<ArcAnimation> played = sky.Animations;
        Assert.Equal((ArcAnimationPlayMode.Forward, ArcAnimationPlayMode.Forward, ArcAnimationPlayMode.Forward),
            (played[FrigateCannonArc.FireLeftAnimation].PlayMode, played[FrigateCannonArc.FireRightAnimation].PlayMode, played[FrigateCannonArc.EmergeAnimation].PlayMode));
        Assert.Equal(played[FrigateCannonArc.FireLeftAnimation].RestartCounter, played[FrigateCannonArc.FireRightAnimation].RestartCounter);
    }

    [Fact]
    public void A_broken_barrel_leaves_its_shots_to_the_other_and_both_leave_none()
    {
        Sky one = new();
        Assert.NotNull(one.Arcs.Break(one.Arc, "Barrel_L"));
        one.Player(1, Ahead);
        one.Until(() => one.Shells.Count == 4, 12);
        double[] sides = [.. one.Shells.Values.Select(Side)];
        Assert.All(sides, side => Assert.True(side * sides[0] > 0));

        Sky none = new();
        Assert.NotNull(none.Arcs.Break(none.Arc, "Barrel_L"));
        Assert.NotNull(none.Arcs.Break(none.Arc, "Barrel_R"));
        none.Player(1, Ahead);
        none.Run(15);
        Assert.Empty(none.Shells);
    }

    [Fact]
    public void Its_gun_follows_the_place_it_fires_at_next()
    {
        Sky sky = new();
        sky.Run(1);
        Assert.Empty(sky.Aim.Guns);

        sky.Player(1, Ahead);
        sky.Until(() => sky.Events(CapabilityTargetEventType.Warning).Any(), 2);
        ArcGunAim aim = Assert.Single(sky.Aim.Guns);
        Assert.Equal((FrigateCannonArc.EyePartId, ArcTurretAim.Locked, 0UL), (aim.PartId, aim.Mode, aim.Target));
        Assert.InRange(ArcRoutes.Distance(aim.AimPoint, sky.Events(CapabilityTargetEventType.Warning).First().Location!.Value), 0, 1);

        // It turns 25 degrees a second and starts straight ahead, about 30 degrees too high: by the first shot the barrels, which
        // are 2.4 m below the mount before, came down.
        sky.Until(() => sky.Shells.Count > 0, 8);
        Assert.InRange(MountHeight - sky.Shells[0].Muzzle.Z, 600, 1200);
    }

    [Fact]
    public void It_fires_again_after_it_wound_down()
    {
        Sky sky = new();
        sky.Player(1, Ahead);
        sky.Until(() => sky.Messages.OfType<ArcWarningsOverMessage>().Count() == 2, 40);
        double last = sky.Events(CapabilityTargetEventType.Shot).ElementAt(15).Time;
        Assert.InRange(sky.Events(CapabilityTargetEventType.Warning).ElementAt(16).Time - last, 6, 7.5);
    }

    [Fact]
    public void It_hangs_where_it_is_put_and_stays_there()
    {
        Sky sky = new();
        sky.Run(20);
        Assert.Equal(s_mount, sky.Arcs.Pose(sky.Arc).Location);
        Assert.False(sky.Arcs.IsWreck(sky.Arc));
        Assert.Equal(7, sky.Arcs.Health(sky.Arc)!.Model.Parts.Count);
    }

    /// <summary>The ship it hangs from is solid: it sees past it, and its shells get out, at every place of the ship over the Dam.</summary>
    [Fact]
    public void Shipped_frigate_cannon_profile_has_barrage_and_awareness_bounds()
    {
        Ares.Common.Game.Enemies.ArcProfile profile = ShippedContent.Value.ArcProfiles[FrigateCannonArc.Class];
        Assert.NotNull(profile.Awareness);
        Assert.NotNull(profile.Damage);
        Assert.NotNull(profile.Barrage);
    }

    [RealDataFact]
    public void On_the_ship_it_reaches_the_ground_of_the_real_map()
    {
        RequireCannon();
        GameDataSet data = RealGameData.Require();
        MapData dam = data.Map(GameNames.Maps.Dam);
        MapCollision shapes = MapCollisionLoader.LoadArrivals(RealGameData.Directory!, out string? problem) ?? throw new InvalidOperationException(problem);
        CollisionTrees trees = new(RealMaps.Collision(dam.WorldName), shapes);
        Assert.NotEmpty(dam.FrigatePoses);
        Assert.All(dam.FrigatePoses, pose =>
        {
            RoundFrigate frigate = RoundFrigate.Of(data.MapConditions["Frigate"], [pose], dam.CellLevels, 1)!;
            (Vector3D place, Rotator rotation) = frigate.Cannon!.Value;
            CollisionWorld world = new(trees, arrivals: [frigate.Arrival with { Stands = () => true }]);
            Sky sky = new(world, place, rotation);

            // Raiders all around, far from each other, half of them nearer and half farther.
            for (int raider = 0; raider < 16; raider++)
            {
                double turn = raider * Math.PI / 8;
                double away = raider % 2 == 0 ? 9000 : 13000;
                Vector3D over = new(place.X + (Math.Cos(turn) * away), place.Y + (Math.Sin(turn) * away), place.Z - 1000);
                if (world.GroundHeight(over.X, over.Y, over.Z, 30000, CollisionChannelMask.Of(GameCollisionChannels.Minion)) is { } ground)
                {
                    sky.Players.Add(Sky.At((ulong)raider + 1, over with { Z = ground }));
                }
            }

            sky.Until(() => sky.Shells.Count == 16, 20);
            sky.Run(10);
            Assert.All(sky.Shells.Values, shell => Assert.True(shell.Exploded && place.Z - shell.Location.Z > 2000, $"{pose.Actor}: a shell ended {place.Z - shell.Location.Z:0} cm below"));
        });
    }

    private static void RequireCannon()
    {
        if (TestGameData.Raid.ArcBuilds.GetValueOrDefault(FrigateCannonArc.Class)?.Barrage is null)
        {
            Assert.Skip("The game data was extracted before it had the Frigate's cannon");
        }
    }

    // On which side of the way it flies, seen from the mount, a shell was fired: the sign says which.
    private static double Side(WorldMissile shell) =>
        ((shell.Muzzle.X - s_mount.X) * shell.InitialVelocity.Y) - ((shell.Muzzle.Y - s_mount.Y) * shell.InitialVelocity.X);

    private static double Flat(Vector3D one, Vector3D other) => double.Hypot(one.X - other.X, one.Y - other.Y);

    private sealed class Sky
    {
        private int _frame;

        /// <summary>The cannon above flat ground.</summary>
        /// <param name="roofAt">How far ahead of it a roof stands over the ground; none when left out.</param>
        public Sky(double? roofAt = null)
            : this(Map(roofAt), s_mount, new Rotator(0, 0, 180))
        {
        }

        /// <summary>The cannon anywhere.</summary>
        /// <param name="collision">What is around it.</param>
        /// <param name="place">Where it hangs.</param>
        /// <param name="rotation">How it is turned.</param>
        public Sky(CollisionWorld collision, Vector3D place, Rotator rotation)
        {
            RequireCannon();
            Arcs = new ArcYard { Collision = collision, Players = () => Players, BlastLanded = Landed.Add }.Build();
            Arc = Arcs.SpawnMounted(FrigateCannonArc.Class, place, rotation)!;
        }

        public WorldArcs Arcs { get; }

        public WorldArc Arc { get; }

        public List<ArcSensedPlayer> Players { get; } = [];

        public List<ArcBlastLanding> Landed { get; } = [];

        public List<ArcFireMessage> Messages { get; } = [];

        public SortedDictionary<int, WorldMissile> Shells { get; } = [];

        public double Now => _frame * Step;

        public ArcTurretAim Aim => ArcTurretAim.Read(Arcs.State(Arc)[Arc.Class.Blackboard.TurretAimSlot].Value);

        public IReadOnlyList<ArcAnimation> Animations => ArcAnimations.Read(Arcs.State(Arc)[FrigateCannonArc.AnimationsSlot].Value).Animations;

        public IEnumerable<ArcTargetEventMessage> Events(CapabilityTargetEventType type) => Messages.OfType<ArcTargetEventMessage>().Where(message => message.Type == type);

        public void Player(ulong target, double ahead, Func<ArcSensedPlayer, ArcSensedPlayer>? change = null)
        {
            ArcSensedPlayer player = At(target, new Vector3D(s_mount.X + ahead, s_mount.Y, GroundHeight));
            Players.Add(change?.Invoke(player) ?? player);
        }

        /// <summary>A player who stands at a place.</summary>
        public static ArcSensedPlayer At(ulong target, Vector3D feet) =>
            new(target, feet, default, CharacterStance.Stand, false, LocoMode.Still, null) { Status = PlayerStateStatus.Alive };

        public void Run(double seconds) => Until(() => false, seconds, required: false);

        public void Until(Func<bool> done, double seconds, bool required = true)
        {
            for (int end = _frame + (int)Math.Round(seconds / Step); _frame < end;)
            {
                _frame++;
                long before = Arcs.FireLog(Arc).End;
                Arcs.Advance(_frame * Step);
                Messages.AddRange(Arcs.FireLog(Arc).Since(before));
                foreach (WorldMissile shell in Arcs.Missiles)
                {
                    Shells[shell.Number] = shell;
                }

                if (done())
                {
                    return;
                }
            }

            Assert.False(required, $"not reached within {seconds} s");
        }

        private static CollisionWorld Map(double? roofAt)
        {
            MapCollisionBuilder builder = SyntheticMaps.Builder();
            int cell = builder.AddCell("/Game/Cell", []);
            PlacementFlags blocks = CollisionChannelMask.Of(GameCollisionChannels.Minion) | CollisionChannelMask.Of(GameCollisionChannels.AiVisibility)
                | CollisionChannelMask.Of(ArcWeaponDefaults.BulletTraceChannel);
            int ground = builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Ground.SM_Ground", boxes: [SyntheticMaps.Box(new Vector3(60000, 60000, 10))]) with
            {
                TraceFlag = CollisionTraceFlag.SimpleAsComplex,
            });
            builder.AddPlacement(ground, cell, SyntheticMaps.At(s_mount.X, s_mount.Y, GroundHeight - 10), blocks);
            if (roofAt is not { } ahead)
            {
                return new CollisionWorld(builder.Build());
            }

            int roof = builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Roof.SM_Roof", boxes: [SyntheticMaps.Box(new Vector3(600, 600, 10))]));
            builder.AddPlacement(roof, cell, SyntheticMaps.At(s_mount.X + ahead, s_mount.Y, GroundHeight + 400), blocks);
            return new CollisionWorld(builder.Build());
        }
    }
}
