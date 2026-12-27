using System.Numerics;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

/// <summary>A Fireball on a floor with a scripted player, through the raid's ARCs.</summary>
public sealed class FireballTests
{
    private const double Step = 1.0 / 30;
    private const ulong Target = 0x5151;
    private const double FloorHeight = 500;

    private static readonly Vector3D s_place = new(100000, 100000, FloorHeight + 100);
    private static readonly Vector3D s_feet = new(101500, 100000, FloorHeight);

    [Fact]
    public void It_drops_to_the_floor_and_notices_a_player_near_it()
    {
        Yard yard = new();
        yard.Run(2);
        Assert.InRange(yard.Pose.Location.Z, FloorHeight + 25, FloorHeight + 50);

        yard.Player(yard.Pose.Location with { X = yard.Pose.Location.X + 400, Z = FloorHeight });
        yard.Until(() => yard.Arcs.Perception(yard.Arc).Alertness == ArcAiState.Combat, 10);
    }

    [Fact]
    public void It_rolls_up_to_its_target_opens_and_burns_it()
    {
        Yard yard = new();
        yard.Player(s_feet);
        yard.Fight();
        yard.Until(() => yard.Animations[FireballArc.WeaponsAnimation].PlayMode == ArcAnimationPlayMode.Forward, 15);
        Assert.InRange(ArcRoutes.Distance(yard.Pose.Location, s_feet), 0, 500);

        yard.Until(() => yard.Landed > 0, 5);
        TurretStates states = Arcs.Fireball.Flamethrower!.Patterns[0].States;
        Assert.Equal([states.Windup, states.Ready, states.Shot, states.Wait, states.PatternEnd], yard.States().Take(5));
    }

    [Fact]
    public void Its_flame_ends_once_its_target_is_out_of_range()
    {
        Yard yard = new();
        yard.Player(s_feet);
        yard.Fight();
        yard.Until(() => yard.Landed > 0, 20);

        yard.Players.Clear();
        yard.Player(s_feet with { X = s_feet.X + 1500 });
        yard.Run(2);
        int landed = yard.Landed;
        yard.Run(0.5);
        Assert.Equal(landed, yard.Landed);
        Assert.Contains(Arcs.Fireball.Flamethrower!.Patterns[0].States.Idle, yard.States());
    }

    [Fact]
    public void Its_flame_does_not_reach_behind_a_wall()
    {
        Yard yard = new(s_feet.X - 120);
        yard.Player(s_feet);
        yard.Fight();
        yard.Until(() => yard.States().Contains(Arcs.Fireball.Flamethrower!.Patterns[0].States.PatternEnd), 25);
        Assert.InRange(yard.Pose.Location.X, s_feet.X - 500, s_feet.X - 120);
        Assert.Equal(0, yard.Landed);
    }

    [Fact]
    public void Destroyed_it_closes_stops_burning_and_leaves_its_wreck()
    {
        Yard yard = new();
        yard.Player(s_feet);
        yard.Fight();
        yard.Until(() => yard.Landed > 0, 20);

        Assert.Equal(FireballArc.FramePartId, yard.Arcs.Break(yard.Arc, "Frame_01"));
        yard.Run(0.2);
        int landed = yard.Landed;
        yard.Run(2);
        Assert.Equal(landed, yard.Landed);
        Assert.Equal(ArcAnimationPlayMode.Backward, yard.Animations[FireballArc.WeaponsAnimation].PlayMode);
        Assert.Equal([FireballArc.RootPartId, FireballArc.CenterAxisPartId, FireballArc.LeftArmPartId, FireballArc.RightArmPartId],
            yard.Arcs.Health(yard.Arc)!.Debris.Entries.Select(entry => entry.Id & 0xFF).Order().ToArray());
    }

    [Fact]
    public void Destroyed_it_leaves_fire_on_the_ground_that_spreads_and_goes_out()
    {
        Yard yard = new();
        yard.Run(2);
        Assert.Empty(yard.Arcs.Fires);
        Vector3D died = yard.Pose.Location;
        yard.Arcs.Break(yard.Arc, "Frame_01");
        yard.Run(4.9);

        WorldFirePatch patch = Assert.IsType<WorldFirePatch>(Assert.Single(yard.Arcs.Fires));
        Assert.Equal((yard.Arc, died), (patch.Arc, patch.Location));
        Assert.InRange(patch.Flames.Count, 10, ArcFirePatches.MaxFlames);
        Assert.InRange(ArcRoutes.Distance(patch.Flames[0], died), 0, 60);
        Assert.All(patch.Flames, flame =>
        {
            Assert.InRange(flame.Z, FloorHeight + 20, FloorHeight + 30);
            Assert.InRange(ArcRoutes.Distance(flame, died), 0, 900);
            Assert.All(patch.Flames.Where(other => other != flame), other => Assert.True(ArcRoutes.Distance(flame, other) >= ArcFirePatches.Spacing));
        });

        yard.Run(0.2);
        Assert.Empty(yard.Arcs.Fires);
    }

