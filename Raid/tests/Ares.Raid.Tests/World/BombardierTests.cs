using System.Numerics;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;
using Quaternion = Ares.Structs.Core.Geometry.Quaternion;

namespace Ares.Raid.Tests.World;

/// <summary>A Bombardier on a floor among scripted players, through the raid's ARCs.</summary>
public class BombardierTests
{
    /// <summary>What is different about the Bombardier of these tests, or null for nothing.</summary>
    private protected virtual Func<ArcBuild, ArcBuild>? Change => null;

    [Fact]
    public void Clients_get_the_place_on_the_ground_below_its_body()
    {
        WalkerYard yard = Yard();
        yard.Player(20000);
        yard.Run(4);
        byte[] sent = yard.Arcs.State(yard.Arc)[yard.Arc.Class.Blackboard.TransformSlot].Value;
        IReadOnlyList<PendulumField> fields = PendulumRegistry.Descriptors[ArcTransform.DescriptorId].Fields;
        PendulumQuaternionField turn = (PendulumQuaternionField)fields[ArcTransform.RotationField];
        (double x, double y, double z, double w) = PendulumRotations.Components(PendulumCodec.Quaternion(turn, sent), turn);
        Double3 up = ArcHoverMath.Rotate(new Quaternion(x, y, z, w), ArcHoverMath.Up);
        Double3 place = new(Coordinate(0), Coordinate(1), Coordinate(2));

        // Its feet are on the ground and its place is near it, its body well above.
        Assert.InRange(place.Z - WalkerYard.FloorHeight, -40, 40);
        Assert.InRange((place + (up * 155) - Double3.From(yard.Pose.Location)).Length(), 0, 3);
        Assert.InRange((place - Double3.From(yard.Arcs.ShownPose(yard.Arc).Location)).Length(), 0, 0.5);
        return;

        // 24 bits over the whole range.
        double Coordinate(int axis) =>
            (PendulumCodec.Integer(fields[ArcTransform.PositionXField + axis], sent) * (2 * ArcTransform.PositionRange) / ((1 << 24) - 1)) - ArcTransform.PositionRange;
    }

    [Fact]
    public void It_stops_where_it_sees_a_player_and_lobs_one_shell_after_another_at_them()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(6000);
        yard.Fight();
        yard.Until(() => Shells(yard) == 1, 10);
        double stood = yard.Pose.Location.X;
        double first = yard.Now;
        yard.Until(() => Shells(yard) == 4, 15);

        // Half a second of wind-up and two seconds between shells.
        Assert.InRange((yard.Now - first) / 3, 2.4, 3.2);
        Assert.InRange(yard.Pose.Location.X - stood, -10, 60);

        // Each blast lands on the player, who stands still.
        yard.Run(8);
        Assert.NotEmpty(yard.Blasts);
        Assert.All(yard.Blasts, blast => Assert.Equal(WalkerYard.Target, blast.Player.Target));

