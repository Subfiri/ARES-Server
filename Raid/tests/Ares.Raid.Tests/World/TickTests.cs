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

/// <summary>A Tick on a floor, with or without a ceiling above it, and a scripted player, through the raid's ARCs.</summary>
public sealed class TickTests
{
    private const double Step = 1.0 / 30;
    private const ulong Target = 0x5151;
    private const double FloorHeight = 500;
    private const double CeilingHeight = FloorHeight + 450;

    private static readonly Vector3D s_place = new(100000, 100000, FloorHeight + 60);
    private static readonly Vector3D s_feet = new(100800, 100000, FloorHeight);
    private static readonly ArcCrawler s_abilities = Arcs.Tick.Crawler!;

    [Fact]
    public void It_climbs_to_the_ceiling_hangs_there_upside_down_and_sleeps()
    {
        Yard yard = new(ceiling: true);
        yard.Run(1.0 / 30);
        Assert.Equal(FloorHeight + 25, yard.Pose.Location.Z, 1);

        yard.Until(() => yard.Sleeps, 15);
        yard.Until(() => yard.States(s_abilities.Climb).Contains(s_abilities.Climb.States.Idle), 6);
        Assert.Equal(CeilingHeight - 25, yard.Pose.Location.Z, 1);
        Assert.Equal(180, Math.Abs(yard.Pose.Roll * 180 / Math.PI) + Math.Abs(yard.Pose.Pitch * 180 / Math.PI), 1);
        AbilityStates states = s_abilities.Climb.States;
        Assert.Equal([states.WindUp, states.Ready, states.Active, states.Success, states.Ending, states.WindDown, states.WindDown, states.Idle], yard.States(s_abilities.Climb));
        ArcSurfaceTransform shown = ArcSurfaceTransform.Read(yard.Arcs.State(yard.Arc)[TickArc.TransformSlot].Value);
        Assert.InRange(shown.Pull.Z, 390, 410);

        // What it told clients of is over, though it sleeps.
        int told = yard.Log<ArcFireMessage>().Count();
        yard.Run(8);
        Assert.Equal(told, yard.Log<ArcFireMessage>().Count());
    }

    [Fact]
    public void Without_a_ceiling_it_roams_on_the_floor()
    {
        Yard yard = new(ceiling: false);
        Assert.True(yard.Arcs.ForceAlertness(yard.Arc, new ArcForcedAlertness(ArcAiState.Idle, 0)));
        double farthest = 0;
        yard.Until(() => (farthest = Math.Max(farthest, ArcRoutes.Distance(yard.Pose.Location, s_place))) > 200, 40);
        Assert.Equal(FloorHeight + 25, yard.Pose.Location.Z, 1);
        Assert.Empty(yard.Log<ArcFireMessage>());
    }

    [Fact]
    public void It_notices_a_player_from_its_ceiling_and_jumps_at_them_after_its_warning()
    {
        Yard yard = new(ceiling: true) { Refuses = true };
        yard.Until(() => yard.Sleeps, 15);
        yard.Player(s_feet);
        yard.Until(() => yard.Arcs.Perception(yard.Arc).Alertness == ArcAiState.Combat, 15);
        yard.Until(() => yard.States(s_abilities.Jump).Any(), 3);
        double warned = yard.Now;
        Assert.Equal(CeilingHeight - 25, yard.Pose.Location.Z, 1);

        yard.Until(() => yard.States(s_abilities.Jump).Contains(s_abilities.Jump.States.Active), 3);
        Assert.InRange(yard.Now - warned, 1.7, 1.85);
        yard.Until(() => yard.Pose.Location.Z < FloorHeight + 60, 2);
        Assert.InRange(yard.Now - warned, 2, 3.2);
        Assert.InRange(ArcRoutes.Distance(yard.Pose.Location, s_feet), 0, 200);
        CapabilityEvent start = yard.Log<ArcCapabilityEventMessage>().First(told => told.Event.CapabilityId == s_abilities.Jump.CapabilityId).Event;
        Assert.Equal((CapabilityEventType.Start, Target, s_feet), (start.Type, start.Target, start.Location));
    }

