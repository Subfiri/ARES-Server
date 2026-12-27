using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.Tests.World;

/// <summary>ARCs that stagger because a part of theirs broke.</summary>
public sealed class ArcStaggerTests
{
    // The weak point of the head, a joint, an upper leg and armour.
    [Theory]
    [InlineData("bastion", "Weakpoint_02", 8)]
    [InlineData("bastion", "Weakpoint_01_L_01", 6)]
    [InlineData("bastion", "UpperLeg_01_L_01", 3)]
    [InlineData("bastion", "LowerLeg_01_L_01", 0)]
    [InlineData("bastion", "Head_01_Armor_01_L_01", 0)]
    [InlineData("bombardier", "Weakpoint_02", 8)]
    [InlineData("bully", "LowerLeg_01_L", 1)]
    [InlineData("bully", "Weakpoint_01_L_01", 1)]
    [InlineData("bully", "Armor_01_L", 0)]
    public void It_staggers_for_as_long_as_the_part_that_broke_says(string name, string bone, double seconds)
    {
        WalkerYard yard = Fighting(name);
        Assert.NotNull(yard.Arcs.Break(yard.Arc, bone));
        double from = yard.Now;
        Assert.Equal(seconds > 0, yard.Arcs.IsStaggered(yard.Arc));
        yard.Until(() => !yard.Arcs.IsStaggered(yard.Arc), 10);
        Assert.InRange(yard.Now - from, seconds - 0.05, seconds + 0.1);
    }

    [Fact]
    public void Only_the_weak_point_of_its_head_starts_another_stagger_before_the_last_one_is_over()
    {
        WalkerYard yard = Fighting("bastion");
        yard.Arcs.Break(yard.Arc, "UpperLeg_01_L_01");
        yard.Run(1);
        yard.Arcs.Break(yard.Arc, "Weakpoint_01_R_01");
        yard.Run(1);
        double from = yard.Now;
        yard.Arcs.Break(yard.Arc, "Weakpoint_02");
        yard.Run(2);
        Assert.True(yard.Arcs.IsStaggered(yard.Arc));
        yard.Until(() => !yard.Arcs.IsStaggered(yard.Arc), 10);
        Assert.InRange(yard.Now - from, 7.95, 8.1);
    }

    [Fact]
    public void It_stops_firing_and_walking_and_goes_on_afterwards()
    {
        WalkerYard yard = Fighting("bastion");
        yard.Until(() => yard.States().Contains(BastionGun.States.Shot), 10);
        yard.Arcs.Break(yard.Arc, "Weakpoint_01_L_01");
        yard.Run(1.5);
        (int shots, double at) = (Shots(yard), yard.Pose.Location.X);
        yard.Run(4);
        Assert.Equal(shots, Shots(yard));
        Assert.InRange(yard.Pose.Location.X - at, -10, 10);
        Assert.Equal(ArcAiState.Combat, yard.Arcs.Perception(yard.Arc).Alertness);
        yard.Until(() => Shots(yard) > shots, 6);
        return;

        static int Shots(WalkerYard yard) => yard.States().Count(state => state == BastionGun.States.Shot);
    }

    [Fact]
    public void A_bully_that_loses_a_leg_drops_its_charge()
    {
        WalkerYard yard = new(Arcs.Bully, shutIn: false);
        yard.Run(1);
        yard.Player(5000);
        yard.Fight();
        yard.Until(() => yard.States().Contains(Arcs.Bully.Ram!.States.WindUp), 10);
        yard.Arcs.Break(yard.Arc, "Weakpoint_01_L_01");
        yard.Run(5);
        Assert.Contains(Arcs.Bully.Ram!.States.Idle, yard.States());
        Assert.DoesNotContain(Arcs.Bully.Ram!.States.Success, yard.States());
    }

