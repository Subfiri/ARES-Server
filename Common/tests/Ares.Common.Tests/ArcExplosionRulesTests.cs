using Ares.Common.Game.Enemies;
using Ares.Common.Game.Players;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Common.Tests;

/// <summary>
/// <see cref="ArcExplosionRules"/> with a blast of 60 over 3 m that is full up to 2.4 m and 0.8 at its edge, and the shipped
/// damage rules.
/// </summary>
public sealed class ArcExplosionRulesTests
{
    private const int Root = 0;
    private const int Frame = 1;
    private const int Pivot = 2;
    private const int Hull = 3;
    private const double Precision = 1e-5;

    private static readonly ArcDamageRules s_rules = ShippedContent.Value.ArcDamage;

    private static readonly ArcExplosion s_blast = new(0, "Explode", [Frame], 1, true, "/Game/CSM.CSM_C", 0.5, 3, "/Game/GA.GA_C", 0.1, "/Game/GE.GE_C",
        [new ArcAttackDamage(ArcDamageType.Explosive, 60)],
        new BlastArea("/Game/GETT.GETT_C", 300,
        [
            new FloatCurveKey(0, 1, CurveInterpolation.Linear, 0, 0),
            new FloatCurveKey(0.8f, 1, CurveInterpolation.Cubic, 0.072f, 0.072f),
            new FloatCurveKey(1, 0.8f, CurveInterpolation.Cubic, -2.4f, -2.4f),
        ], true),
        [Frame]);

    /// <summary>A small ball: its frame hangs from a root that is the base health group, and carries a pivot that carries the hull.</summary>
    private static ArcDamageModel Ball { get; } = new("/Game/Enemies/C_Ball.C_Ball_C", Frame,
    [
        Part(Root, ArcResistanceGroup.Normal, -1, 1000),
        Part(Frame, ArcResistanceGroup.Critical, Root, 20),
        Part(Pivot, ArcResistanceGroup.Normal, Frame, 100),
        Part(Hull, ArcResistanceGroup.Normal, Pivot, 20),
    ],
    [
        new ArcHealthGroup([Root], -1, 1),
        new ArcHealthGroup([Frame], Root, 0.5),
    ], [], CanFly: false);

    [Theory]
    [InlineData(0, 1)]
    [InlineData(150, 1)]
    [InlineData(240, 1)]
    [InlineData(300, 0.8)]
    public void The_share_follows_the_falloff_curve(double distance, double share) =>
        Assert.Equal(share, ArcExplosionRules.Share(s_blast.Area, distance, distance), Precision);

    [Fact]
    public void The_share_drops_between_the_curves_last_keys() =>
        Assert.InRange(ArcExplosionRules.Share(s_blast.Area, 270, 270), 0.85, 0.99);

    [Fact]
    public void A_body_the_sphere_touches_takes_the_edge_share_and_one_beyond_it_nothing()
    {
        Assert.Equal(0.8, ArcExplosionRules.Share(s_blast.Area, 299, 340), Precision);
        Assert.Equal(0, ArcExplosionRules.Share(s_blast.Area, 300.1, 340));
        Assert.Equal(0, ArcExplosionRules.Share(s_blast.Area, double.NaN, 0));
    }

    [Theory]
    [InlineData(1, 15)]
    [InlineData(2, 10)]
    [InlineData(3, 6)]
    [InlineData(21, 0)]
    public void The_ARCs_a_blast_touches_share_its_lines(int arcs, int lines) => Assert.Equal(lines, ArcExplosionRules.LinesTo(arcs));

    [Fact]
    public void A_part_takes_what_met_it_the_nearest_more_and_one_behind_others_little()
    {
        // All 15 lines met it: 0.1 x 0.8 for each of three parts, and what met each.
        ArcBlastedPart[] reached = [new(Hull, 6, 200), new(Pivot, 9, 10), new(Frame, 0, 100)];
        IReadOnlyList<double> shares = ArcExplosionRules.PartShares(s_blast.Area, reached, 15, 1, 4);
        Assert.Equal(0, shares[Root]);
        Assert.Equal(0.05 * 0.8, shares[Frame], Precision);
        Assert.Equal((0.1 * 0.8) + (1.5 * 9 / 15), shares[Pivot], Precision);
        Assert.Equal((0.1 * 0.8) + (6.0 / 15), shares[Hull], Precision);
    }