    [Fact]
    public void Its_clients_know_it_clings_crouches_jumps_and_holds_on_at_the_moments_it_does()
    {
        Yard yard = new(ceiling: true);
        List<(ArcStatuses Statuses, double At)> shown = [(ArcStatuses.None, 0)];
        AbilityStates jump = s_abilities.Jump.States;
        yard.Until(() => Note() && yard.Sleeps, 15);
        Assert.Equal([ArcStatuses.None, ArcStatuses.WallGrabbing], shown.Select(static each => each.Statuses));

        yard.Player(s_feet);
        yard.Until(() => Note() && yard.Log<ArcCapabilityEventMessage>().Any(told => told.Event.CapabilityId == s_abilities.Jump.CapabilityId), 15);
        Assert.Equal((ArcStatuses.WallGrabbing | ArcStatuses.JumpBehavior, yard.Now), shown[^1]);
        yard.Until(() => Note() && yard.States(s_abilities.Jump).Contains(jump.Active), 3);
        Assert.Equal((ArcStatuses.JumpBehavior | ArcStatuses.Jumping, yard.Now), shown[^1]);
        yard.Until(() => Note() && yard.Arcs.HeldBy(yard.Arc) == Target, 5);
        Assert.Equal((true, yard.Now), (shown[^1].Statuses.HasFlag(ArcStatuses.Grabbing), shown[^1].At));
        yard.Run(2);
        Assert.Equal(ArcStatuses.Grabbing, yard.Arcs.Statuses(yard.Arc, yard.Now));

        Assert.True(yard.Arcs.Kill(yard.Arc));
        Assert.Equal(ArcStatuses.None, yard.Arcs.Statuses(yard.Arc, yard.Now));
        return;

        bool Note()
        {
            ArcStatuses now = yard.Arcs.Statuses(yard.Arc, yard.Now);
            if (now != shown[^1].Statuses)
            {
                shown.Add((now, yard.Now));
            }

            return true;
        }
    }

    [Fact]
    public void A_jump_that_reaches_no_one_is_over_for_its_clients_once_it_winds_down()
    {
        Yard yard = new(ceiling: false) { Refuses = true };
        yard.Player(s_feet);
        yard.Fight();
        yard.Until(() => yard.States(s_abilities.Jump).Contains(s_abilities.Jump.States.Active), 5);
        Assert.Equal(ArcStatuses.JumpBehavior | ArcStatuses.Jumping, yard.Arcs.Statuses(yard.Arc, yard.Now));
        yard.Until(() => yard.States(s_abilities.Jump).Intersect([s_abilities.Jump.States.WindDown, s_abilities.Jump.States.WindDownFailed]).Any(), 5);
        Assert.Equal(ArcStatuses.None, yard.Arcs.Statuses(yard.Arc, yard.Now));
    }

    [Fact]
    public void It_goes_after_its_target_on_the_ground_and_jumps_again_only_once_it_wound_down()
    {
        Yard yard = new(ceiling: false) { Refuses = true };
        yard.Player(s_feet with { X = s_feet.X + 1000 });
        yard.Fight();
        yard.Until(() => yard.Count(s_abilities.Jump, s_abilities.Jump.States.Active) == 1, 5);
        double first = yard.Now;
        yard.Until(() => yard.Count(s_abilities.Jump, s_abilities.Jump.States.Active) == 2, 15);
        Assert.InRange(yard.Now - first, 6.2, 9);
        Assert.InRange(ArcRoutes.Distance(yard.Pose.Location, yard.Players[0].Location), 0, 300);
    }

    [Fact]
    public void It_holds_on_to_whom_it_reaches_bites_and_moves_with_them_until_it_is_shaken_off()
    {
        Yard yard = new(ceiling: true);
        yard.Player(s_feet);
        yard.Until(() => yard.Arcs.HeldBy(yard.Arc) == Target, 20);
        AbilityStates states = s_abilities.Grab.States;
        Assert.Equal(1, yard.Bites);
        yard.Run(0.95);
        Assert.Equal(4, yard.Bites);
        Assert.InRange(ArcRoutes.Distance(yard.Pose.Location, s_feet with { Z = yard.Pose.Location.Z }), 25, 35);
        Assert.Equal([states.Active, states.Success, states.Ending], yard.States(s_abilities.Grab).TakeLast(3));

        yard.Players[0] = yard.Players[0] with { Location = s_feet with { Y = s_feet.Y + 700 } };
        yard.Run(0.1);
        Assert.InRange(ArcRoutes.Distance(yard.Pose.Location, yard.Players[0].Location with { Z = yard.Pose.Location.Z }), 25, 35);

        (yard.Holder, yard.Refuses) = (0, true);
        yard.Run(0.2);
        int bites = yard.Bites;
        Assert.Equal(0UL, yard.Arcs.HeldBy(yard.Arc));
        Assert.Equal([states.WindDown, states.WindDown, states.Idle], yard.States(s_abilities.Grab).SkipWhile(state => state != states.Success).Skip(2).Take(3));
        yard.Run(1.5);
        Assert.Equal(bites, yard.Bites);
        Assert.InRange(yard.Pose.Location.Z, FloorHeight, FloorHeight + 60);
    }