        // Its class has no animations: one that is sent anyway is one too many for its clients.
        Assert.Empty(yard.Animations);
    }

    [Fact]
    public void Its_head_turns_to_a_player_beside_it_before_it_fires()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(0, 5000);
        yard.Fight();
        yard.Until(() => Shells(yard) == 1, 10);

        // It leaves on the player's side, up and over.
        WorldMissile shell = yard.Arcs.Missiles[0];
        Assert.True(shell.Velocity.Y > 10 * Math.Abs(shell.Velocity.X));
        Assert.True(shell.Velocity.Z > 0);
        Assert.Equal(BombardierArc.HeadPartId, yard.Arcs.TurretAim(yard.Arc).Guns[0].PartId);
    }

    [Fact]
    public void It_fires_at_no_one_who_is_too_near()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(1200);
        yard.Fight();
        yard.Run(8);
        Assert.Equal(0, Shells(yard));
    }

    [Fact]
    public void It_pushes_a_player_near_it_away_after_a_warning()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(1200);
        yard.Fight();
        yard.Until(() => yard.States().Contains(new CapabilityStatePath([2, 21])), 5);
        double warned = yard.Now;
        yard.Until(() => yard.Blasts.Count > 0, 6);

        // Three seconds to get away, then one wave.
        Assert.InRange(yard.Now - warned, 2.9, 3.3);
        Assert.Equal(WalkerYard.Target, yard.Blasts[0].Player.Target);
        Assert.NotEqual(Push.None, yard.Blasts[0].Player.Push);
        yard.Run(2);
        Assert.Single(yard.Blasts);
        Assert.Equal(0, Shells(yard));
    }

    [Fact]
    public void Without_its_mortar_it_comes_near_enough_to_push()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(4000);
        Assert.NotNull(yard.Arcs.Break(yard.Arc, yard.Arcs.Health(yard.Arc)!.Model.Parts[BombardierMortar.PartId].Bone));
        yard.Fight();
        yard.Until(() => yard.Blasts.Count > 0, 30);
        Assert.NotEqual(Push.None, yard.Blasts[0].Player.Push);
    }

    [Fact]
    public void Its_mortar_its_push_and_its_call_number_what_they_tell_in_one_sequence()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(6000);
        yard.Fight();
        yard.Until(() => Shells(yard) >= 2 && Spotters(yard).Length == 2, 20);
        yard.Players.Clear();
        yard.Player(1200);
        yard.Until(() => yard.Blasts.Any(blast => blast.Player.Push != Push.None), 12);
        yard.Run(5);
        Assert.InRange(yard.Numbers().Count, 25, 256);
        Assert.Equal(Enumerable.Range(0, yard.Numbers().Count).Select(number => (byte)number), yard.Numbers().Order());
    }

    [Fact]
    public void It_pushes_no_one_who_is_out_of_reach()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(3000);
        yard.Fight();
        yard.Run(8);
        Assert.DoesNotContain(new CapabilityStatePath([2, 21]), yard.States());
    }

    [Fact]
    public void It_walks_on_once_the_player_is_out_of_its_reach()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(6000);
        yard.Fight();
        yard.Until(() => Shells(yard) == 1, 10);
        yard.Players.Clear();
        yard.Player(15000);
        yard.Run(4);
        double from = yard.Pose.Location.X;
        yard.Run(5);
        Assert.InRange((yard.Pose.Location.X - from) / 5, 150, 240);
    }

    [Fact]
    public void It_goes_nearer_to_a_player_under_a_roof_no_shell_gets_under()
    {
        WalkerYard yard = Yard((new Vector3D(108000, 100000, WalkerYard.FloorHeight + 300), new Vector3(5500, 5500, 10)));
        yard.Run(1);

        // Far from the edges: near one, a shell comes down close enough.
        yard.Player(8000);
        yard.Fight();
        double from = yard.Pose.Location.X;
        yard.Run(6);
        Assert.Equal(0, Shells(yard));
        Assert.True(yard.Pose.Location.X - from > 500);
    }

    [Fact]
    public void Its_broken_mortar_never_fires_again()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(6000);
        yard.Fight();
        yard.Until(() => Shells(yard) == 1, 10);
        Assert.NotNull(yard.Arcs.Break(yard.Arc, yard.Arcs.Health(yard.Arc)!.Model.Parts[BombardierMortar.PartId].Bone));
        yard.Run(0.1);
        int states = yard.States().Count(state => state.Equals(BombardierMortar.States.Windup));
        yard.Run(8);
        Assert.Equal(states, yard.States().Count(state => state.Equals(BombardierMortar.States.Windup)));
        Assert.False(yard.Arcs.IsWreck(yard.Arc));
    }

    [Fact]
    public void It_calls_two_spotters_once_it_fights_and_more_a_while_after_both_were_destroyed()
    {
        WalkerYard yard = Yard();
        yard.Run(5);
        Assert.Empty(Spotters(yard));
        yard.Player(6000);
        yard.Fight();
        yard.Until(() => Spotters(yard).Length == 2, 10);
        yard.Run(20);
        Assert.Equal(2, Spotters(yard).Length);

        // One is not enough.
        yard.Arcs.Kill(Spotters(yard)[0]);
        yard.Run(60);
        yard.Arcs.Kill(Assert.Single(Spotters(yard)));
        yard.Run(44);
        Assert.Empty(Spotters(yard));
        yard.Until(() => Spotters(yard).Length == 2, 12);
    }

    [Fact]
    public void Its_spotters_leave_once_it_is_dead()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(6000);
        yard.Fight();
        yard.Until(() => Spotters(yard).Length == 2, 10);
        yard.Run(5);
        Assert.All(Spotters(yard), spotter => Assert.Equal(ArcCallerPhase.Watching, yard.Arcs.CallerPhase(spotter)));
        Assert.True(yard.Arcs.Kill(yard.Arc));
        yard.Run(0.2);
        Assert.All(Spotters(yard), spotter => Assert.Equal(ArcCallerPhase.Leaving, yard.Arcs.CallerPhase(spotter)));
        yard.Until(() => Spotters(yard).Length == 0, 62);
    }

    [Fact]
    public void Its_spotters_are_gone_at_once_when_it_dies_while_they_sleep()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(6000);
        yard.Fight();
        yard.Until(() => Spotters(yard).Length == 2, 10);
        yard.Players.Clear();
        yard.Arcs.Dormancy = true;
        yard.Until(() => Spotters(yard).All(yard.Arcs.Sleeps), 90);
        Assert.True(yard.Arcs.Kill(yard.Arc));
        yard.Run(0.1);
        Assert.Empty(Spotters(yard));
        Assert.Equal(2, yard.Arcs.All.Count(arc => arc is { Destroyed: true, Left: true }));
    }

    [Fact]
    public void Its_spotters_come_along_when_it_walks_on()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(6000);
        yard.Fight();
        yard.Until(() => Spotters(yard).Length == 2, 10);

        // The player keeps out of its mortar's reach, but in sight.
        for (int second = 0; second < 40; second++)
        {
            yard.Players.Clear();
            yard.Player(yard.Pose.Location.X - WalkerYard.Place.X + 11750);
            yard.Run(1);
        }

        // While they watch a player they come along by themselves; now they wander around it.
        yard.Players.Clear();
        yard.Run(90);
        Assert.True(yard.Distance(0) > 7000);
        Assert.Equal(2, Spotters(yard).Length);
        Assert.All(Spotters(yard), spotter => Assert.Equal(ArcAiState.Idle, yard.Arcs.Perception(spotter).Alertness));
        Assert.All(Spotters(yard), spotter => Assert.True(ArcRoutes.Distance(yard.Arcs.Pose(spotter).Location, yard.Pose.Location) < 4000));
    }

    [Fact]
    public void Shot_a_shell_explodes_where_it_is_and_hurts_no_one_far_away()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(6000);
        yard.Fight();
        yard.Until(() => Shells(yard) == 1, 10);
        WorldMissile shell = Assert.Single(yard.Arcs.Missiles);
        yard.Run(0.2);
        Assert.Null(shell.EndedAt);
        Assert.Null(yard.Arcs.ShootableMissile(shell.Guid + 1));
        Vector3D there = shell.Location;
        yard.Arcs.ShootableMissile(shell.Guid)!.Shoot();
        yard.Run(1.0 / 30);
        Assert.True(shell.Exploded);
        Assert.InRange(ArcRoutes.Distance(there, shell.Location), 0, 1);
        Assert.Null(yard.Arcs.ShootableMissile(shell.Guid));
        Assert.Empty(yard.Blasts);
    }

    [Fact]
    public void No_spotter_comes_to_one_that_died_after_its_call()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(6000);
        yard.Fight();
        yard.Until(() => yard.Arcs.ArrivalsPending == 2, 6);
        Assert.True(yard.Arcs.Kill(yard.Arc));
        yard.Run(8);
        Assert.Empty(Spotters(yard));
    }

    private protected static int Shells(WalkerYard yard) => yard.States().Count(state => state == BombardierMortar.States.Shot);

    private protected WalkerYard Yard(params (Vector3D At, Vector3 Half)[] walls) => new(Arcs.Bombardier, shutIn: false, Change, walls);

    // The Spotters that are there and fly.
    private static WorldArc[] Spotters(WalkerYard yard) => [.. yard.Arcs.All.Where(arc => arc.Class == Arcs.Spotter && !arc.Destroyed && !yard.Arcs.IsWreck(arc))];
}
