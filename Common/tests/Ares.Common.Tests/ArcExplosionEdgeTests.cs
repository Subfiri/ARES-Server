using Ares.Common.Game.Enemies;
using Ares.Common.Game.Players;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Common.Tests;

public sealed class ArcExplosionEdgeTests
{
    private static readonly ArcDamageRules s_rules = ShippedContent.Value.ArcDamage;

    private static ArcExplosion Explosion(params ArcAttackDamage[] damage) => new(
        0, "Explode", [0], 1, true, "/Game/CSM.CSM_C", 0.5, 3, "/Game/GA.GA_C", 0.1, "/Game/GE.GE_C",
        damage,
        new BlastArea("/Game/GETT.GETT_C", 300, [], true),
        [0]);

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(0)]
    [InlineData(-0.5)]
    public void Player_hit_returns_null_for_non_finite_or_non_positive_share(double share)
    {
        ArcExplosion blast = Explosion(new ArcAttackDamage(ArcDamageType.Explosive, 50));

        Assert.Null(ArcExplosionRules.PlayerHit(blast, share));
    }

    [Fact]
    public void Player_hit_filters_out_non_finite_and_non_positive_damage_amounts()
    {
        ArcExplosion blast = Explosion(
            new ArcAttackDamage(ArcDamageType.Explosive, double.NaN),
            new ArcAttackDamage(ArcDamageType.Explosive, double.PositiveInfinity),
            new ArcAttackDamage(ArcDamageType.Blunt, 0),
            new ArcAttackDamage(ArcDamageType.Blunt, -10));

        Assert.Null(ArcExplosionRules.PlayerHit(blast, 1));
    }

    [Fact]
    public void Player_hit_keeps_valid_positive_damage_part()
    {
        ArcExplosion blast = Explosion(
            new ArcAttackDamage(ArcDamageType.Explosive, 40),
            new ArcAttackDamage(ArcDamageType.Blunt, double.NaN));

        PlayerHit? hit = ArcExplosionRules.PlayerHit(blast, 0.5);

        Assert.NotNull(hit);
        PlayerDamagePart part = Assert.Single(hit.Damage);
        Assert.Equal(ArcDamageType.Explosive, part.Type);
        Assert.Equal(20, part.Amount, 6);
    }

    [Fact]
    public void Damage_skips_non_finite_shares_and_non_finite_damage()
    {
        ArcDamageModel model = ArcDamageCalculatorTests.Wasp;
        double[] health = ArcDamageCalculator.FullHealth(model);
        double[] badShares = [.. Enumerable.Repeat(0.0, model.Parts.Count)];
        badShares[0] = double.NaN;
        badShares[1] = double.PositiveInfinity;

        ArcDamageOutcome shareOutcome = ArcExplosionRules.Damage(
            s_rules, model, health, [new ArcAttackDamage(ArcDamageType.Explosive, 50)], badShares);

        Assert.Equal(0, shareOutcome.RawDamage);
        Assert.Equal(0, shareOutcome.TakenDamage);
        Assert.Empty(shareOutcome.Changes);
        Assert.False(shareOutcome.FrameDestroyed);

        double[] validShares = [.. Enumerable.Repeat(0.0, model.Parts.Count)];
        validShares[0] = 1;
        ArcDamageOutcome damageOutcome = ArcExplosionRules.Damage(
            s_rules, model, health, [new ArcAttackDamage(ArcDamageType.Explosive, double.PositiveInfinity)], validShares);

        Assert.Equal(0, damageOutcome.RawDamage);
        Assert.Equal(0, damageOutcome.TakenDamage);
        Assert.Empty(damageOutcome.Changes);
        Assert.False(damageOutcome.FrameDestroyed);
    }

    [Fact]
    public void Share_and_spread_handle_zero_radius_nan_and_all_broken_parts()
    {
        BlastArea zeroRadius = new("/Game/GETT.GETT_C", 0, [], true);
        BlastArea normal = new("/Game/GETT.GETT_C", 300, [], true);

        Assert.Equal(0, ArcExplosionRules.Share(zeroRadius, 0, 0));
        Assert.Equal(0, ArcExplosionRules.Share(normal, double.NaN, 0));
        Assert.Equal(0, ArcExplosionRules.Share(normal, 301, 0));
        Assert.All(ArcExplosionRules.Spread([0, -1, 0], 1), share => Assert.Equal(0, share));
    }

    [Fact]
    public void Damage_validates_health_and_shares_lengths()
    {
        ArcDamageModel model = ArcDamageCalculatorTests.Wasp;
        double[] health = ArcDamageCalculator.FullHealth(model);

        Assert.Throws<ArgumentException>(() =>
            ArcExplosionRules.Damage(s_rules, model, health, [], []));
    }
}