    [Fact]
    public void A_target_that_is_gone_before_it_jumps_leaves_it_on_its_ceiling()
    {
        Yard yard = new(ceiling: true);
        yard.Until(() => yard.Sleeps, 15);
        yard.Player(s_feet);
        yard.Until(() => yard.States(s_abilities.Jump).Contains(s_abilities.Jump.States.WindUp), 15);
        Vector3D perch = yard.Pose.Location;
        yard.Players[0] = yard.Players[0] with { Status = PlayerStateStatus.Dead };
        yard.Until(() => yard.States(s_abilities.Jump).Contains(s_abilities.Jump.States.Active), 3);
        yard.Run(0.2);
        Assert.Contains(s_abilities.Jump.States.Failure, yard.States(s_abilities.Jump));
        Assert.Equal(perch, yard.Pose.Location);
    }

    [Fact]
    public void Shot_while_it_sleeps_it_falls_no_faster_than_things_fall()
    {
        Yard yard = new(ceiling: true);
        yard.Until(() => yard.Sleeps, 15);
        yard.Run(10);
        Assert.True(yard.Arcs.Kill(yard.Arc));
        yard.Run(0.2);
        Assert.InRange(yard.Pose.Location.Z, CeilingHeight - 60, CeilingHeight - 25);
        yard.Run(3);
        Assert.InRange(yard.Pose.Location.Z, FloorHeight, FloorHeight + 60);
    }

    [Fact]
    public void One_it_cannot_hold_is_only_reached_for()
    {
        Yard yard = new(ceiling: true) { Refuses = true };
        yard.Player(s_feet);
        AbilityStates states = s_abilities.Grab.States;
        yard.Until(() => yard.Count(s_abilities.Grab, states.Idle) >= 2, 25);
        Assert.Equal((0, 0UL), (yard.Bites, yard.Arcs.HeldBy(yard.Arc)));
        Assert.Equal([states.WindUp, states.Ready, states.Active, states.Failure, states.EndingFailed, states.WindDownFailed, states.WindDownFailed, states.Idle],
            yard.States(s_abilities.Grab).Take(8));
    }

    [Fact]
    public void Stunned_it_lets_go_and_bites_no_one_until_that_is_over()
    {
        Yard yard = new(ceiling: true);
        yard.Player(s_feet);
        yard.Until(() => yard.Arcs.HeldBy(yard.Arc) == Target, 20);
        Assert.True(yard.Arcs.Stun(yard.Arc, yard.Now + 7, 0.3));
        yard.Run(0.1);
        int bites = yard.Bites;
        Assert.Equal((0UL, 0UL), (yard.Arcs.HeldBy(yard.Arc), yard.Holder));
        yard.Run(6.5);
        Assert.Equal((bites, 0UL), (yard.Bites, yard.Holder));
        Assert.InRange(yard.Pose.Location.Z, FloorHeight, FloorHeight + 60);

        yard.Until(() => yard.Arcs.HeldBy(yard.Arc) == Target, 25);
        Assert.False(yard.Arcs.IsStunned(yard.Arc));
    }

    [Fact]
    public void Stunned_in_the_air_it_reaches_for_no_one()
    {
        Yard yard = new(ceiling: true);
        yard.Player(s_feet);
        yard.Until(() => yard.States(s_abilities.Jump).Contains(s_abilities.Jump.States.Active), 20);
        Assert.True(yard.Arcs.Stun(yard.Arc, yard.Now + 7, 0.3));
        yard.Run(6.5);
        Assert.Equal((0, 0UL), (yard.Bites, yard.Holder));
        Assert.DoesNotContain(s_abilities.Grab.States.Active, yard.States(s_abilities.Grab));
        Assert.InRange(yard.Pose.Location.Z, FloorHeight, FloorHeight + 60);
    }

    [Fact]
    public void Destroyed_it_lets_go_stops_everything_and_leaves_its_wreck()
    {
        Yard yard = new(ceiling: true);
        yard.Player(s_feet);
        yard.Until(() => yard.Arcs.HeldBy(yard.Arc) == Target, 20);

        Assert.Equal(TickArc.FramePartId, yard.Arcs.Break(yard.Arc, yard.Arcs.Health(yard.Arc)!.Model.Parts[0].Bone));
        yard.Run(3);
        Assert.Equal((0UL, 0UL), (yard.Arcs.HeldBy(yard.Arc), yard.Holder));
        int told = yard.Log<ArcFireMessage>().Count();
        yard.Run(1);
        Assert.Equal(told, yard.Log<ArcFireMessage>().Count());
        Assert.InRange(yard.Pose.Location.Z, FloorHeight, FloorHeight + 60);
        Assert.Equal([(uint)TickArc.FramePartId], yard.Arcs.Health(yard.Arc)!.Debris.Entries.Select(entry => entry.Id & 0xFF).ToArray());
    }