    [Fact]
    public void A_part_takes_no_more_than_the_blast_and_less_at_its_edge()
    {
        Assert.Equal(1, ArcExplosionRules.PartShares(s_blast.Area, [new ArcBlastedPart(Hull, 15, 0)], 15, 1, 4)[Hull], Precision);
        Assert.Equal(0.8, ArcExplosionRules.PartShares(s_blast.Area, [new ArcBlastedPart(Hull, 15, 340)], 15, 1, 4)[Hull], Precision);
        Assert.All(ArcExplosionRules.PartShares(s_blast.Area, [], 15, 0, 4), share => Assert.Equal(0, share));
    }

    [Fact]
    public void A_spray_burns_the_nearest_parts_most_and_more_parts_more_in_all()
    {
        double[] health = [10, 10, 0, 10, 10, 10, 10];

        // One part takes it all. Of five, which take twice the damage in all, the nearest take half as much again as the middle one.
        Assert.Equal([0, 1, 0, 0, 0, 0, 0], ArcExplosionRules.Sprayed(health, [1], 5));
        AssertShares([0.4, 0.6, 0, 0.5, 0.3, 0.2, 0], ArcExplosionRules.Sprayed(health, [1, 3, 0, 2, 4, 5], 5));
        Assert.All(ArcExplosionRules.Sprayed(health, [], 5), share => Assert.Equal(0, share));

        // None takes more than the whole damage.
        Assert.Equal(1, ArcExplosionRules.Sprayed(health, [0, 1], 5)[0]);

        // Of an ARC whose parts' places are not known the unbroken ones take the same.
        AssertShares([0.4, 0.4, 0, 0.4, 0.4, 0.4, 0], ArcExplosionRules.Sprayed([10, 10, 0, 10, 10, 10, 0], 5));

        // Of a hundred parts only the 25 nearest take any, three times the damage in all.
        IReadOnlyList<double> many = ArcExplosionRules.Sprayed([.. Enumerable.Repeat(1.0, 100)], [.. Enumerable.Range(0, 100)], 5);
        Assert.Equal((25, 3.0), (many.Count(share => share > 0), Math.Round(many.Sum(), 5)));
        return;

        static void AssertShares(double[] expected, IReadOnlyList<double> shares) => Assert.All(shares.Zip(expected), pair => Assert.Equal(pair.Second, pair.First, Precision));
    }

    [Fact]
    public void Without_a_curve_the_share_drops_evenly()
    {
        BlastArea even = s_blast.Area with { Falloff = [] };

        Assert.Equal(0.75, ArcExplosionRules.Share(even, 75, 75), Precision);
        Assert.Equal(0, ArcExplosionRules.Share(even, 300, 300), Precision);
    }

    [Fact]
    public void A_player_takes_area_damage_that_a_shield_mitigates_by_the_zones_it_covers()
    {
        PlayerHit hit = ArcExplosionRules.PlayerHit(s_blast, 1)!;
        Assert.Null(hit.Zone);
        Assert.Equal(new PlayerDamagePart(ArcDamageType.Explosive, 60), Assert.Single(hit.Damage));

        PlayerDamageRules rules = ShippedContent.Value.PlayerDamage;
        Assert.Equal(60 * rules.DamageMultiplier, PlayerDamageCalculator.Damage(rules, hit, PlayerShield.None, 100).HealthDamage, Precision);
        PlayerShield shield = new(80, 80, 0.425, PlayerShield.CoverageOf(Enum.GetValues<ArmorZone>()), 10);
        Assert.Equal(34.5 * rules.DamageMultiplier, PlayerDamageCalculator.Damage(rules, hit, shield, 100).HealthDamage, Precision);
        Assert.Equal(48, Assert.Single(ArcExplosionRules.PlayerHit(s_blast, 0.8)!.Damage).Amount, Precision);
        Assert.Null(ArcExplosionRules.PlayerHit(s_blast, 0));
    }

