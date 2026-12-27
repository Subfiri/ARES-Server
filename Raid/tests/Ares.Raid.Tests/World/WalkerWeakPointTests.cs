using Ares.Raid.World.Enemies;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>What walking ARCs lose with the weak points on their legs, and how they go on without those legs.</summary>
public sealed class WalkerWeakPointTests
{
    private const string TagStart = "Part.Decorator.";
    private const string Side = "Part.Decorator.Group.Relative.";

    private static readonly string[] s_bullyWeakPoints = ["Weakpoint_01_L_01", "Weakpoint_01_R_02", "Weakpoint_01_R_01", "Weakpoint_01_L_02"];

    [Theory]
    [InlineData("bastion", 6)]
    [InlineData("bombardier", 6)]
    [InlineData("bully", 4)]
    [InlineData("queen", 6)]
    [InlineData("matriarch", 6)]
    public void The_weak_point_of_each_leg_takes_the_lower_half_of_that_leg_along(string name, int legs)
    {
        ArcClass type = Arcs.All.Single(arc => arc.Name == name);
        IReadOnlyList<ArcDamagePart> parts = TestGameData.Arc(type).DamageModel.Parts;
        ArcDamagePart[] weakPoints = [.. parts.Where(part => (part.Tags.Contains(TagStart + "Group.Weakpoint") || part.Tags.Contains(TagStart + "ID.Joint")) && Sides(part).Any())];
        Assert.Equal(legs, weakPoints.Length);
        foreach (ArcDamagePart weakPoint in weakPoints)
        {
            ArcDamagePart lower = parts.Single(part => part.Tags.Contains(TagStart + "ID.Leg") && part.Tags.Contains(Side + "Lower") && Sides(part).SequenceEqual(Sides(weakPoint)));
            Assert.Equal([lower.PartId], type.ChainedParts[weakPoint.PartId]);
        }
    }

    [Fact]
    public void A_bully_s_leg_falls_off_at_the_knee_with_its_weak_point_and_clients_are_told()
    {
        WalkerYard yard = Bully();
        yard.Run(1);
        ArcHealth health = yard.Arcs.Health(yard.Arc)!;
        Vector3D before = Lower(yard).Location;

        Assert.NotNull(yard.Arcs.Break(yard.Arc, s_bullyWeakPoints[0]));
        yard.Run(3);

        ArcDamageEntry entry = Assert.Single(health.Table.Entries, entry => entry.AffectedPartId == 33);
        Assert.Equal((ArcDamageReason.ChainDestroyed, 0.0), (entry.Reason, entry.CurrentHealth));
        Assert.False(health.IsBroken(32));
        Assert.InRange(before.Z - Lower(yard).Location.Z, 50, 500);
        Assert.False(yard.Arcs.IsWreck(yard.Arc));
    }

    [Fact]
    public void A_bully_goes_on_after_a_player_slower_with_every_leg_it_loses_and_stays_without_any()
    {
        double[] speeds = [.. Enumerable.Range(0, s_bullyWeakPoints.Length + 1).Select(Speed)];
        Assert.InRange(speeds[0], 1300, 1750);
        for (int lost = 1; lost < speeds.Length; lost++)
        {
            Assert.InRange(speeds[lost] / speeds[0], 0.9 - (0.25 * lost), 1.1 - (0.25 * lost));
        }
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public void A_bully_charges_as_long_as_it_has_a_leg(int lost, bool charges)
    {
        WalkerYard yard = new(Arcs.Bully, shutIn: false);
        yard.Run(1);
        Lose(yard, lost);
        yard.Player(5000);
        yard.Fight();
        yard.Run(10);
        Assert.Equal(charges, yard.States().Contains(Arcs.Bully.Ram!.States.WindUp));
    }

    [Fact]
    public void A_bully_that_loses_its_last_leg_while_it_winds_up_does_not_charge()
    {
        // One that staggers would drop its charge for that.
        WalkerYard yard = new(Arcs.Bully, shutIn: false, build => build with { Profile = build.Profile with { Staggers = [] } });
        yard.Run(1);
        yard.Player(5000);
        yard.Fight();
        yard.Until(() => yard.States().Contains(Arcs.Bully.Ram!.States.WindUp), 10);
        Lose(yard, s_bullyWeakPoints.Length);
        yard.Run(8);
        Assert.Contains(Arcs.Bully.Ram!.States.Failure, yard.States());
        Assert.DoesNotContain(Arcs.Bully.Ram!.States.Success, yard.States());
    }

    // How fast it runs at a player far away once it lost so many legs, in centimetres per second.
    private static double Speed(int lost)
    {
        WalkerYard yard = Bully();
        yard.Run(1);
        Lose(yard, lost);
        yard.Player(18000);
        yard.Fight();
        yard.Run(4);
        double from = yard.Pose.Location.X;
        yard.Run(1);
        return yard.Pose.Location.X - from;
    }

    private static void Lose(WalkerYard yard, int legs)
    {
        foreach (string weakPoint in s_bullyWeakPoints.Take(legs))
        {
            Assert.NotNull(yard.Arcs.Break(yard.Arc, weakPoint));
        }
    }

    private static ArcPartPose Lower(WalkerYard yard) =>
        ArcPartPoses.FromValue(yard.Arcs.State(yard.Arc)[BombardierArc.PartPosesSlot].Value).Parts.Single(part => part.PartId == 33);

    private static WalkerYard Bully() => new(Arcs.Bully, shutIn: false, WalkerYard.NeverCharges);

    // Which leg a part belongs to: front, middle or rear, and left or right.
    private static IEnumerable<string> Sides(ArcDamagePart part) =>
        part.Tags.Where(tag => tag.StartsWith(Side, StringComparison.Ordinal) && !tag.EndsWith("per", StringComparison.Ordinal) && !tag.EndsWith("wer", StringComparison.Ordinal)).Order();
}