    [Fact]
    public void Its_fire_burns_those_in_it_twice_a_second_and_no_one_else()
    {
        Yard yard = new();
        yard.Run(2);
        yard.Arcs.Break(yard.Arc, "Frame_01");
        Vector3D feet = yard.Pose.Location with { Z = FloorHeight };
        yard.Player(feet with { X = feet.X + 3000 });
        yard.Run(1);
        Assert.Empty(yard.Burned);

        yard.Players.Clear();
        yard.Player(feet);
        yard.Run(5);
        Assert.Equal(7, yard.Burned.Count);
        Assert.All(yard.Burned, hit => Assert.InRange(ArcRoutes.Distance(hit.Impact, feet), 0, 200));
    }

    [Fact]
    public void Its_fire_spreads_the_same_way_however_often_the_raid_advances()
    {
        Assert.Equal(Spread(1), Spread(7));
        return;

        static Vector3D[] Spread(int frames)
        {
            Yard yard = new();
            yard.Run(2);
            yard.Arcs.Break(yard.Arc, "Frame_01");
            WorldFirePatch patch = Assert.IsType<WorldFirePatch>(Assert.Single(yard.Arcs.Fires));
            yard.Skip(140, frames);
            return [.. patch.Flames];
        }
    }

    // A large floor with a Fireball above it, the raid clock advanced a frame at a time.
    private sealed class Yard
    {
        private int _frame;

        public Yard(double? wall = null)
        {
            Arcs = new ArcYard { Collision = Floor(wall), Players = () => Players, FlameLanded = _ => Landed++, GroundFireLanded = Burned.Add }.Build();
            Arc = Arcs.Spawn(Structs.Game.Enemies.Arcs.Fireball, s_place, default)!;
        }

        public WorldArcs Arcs { get; }

        public WorldArc Arc { get; }

        public List<ArcSensedPlayer> Players { get; } = [];

        public int Landed { get; private set; }

        public List<ArcGroundFireHit> Burned { get; } = [];

        public ArcPose Pose => Arcs.Pose(Arc);

        public IReadOnlyList<ArcAnimation> Animations => ArcAnimations.Read(Arcs.State(Arc)[FireballArc.AnimationsSlot].Value).Animations;

        public void Fight() => Assert.True(Arcs.ForceAlertness(Arc, new ArcForcedAlertness(ArcAiState.Combat, Target)));

        public void Player(Vector3D feet) =>
            Players.Add(new ArcSensedPlayer(Target, feet, default, CharacterStance.Stand, false, LocoMode.Still, null) { Status = PlayerStateStatus.Alive });

        public IEnumerable<CapabilityStatePath> States() =>
            Arcs.FireLog(Arc).Since(0).OfType<ArcCapabilityStatesMessage>().SelectMany(message => message.States.Select(state => state.State));

        public void Run(double seconds) => Until(() => false, seconds, required: false);

        public void Skip(int frames, int atOnce)
        {
            for (int end = _frame + frames; _frame < end;)
            {
                _frame = Math.Min(_frame + atOnce, end);
                Arcs.Advance(_frame * Step);
            }
        }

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

        private static CollisionWorld Floor(double? wall)
        {
            MapCollisionBuilder builder = SyntheticMaps.Builder();
            int cell = builder.AddCell("/Game/Cell", []);
            builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Floor.SM_Floor", boxes: [SyntheticMaps.Box(new Vector3(20000, 20000, 10))])), cell,
                SyntheticMaps.At(s_place.X, s_place.Y, FloorHeight - 10), CollisionChannelMask.Of(GameCollisionChannels.Minion));
            if (wall is { } x)
            {
                builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Wall.SM_Wall", boxes: [SyntheticMaps.Box(new Vector3(10, 20000, 1000))])), cell,
                    SyntheticMaps.At(x, s_place.Y, FloorHeight),
                    CollisionChannelMask.Of(GameCollisionChannels.Minion) | CollisionChannelMask.Of(GameCollisionChannels.AiTraceProjectile));
            }

            return new CollisionWorld(builder.Build());
        }
    }
}