    [Fact]
    public void Everything_it_tells_is_numbered_in_one_sequence()
    {
        Yard yard = new(ceiling: true);
        yard.Player(s_feet);
        yard.Until(() => yard.Arcs.HeldBy(yard.Arc) == Target, 20);
        yard.Holder = 0;
        yard.Run(8);
        byte[] numbers =
        [
            .. yard.Log<ArcFireMessage>().SelectMany(message => message switch
            {
                ArcCapabilityEventMessage told => [told.Event.Sequence],
                ArcCapabilityStatesMessage told => told.States.Select(state => state.Sequence),
                _ => [],
            }).Order(),
        ];
        Assert.InRange(numbers.Length, 20, 256);
        Assert.Equal(Enumerable.Range(0, numbers.Length).Select(number => (byte)number), numbers);
    }

    [Theory]
    [InlineData(true, 500, 0)]
    [InlineData(true, 0, 750)]
    [InlineData(false, 900, -300)]
    [InlineData(false, -1500, 200)]
    public void A_jump_reaches_its_target(bool ceiling, double x, double y)
    {
        Yard yard = new(ceiling) { Refuses = true };
        if (ceiling)
        {
            yard.Until(() => yard.Sleeps, 15);
        }
        else
        {
            yard.Run(0.1);
        }

        Vector3D feet = new(yard.Pose.Location.X + x, yard.Pose.Location.Y + y, FloorHeight);
        yard.Player(feet);
        yard.Fight();
        yard.Until(() => yard.States(s_abilities.Jump).Contains(s_abilities.Jump.States.Active), 5);
        Assert.InRange(ArcRoutes.Distance(yard.Pose.Velocity, default), 950, 2100);
        double nearest = double.PositiveInfinity;
        yard.Until(() => (nearest = Math.Min(nearest, ArcRoutes.Distance(yard.Pose.Location, feet with { Z = FloorHeight + 90 }))) < 130, 1.2);
    }

    // A large floor with a Tick above it, and a ceiling when asked for, the raid clock advanced a frame at a time. It grabs
    // whom it reaches unless told to be refused.
    private sealed class Yard : IArcGrabs
    {
        private int _frame;

        public Yard(bool ceiling)
        {
            Arcs = new ArcYard { Collision = Room(ceiling), Dormancy = true, Players = () => Players, Grabs = this }.Build();
            Arc = Arcs.Spawn(Structs.Game.Enemies.Arcs.Tick, s_place, default)!;
        }

        public WorldArcs Arcs { get; }

        public WorldArc Arc { get; }

        public List<ArcSensedPlayer> Players { get; } = [];

        public ulong Holder { get; set; }

        public bool Refuses { get; set; }

        public int Bites { get; private set; }

        public double Now => _frame * Step;

        public bool Sleeps => Arcs.Sleeps(Arc);

        public ArcPose Pose => Arcs.Pose(Arc);

        public void Fight() => Assert.True(Arcs.ForceAlertness(Arc, new ArcForcedAlertness(ArcAiState.Combat, Target)));

        public void Player(Vector3D feet) =>
            Players.Add(new ArcSensedPlayer(Target, feet, default, CharacterStance.Stand, false, LocoMode.Still, null) { Status = PlayerStateStatus.Alive });

        public IEnumerable<T> Log<T>()
            where T : ArcFireMessage => Arcs.FireLog(Arc).Since(0).OfType<T>();

        public IEnumerable<CapabilityStatePath> States(ArcAbility ability) => Log<ArcCapabilityStatesMessage>()
            .SelectMany(message => message.States).Where(state => state.CapabilityId == ability.CapabilityId).Select(state => state.State);

        public int Count(ArcAbility ability, CapabilityStatePath state) => States(ability).Count(told => told.Equals(state));

        public bool Grab(WorldArc arc, ulong target)
        {
            if (Refuses || Holder != 0)
            {
                return false;
            }

            Holder = target;
            return true;
        }

        public bool Holds(WorldArc arc, ulong target) => Holder == target;

        public void Bite(WorldArc arc, ulong target, Vector3D location) => Bites++;

        public void Release(WorldArc arc, ulong target) => Holder = 0;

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

        private static CollisionWorld Room(bool ceiling)
        {
            MapCollisionBuilder builder = SyntheticMaps.Builder();
            int cell = builder.AddCell("/Game/Cell", []);
            int slab = builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Slab.SM_Slab", boxes: [SyntheticMaps.Box(new Vector3(20000, 20000, 10))]));
            PlacementFlags blocks = CollisionChannelMask.Of(GameCollisionChannels.Minion);
            builder.AddPlacement(slab, cell, SyntheticMaps.At(s_place.X, s_place.Y, FloorHeight - 10), blocks);
            if (ceiling)
            {
                builder.AddPlacement(slab, cell, SyntheticMaps.At(s_place.X, s_place.Y, CeilingHeight + 10), blocks);
            }

            return new CollisionWorld(builder.Build());
        }
    }
}
