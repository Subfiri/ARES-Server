using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.Tests.World;

/// <summary>A Bastion on a floor among scripted players, through the raid's ARCs.</summary>
public class BastionTests
{
    /// <summary>What is different about the Bastion of these tests, or null for nothing.</summary>
    private protected virtual Func<ArcBuild, ArcBuild>? Change => null;

    [Fact]
    public void It_walks_on_while_it_fires_burst_after_burst_at_a_player_it_sees_and_stands_once_it_is_near()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(6000);
        yard.Until(() => yard.Arcs.Perception(yard.Arc).Alertness == ArcAiState.Combat, 15);
        yard.Until(() => yard.States().Contains(BastionGun.States.Shot), 8);
        double from = yard.Pose.Location.X;
        double at = yard.Now;
        yard.Until(() => yard.States().Contains(BastionGun.States.PatternEnd), 12);
        Assert.InRange((yard.Pose.Location.X - from) / (yard.Now - at), 180, 240);

        // A shot every other tick, and as many as its pattern draws.
        Assert.InRange(yard.States().Count(state => state == BastionGun.States.Shot), 62, 145);
        Assert.NotEmpty(yard.Bullets);
        Assert.All(yard.Bullets, hit => Assert.Equal(WalkerYard.Target, hit.Target));

        // It stands while the gun winds down, and the next one starts right after that.
        yard.Run(1);
        double stood = yard.Pose.Location.X;
        yard.Until(() => yard.States().Count(state => state == BastionGun.States.Windup) > 1, 4);
        Assert.InRange(yard.Pose.Location.X - stood, -10, 25);
        yard.Run(35);
        Assert.InRange(yard.Distance(6000), 1500, 1700);
        Assert.True(yard.States().Count(state => state == BastionGun.States.PatternEnd) > 1);
    }

    [Fact]
    public void Its_gun_plays_its_animation_only_while_it_cools_down()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(3000);
        yard.Fight();
        yard.Until(() => yard.States().Contains(BastionGun.States.PatternEnd), 20);
        Assert.Equal(ArcAnimationPlayMode.Stopped, Assert.Single(yard.Animations).PlayMode);
        double fired = yard.Now;
        yard.Until(() => yard.Animations[BastionArc.CoolDownAnimation].PlayMode == ArcAnimationPlayMode.Forward, 0.2);
        yard.Until(() => yard.Animations[BastionArc.CoolDownAnimation].PlayMode == ArcAnimationPlayMode.Backward, 3);
        Assert.InRange(yard.Now - fired, 1.9, 2.3);
    }

    [Fact]
    public void Its_head_turns_to_a_player_beside_it_before_it_fires_and_the_shots_leave_its_barrel()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        Assert.Equal([(BastionArc.HeadPartId, 0, 0UL)], Aims(yard));
        yard.Player(0, 3000);
        yard.Fight();
        yard.Until(() => yard.States().Contains(BastionGun.States.Shot), 10);

        // Three metres from its middle to the end of the barrel, on the player's side.
        ArcShotMessage shot = yard.Arcs.FireLog(yard.Arc).Since(0).OfType<ArcShotMessage>().First();
        Assert.InRange(shot.Start.Y - yard.Pose.Location.Y, 300, 330);
        Assert.InRange(shot.Start.Z - yard.Pose.Location.Z, 90, 120);
        Assert.True(shot.Velocity.Y > 10 * Math.Abs(shot.Velocity.X));

        // Its head's aim stays before its gun's.
        Assert.Equal([(BastionArc.HeadPartId, 0, WalkerYard.Target), (BastionGun.PartId, 2, WalkerYard.Target)], Aims(yard));

        // Clients get its legs, then its head.
        IReadOnlyList<ArcPartPose> parts = ArcPartPoses.FromValue(yard.Arcs.State(yard.Arc)[BastionArc.PartPosesSlot].Value).Parts;
        Assert.Equal([16, 17, 22, 23, 28, 29, 34, 35, 40, 41, 46, 47, BastionArc.HeadPartId], parts.Select(part => part.PartId));
        Assert.InRange(parts[^1].Location.Z - yard.Pose.Location.Z, 58, 61);
    }

    // Its barrel ends three metres ahead of its middle: nobody nearer than that is before it.
    [Theory]
    [InlineData(0, 0)]
    [InlineData(200, 0)]
    [InlineData(330, 60)]
    [InlineData(0, -250)]
    [InlineData(-200, 100)]
    public void It_does_not_fire_at_a_player_its_barrel_does_not_point_at(double ahead, double aside)
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(ahead, aside);
        yard.Fight();
        yard.Run(8);
        Assert.DoesNotContain(BastionGun.States.Shot, yard.States());
    }

    [Fact]
    public void It_stops_firing_at_a_player_who_ran_in_under_it_and_goes_on_once_they_leave()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(1500);
        yard.Fight();
        yard.Until(() => yard.States().Contains(BastionGun.States.Shot), 10);
        yard.Players.Clear();
        yard.Player(100);
        yard.Run(0.1);
        int shots = Shots();
        double from = yard.Now;
        yard.Until(() => Stopped(yard), 4);
        Assert.InRange(yard.Now - from, 1.7, 2.3);
        yard.Run(4);
        Assert.Equal(shots, Shots());

        yard.Players.Clear();
        yard.Player(1400, 500);
        yard.Until(() => Shots() > shots, 8);

        // None ever left its barrel to the side, backward or straight down.
        Assert.All(yard.Arcs.FireLog(yard.Arc).Since(0).OfType<ArcShotMessage>(), shot =>
        {
            Double3 barrel = (Double3.From(shot.Start) - Double3.From(yard.Pose.Location)) with { Z = 0 };
            Assert.True(Double3.Dot(barrel.Normalized(), Double3.From(shot.Velocity).Normalized()) > 0.9);
        });
        return;

        int Shots() => yard.States().Count(state => state == BastionGun.States.Shot);
    }

    [Fact]
    public void Its_barrel_does_not_fire_through_a_wall_it_sticks_through()
    {
        Assert.True(Holds(Yard((new Vector3D(100200, 100000, 1000), new Vector3(5, 300, 1000)))));
        Assert.False(Holds(Yard()));
        return;

        static bool Holds(WalkerYard yard)
        {
            ArcBuild build = TestGameData.Arc(Arcs.Bastion);
            ArcWalking bastion = new((ArcWalkingProfile)build.Profile.Movement!, build.Walker!, WalkerYard.Place, 0, yard.Collision, null, null, 1);
            Vector3D muzzle = ArcGunnery.Muzzle(bastion.GunPose, build.Weapon!.Muzzles[0].Transform);
            return bastion.HoldsFire(muzzle, muzzle with { X = muzzle.X + 3000 }, 10);
        }
    }

    [Fact]
    public void It_fires_at_no_one_behind_a_wall()
    {
        WalkerYard yard = Yard((new Vector3D(101500, 100000, 1000), new Vector3(20, 3000, 1000)));
        yard.Run(1);
        yard.Player(3000);
        yard.Fight();
        yard.Run(6);
        Assert.DoesNotContain(BastionGun.States.Shot, yard.States());
    }

    [Fact]
    public void It_stops_firing_a_while_after_the_player_stepped_behind_a_wall_without_winding_down()
    {
        WalkerYard yard = Yard((new Vector3D(102000, 103000, 1000), new Vector3(20, 2000, 1000)));
        yard.Run(1);
        yard.Player(4000, -500);
        yard.Fight();
        yard.Until(() => yard.States().Contains(BastionGun.States.Shot), 10);
        yard.Players.Clear();
        yard.Player(4000, 3000);
        double from = yard.Now;
        yard.Until(() => Stopped(yard), 4);
        Assert.InRange(yard.Now - from, 1.9, 2.3);
        Assert.Contains(yard.States()[^1], new[] { BastionGun.States.Shot, BastionGun.States.Wait });
        Assert.DoesNotContain(BastionGun.States.Cooldown, yard.States());
    }

    [Fact]
    public void Its_broken_gun_stops_at_once_and_never_fires_again()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(3000);
        yard.Fight();
        yard.Until(() => yard.States().Contains(BastionGun.States.Shot), 10);
        Assert.NotNull(yard.Arcs.Break(yard.Arc, "Weapon_01_Barrel_01"));
        yard.Run(0.1);
        Assert.True(Stopped(yard));
        int states = yard.States().Count;
        yard.Run(8);
        Assert.Equal(states, yard.States().Count);
        Assert.False(yard.Arcs.IsWreck(yard.Arc));
    }

    [Fact]
    public void A_head_that_is_not_on_a_pivot_of_the_body_is_refused()
    {
        _ = Yard();
        ArcWalker walker = TestGameData.Data.ArcWalkers.ByClass[Arcs.Bastion.Class.Class];
        Assert.Equal(BastionArc.HeadPartId, new ArcHead(new ArcTurningHead("Head_01", 130, 45), walker, 0).PartId);
        Assert.Throws<GameDataException>(() => new ArcHead(new ArcTurningHead("Head_1", 130, 45), walker, 0));
        Assert.Throws<GameDataException>(() => new ArcHead(new ArcTurningHead("Weapon_Pivot_01", 130, 45), walker, 0));
    }

    [Fact]
    public void Nobody_around_the_state_its_clients_get_changes_once_a_second_at_most()
    {
        WalkerYard yard = Yard();

        // One that physics moves sways for as long as it is awake.
        yard.Arcs.Dormancy = Change is not null;
        yard.Run(15);
        HashSet<int> stamps = [];
        yard.Until(() =>
        {
            stamps.Add(yard.Arcs.TurretAim(yard.Arc).Guns[0].UnknownStamp);
            return false;
        }, 5, required: false);
        Assert.InRange(stamps.Count, 5, 6);
    }

    [Fact]
    public void Killed_in_a_burst_it_stops_firing_at_once_and_falls_down()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(3000);
        yard.Fight();
        yard.Until(() => yard.States().Contains(BastionGun.States.Shot), 10);
        Assert.True(yard.Arcs.Kill(yard.Arc));
        yard.Run(1);
        Assert.Contains(yard.States()[^1], new[] { BastionGun.States.Shot, BastionGun.States.Wait });
        int shots = yard.States().Count(state => state == BastionGun.States.Shot);
        yard.Run(8);
        Assert.Equal(shots, yard.States().Count(state => state == BastionGun.States.Shot));
        Assert.True(yard.Arcs.WreckAtRest(yard.Arc));
        Assert.InRange(yard.Height, 20, 110);
    }

    [Theory]
    [InlineData("Head_01_Armor_01_L_01", 4)]
    [InlineData("Head_01_Armor_01_R_01", 5)]
    [InlineData("Head_01_Armor_02_L_01", 6)]
    [InlineData("Head_01_Armor_02_R_01", 7)]
    public void Armour_that_breaks_off_its_head_falls_from_where_it_sat_turned_as_it_was(string bone, int part)
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        IReadOnlyList<ArcPartPose> before = Parts(yard);
        Assert.Equal(13, before.Count);
        Vector3D sat = yard.Arcs.PartPlace(yard.Arc, part);
        Assert.NotNull(yard.Arcs.Break(yard.Arc, bone));

        IReadOnlyList<ArcPartPose> after = Parts(yard);
        Assert.Equal([.. before.Select(pose => pose.PartId), part], after.Select(pose => pose.PartId));
        Assert.Equal(ArcPartPose.OnBody, after[^1].State);
        Assert.InRange((Double3.From(after[^1].Location) - Double3.From(sat)).Length(), 0, 1);

        // The plates on the left are turned over, and the rear ones lean by 5 degrees; its head is level here.
        (double x, double y, _, _) = PendulumRotations.Components(after[^1].Rotation, ArcPartPoses.RotationField);
        Assert.Equal(part % 2 == 0 ? -1 : 1, 1 - (2 * ((x * x) + (y * y))), 0.02);
        yard.Run(5);
        Assert.InRange(Parts(yard)[^1].Location.Z - WalkerYard.FloorHeight, 0, 40);
    }

    private static IReadOnlyList<ArcPartPose> Parts(WalkerYard yard) =>
        ArcPartPoses.FromValue(yard.Arcs.State(yard.Arc)[BastionArc.PartPosesSlot].Value).Parts;

    // Whether its gun's last event is that it stopped.
    private static bool Stopped(WalkerYard yard) =>
        yard.Arcs.FireLog(yard.Arc).Since(0).OfType<ArcCapabilityEventMessage>().Last().Event.Type == CapabilityEventType.Stop;

    private static IEnumerable<(int Part, int Kind, ulong Target)> Aims(WalkerYard yard) =>
        yard.Arcs.TurretAim(yard.Arc).Guns.Select(gun => (gun.PartId, gun.UnknownKind, gun.Target));

    private protected WalkerYard Yard(params (Vector3D At, Vector3 Half)[] walls) => new(Arcs.Bastion, shutIn: false, Change, walls);
}