    [Fact]
    public void Its_head_hangs_to_the_side_meanwhile_and_comes_up_again()
    {
        WalkerYard yard = Fighting("bastion");
        yard.Run(1);
        Assert.InRange(Math.Abs(Lean(yard)), 0, 1);
        yard.Arcs.Break(yard.Arc, "Weakpoint_02");
        yard.Run(4);
        Assert.InRange(Math.Abs(Lean(yard)), 15, 26);
        yard.Until(() => !yard.Arcs.IsStaggered(yard.Arc), 6);
        yard.Run(1);
        Assert.InRange(Math.Abs(Lean(yard)), 0, 1);
        return;

        // How far what the head carries leans away from upright.
        static double Lean(WalkerYard yard)
        {
            ArcPartPose head = ArcPartPoses.FromValue(yard.Arcs.State(yard.Arc)[BastionArc.PartPosesSlot].Value).Parts[^1];
            (double x, double y, double z, double w) = PendulumRotations.Components(head.Rotation, ArcPartPoses.RotationField);
            return ArcHoverMath.Angle(ArcHoverMath.Rotate(new Quaternion(x, y, z, w), ArcHoverMath.Up), ArcHoverMath.Up);
        }
    }

    [Fact]
    public void A_giant_staggers_only_in_a_fight_and_plays_an_animation()
    {
        WalkerYard yard = new(Arcs.Queen, shutIn: false);
        yard.Run(1);
        yard.Arcs.Break(yard.Arc, "LowerLeg_01_L_01");
        Assert.False(yard.Arcs.IsStaggered(yard.Arc));
        yard.Fight();
        yard.Run(0.1);
        yard.Arcs.Break(yard.Arc, "LowerLeg_01_R_01");
        yard.Run(1);
        Assert.Equal(ArcAnimationPlayMode.Forward, Mode(yard));
        yard.Run(4.1);
        Assert.False(yard.Arcs.IsStaggered(yard.Arc));
        Assert.Equal(ArcAnimationPlayMode.Backward, Mode(yard));
        return;

        static ArcAnimationPlayMode Mode(WalkerYard yard) =>
            ArcAnimations.Read(yard.Arcs.State(yard.Arc)[QueenArc.AnimationsSlot].Value).Animations[QueenArc.StaggerAnimation].PlayMode;
    }

    [Fact]
    public void A_giant_that_dies_while_it_staggers_stops_its_animation()
    {
        WalkerYard yard = new(Arcs.Queen, shutIn: false);
        yard.Run(1);
        yard.Fight();
        yard.Run(0.1);
        yard.Arcs.Break(yard.Arc, "LowerLeg_01_L_01");
        yard.Run(0.5);
        Assert.True(yard.Arcs.Kill(yard.Arc));
        yard.Run(0.5);
        Assert.Equal(ArcAnimationPlayMode.Backward,
            ArcAnimations.Read(yard.Arcs.State(yard.Arc)[QueenArc.AnimationsSlot].Value).Animations[QueenArc.StaggerAnimation].PlayMode);
    }

    [Fact]
    public void What_breaks_on_a_leg_that_fell_off_does_not_stagger_it()
    {
        WalkerYard yard = Fighting("bastion");
        yard.Arcs.Break(yard.Arc, "UpperLeg_01_L_01");
        Assert.True(yard.Arcs.IsStaggered(yard.Arc));
        yard.Run(3.2);
        Assert.False(yard.Arcs.IsStaggered(yard.Arc));
        Assert.NotNull(yard.Arcs.Break(yard.Arc, "Weakpoint_01_L_01"));
        Assert.False(yard.Arcs.IsStaggered(yard.Arc));
    }

    [Fact]
    public void A_dead_one_staggers_no_more()
    {
        WalkerYard yard = Fighting("bastion");
        yard.Arcs.Break(yard.Arc, "Weakpoint_02");
        yard.Arcs.Break(yard.Arc, "Body_01");
        yard.Run(0.1);
        Assert.False(yard.Arcs.IsStaggered(yard.Arc));
    }

    private static WalkerYard Fighting(string name)
    {
        WalkerYard yard = new(Arcs.Find(name)!, shutIn: false, WalkerYard.StaysThere);
        yard.Run(1);
        yard.Player(6000);
        yard.Fight();
        yard.Run(0.5);
        return yard;
    }
}