    [Fact]
    public void Each_part_an_arc_blast_reaches_takes_its_share_and_then_what_the_others_pass_on()
    {
        ArcDamageModel wasp = ArcDamageCalculatorTests.Wasp;
        double[] shares = new double[wasp.Parts.Count];
        (shares[0], shares[1], shares[5]) = (1, 0.5, 0.2);
        ArcDamageOutcome outcome = ArcExplosionRules.Damage(s_rules, wasp, ArcDamageCalculator.FullHealth(wasp), [new ArcAttackDamage(ArcDamageType.Explosive, 10)], shares);

        double frame = 10 * Taken(wasp, 0);
        double armor = 5 * Taken(wasp, 1);
        double thruster = 2 * Taken(wasp, 5);
        double passed = (armor * ToFrame(wasp, 1)) + (thruster * ToFrame(wasp, 5));
        Assert.Equal([0, 1, 5, 0], outcome.Changes.Select(change => change.PartId));
        Assert.Equal([false, false, false, true], outcome.Changes.Select(change => change.Propagated));
        Assert.Equal([frame, armor, thruster, passed], outcome.Changes.Select(change => Math.Round(change.Taken, 9)), (expected, actual) => Math.Abs(expected - actual) < Precision);
        Assert.Equal(110 - frame - passed, outcome.Changes[^1].Health, Precision);
        Assert.Equal((17.0, false), (outcome.RawDamage, outcome.FrameDestroyed));
    }

    [Fact]
    public void A_blast_that_breaks_the_frame_destroys_the_arc_and_a_wreck_takes_nothing()
    {
        double[] health = ArcDamageCalculator.FullHealth(Ball);
        ArcDamageOutcome outcome = ArcExplosionRules.Damage(s_rules, Ball, health, s_blast.Damage, [0, 1, 0, 0]);

        Assert.True(outcome.FrameDestroyed);
        Assert.Equal((Frame, 0.0, ArcDamageReason.Destroyed), (outcome.Changes[0].PartId, outcome.Changes[0].Health, outcome.Changes[0].Reason));
        outcome.ApplyTo(health);
        Assert.Same(ArcDamageOutcome.None, ArcExplosionRules.Damage(s_rules, Ball, health, s_blast.Damage, [1, 1, 1, 1]));
        Assert.Throws<ArgumentException>(() => ArcExplosionRules.Damage(s_rules, Ball, health, s_blast.Damage, [1]));
    }

    [Fact]
    public void Its_own_blast_breaks_the_frame_and_the_base_group_without_counting_as_damage()
    {
        double[] health = ArcDamageCalculator.FullHealth(Ball);
        ArcDamageOutcome outcome = ArcExplosionRules.SelfDestruct(s_blast, Ball, health);

        Assert.True(outcome.FrameDestroyed);
        Assert.Equal([Frame, Root], outcome.Changes.Select(change => change.PartId));
        Assert.All(outcome.Changes, change => Assert.Equal((0.0, 0.0, ArcDamageReason.ChainDestroyed, false), (change.Health, change.Change, change.Reason, change.Propagated)));
        outcome.ApplyTo(health);
        Assert.Equal([0, 0, 100, 20], health);
        Assert.Same(ArcDamageOutcome.None, ArcExplosionRules.SelfDestruct(s_blast, Ball, health));
    }

    [Fact]
    public void It_works_while_enough_of_its_parts_are_unbroken_however_damaged()
    {
        Assert.True(ArcExplosionRules.Works(s_blast, [1000, 0.5, 100, 20]));
        Assert.False(ArcExplosionRules.Works(s_blast, [1000, 0, 100, 20]));

        ArcExplosion half = s_blast with { PartIds = [Frame, Pivot, Hull], RequiredIntactness = 0.5 };
        Assert.True(ArcExplosionRules.Works(half, [1000, 0, 0, 20]));
        Assert.False(ArcExplosionRules.Works(half, [1000, 0, 0, 0]));
    }

    [Fact]
    public void A_share_is_spread_evenly_over_the_unbroken_parts()
    {
        Assert.Equal([0.2, 0.2, 0, 0.2, 0.2], ArcExplosionRules.Spread([1, 2, 0, 3, 4], 0.8));
        Assert.Equal([0, 0], ArcExplosionRules.Spread([0, 0], 1));
    }

    private static double Taken(ArcDamageModel model, int part) => 1 - s_rules.Resistance(model.Parts[part].ResistanceGroup, ArcDamageType.Explosive);

    private static double ToFrame(ArcDamageModel model, int part)
    {
        ArcPropagation shares = s_rules.PropagationOf(model.Parts[part].ResistanceGroup, model.Parts[part].PreferParent);
        return Math.Min(shares.Frame + shares.Parent, 1);
    }

    private static ArcDamagePart Part(int id, ArcResistanceGroup group, int parent, double health) =>
        new(id, $"Bone_{id}", [], group, parent, health, false, false, group == ArcResistanceGroup.Critical, false);
}
