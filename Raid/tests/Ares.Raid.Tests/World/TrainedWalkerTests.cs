using Ares.Common.Game.Enemies;
using Ares.Common.Testing;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>What every ARC that walks as it learned to does on level ground.</summary>
public sealed class TrainedWalkerTests
{
    /// <summary>The speeds such an ARC walks at, how long its steps take, how many feet it stands on, and how much it goes up and down and leans.</summary>
    public static TheoryData<string, double, double[], double[], int[], double[], double> Strides => new()
    {
        // The Leaper walks on two feet at a time.
        { nameof(Arcs.Leaper), 0, [260, 330], [1.2, 1.5], [2], [65, 95], 8 },

        // Half the legs of a Bastion carry it while the others step. It walks as well looking aside or back, but not the same to both sides.
        { nameof(Arcs.Bastion), 0, [210, 250], [0.9, 1.3], [2, 3, 4], [20, 45], 5 },
        { nameof(Arcs.Bastion), 75, [195, 240], [0.9, 1.3], [2, 3, 4], [30, 60], 5 },
        { nameof(Arcs.Bastion), -75, [195, 240], [0.9, 1.3], [2, 3, 4], [50, 85], 5 },
        { nameof(Arcs.Bastion), 180, [190, 235], [0.9, 1.4], [2, 3, 4], [50, 85], 9 },

        // A Bombardier has the same legs, but more to carry.
        { nameof(Arcs.Bombardier), 0, [145, 190], [1.1, 1.6], [2, 3, 4], [12, 45], 5 },
        { nameof(Arcs.Bombardier), 75, [170, 210], [1.1, 1.7], [2, 3, 4], [15, 50], 5 },
        { nameof(Arcs.Bombardier), -75, [170, 210], [1.1, 1.7], [2, 3, 4], [15, 50], 5 },
        { nameof(Arcs.Bombardier), 180, [195, 240], [1.0, 1.7], [2, 3, 4], [30, 75], 6 },
    };

    [RealDataTheory]
    [MemberData(nameof(Strides))]
    public void It_walks_with_heavy_steps(string kind, double aside, double[] speeds, double[] steps, int[] standing, double[] up, double mostTilt)
    {
        ArcTrainedRig rig = Rig(kind);
        TrainedStride stride = TrainedStride.Of(rig, ProfileOf(kind).IdleSpeed, aside);
        string seen = stride + " " + string.Join(' ', stride.Standing);
        Assert.True(Within(stride.Speed, speeds) && Within(stride.StepSeconds, steps) && Within(stride.Up, up) && stride.Tilt < mostTilt, seen);
        Assert.True(standing.Sum(feet => stride.Standing[feet]) > 0.7, seen);
        Assert.True(Math.Abs(stride.Facing - Math.Abs(aside)) < 15, seen);
        return;

        static bool Within(double value, double[] range) => value >= range[0] && value <= range[1];
    }

    [RealDataTheory]
    [InlineData(nameof(Arcs.Leaper))]
    [InlineData(nameof(Arcs.Bastion))]
    [InlineData(nameof(Arcs.Bombardier))]
    public void Wherever_it_stops_it_soon_stands_still(string kind)
    {
        ArcTrainedRig rig = Rig(kind);
        double speed = ProfileOf(kind).IdleSpeed;
        for (int walk = 0; walk < 4; walk++)
        {
            for (int tick = 0; tick < 200 + (walk * 7); tick++)
            {
                rig.Step(ArcWalking.StepSeconds, new ArcStrideOrder(new Double3(rig.Location.X + rig.LookAhead(speed), 0, 0), speed, 1e6, null));
            }

            Assert.False(rig.Still);
            for (int tick = 0; tick < 30 * 6; tick++)
            {
                rig.Step(ArcWalking.StepSeconds, ArcStrideOrder.Stand() with { Rests = true });
            }

            Assert.True(rig.Still);
            Assert.Equal((default, default), (rig.Velocity, rig.Spin));
        }
    }

    [RealDataTheory]
    [InlineData(nameof(Arcs.Leaper))]
    [InlineData(nameof(Arcs.Bastion))]
    [InlineData(nameof(Arcs.Bombardier))]
    public void Its_wreck_comes_to_rest_and_all_its_parts_lie_on_the_floor(string kind)
    {
        WalkerYard yard = Yard(kind);
        yard.Player(5000);
        yard.Run(3);
        Assert.True(yard.Arcs.Kill(yard.Arc));
        yard.Until(() => yard.Arcs.WreckAtRest(yard.Arc), 20);
        Vector3D lies = yard.Pose.Location;
        yard.Run(2);
        Assert.Equal(lies, yard.Pose.Location);
        Assert.InRange(yard.Height, 20, 150);
        Assert.All(ArcPartPoses.FromValue(yard.Arcs.State(yard.Arc)[yard.Arc.Class.PartPosesSlot!.Value].Value).Parts, static part => Assert.InRange(part.Location.Z - WalkerYard.FloorHeight, -5, 300));
    }

    [RealDataTheory]
    [InlineData(nameof(Arcs.Leaper))]
    [InlineData(nameof(Arcs.Bastion))]
    [InlineData(nameof(Arcs.Bombardier))]
    public void Far_from_players_it_sleeps_without_moving_and_wakes_when_one_comes(string kind)
    {
        WalkerYard yard = Yard(kind);
        yard.Arcs.Dormancy = true;
        yard.Player(30000);
        yard.Run(2);
        Assert.False(yard.Arcs.Sleeps(yard.Arc));

        yard.Players.Clear();
        yard.Until(() => yard.Arcs.Sleeps(yard.Arc), 60);
        Vector3D sleeps = yard.Pose.Location;
        Assert.Equal(default, yard.Pose.Velocity);
        yard.Run(5);
        Assert.Equal(sleeps, yard.Pose.Location);

        // Farther away than a mortar reaches, so that every one of them has to walk.
        yard.Player(15000);
        yard.Fight();
        yard.Run(0.5);
        Assert.False(yard.Arcs.Sleeps(yard.Arc));
        double away = yard.Distance(15000);
        yard.Until(() => yard.Distance(15000) < away - 1500, 20);
    }

    [RealDataTheory]
    [InlineData(nameof(Arcs.Leaper), "LowerLeg_L_01")]
    [InlineData(nameof(Arcs.Leaper), "LowerLeg_L_01", "LowerLeg_R_02")]
    [InlineData(nameof(Arcs.Bastion), "LowerLeg_01_L_01")]
    [InlineData(nameof(Arcs.Bastion), "LowerLeg_01_L_01", "LowerLeg_01_R_02")]
    [InlineData(nameof(Arcs.Bombardier), "LowerLeg_01_L_01")]
    [InlineData(nameof(Arcs.Bombardier), "LowerLeg_01_L_01", "LowerLeg_01_R_02")]
    public void It_still_comes_after_a_player_when_it_lost_legs(string kind, params string[] lost)
    {
        WalkerYard yard = Yard(kind);
        yard.Run(1);
        foreach (string bone in lost)
        {
            Assert.NotNull(yard.Arcs.Break(yard.Arc, bone));
        }

        yard.Player(15000);
        yard.Fight();
        yard.Until(() => yard.Distance(15000) < 13000, 60);
        Assert.False(yard.Arcs.IsWreck(yard.Arc));
    }

    private static ArcClass ArcOf(string kind) => Arcs.All.Single(arc => arc.Name.Equals(kind, StringComparison.OrdinalIgnoreCase));

    private static ArcWalkingProfile ProfileOf(string kind) => (ArcWalkingProfile)ShippedContent.Value.ArcProfiles[ArcOf(kind)].Movement!;

    private static ArcTrainedRig Rig(string kind) => new(ProfileOf(kind), TrainedWalks.Of(ArcOf(kind)), new ArcWalkScratch(), null, null, 1);

    private static WalkerYard Yard(string kind)
    {
        ArcClass arc = ArcOf(kind);
        ArcTrainedGaits gaits = TrainedWalks.Of(arc);
        return new WalkerYard(arc, shutIn: false, build => build.Walker?.ArcClass == arc.Class.Class ? build with { Gaits = gaits } : build);
    }
}
