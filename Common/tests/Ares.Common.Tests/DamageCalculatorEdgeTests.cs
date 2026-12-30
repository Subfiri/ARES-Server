using Ares.Common.Game.Enemies;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Players;
using Ares.Common.Testing;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;

namespace Ares.Common.Tests;

public sealed class DamageCalculatorEdgeTests
{
    private static readonly ArcDamageRules s_arcRules = ShippedContent.Value.ArcDamage;
    private static readonly PlayerDamageRules s_playerRules = ShippedContent.Value.PlayerDamage with { Lethal = false };

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(0)]
    [InlineData(-10)]
    public void Arc_damage_frame_returns_none_for_non_finite_or_non_positive_damage(double damage)
    {
        ArcDamageModel model = ArcDamageCalculatorTests.Wasp;
        double[] health = ArcDamageCalculator.FullHealth(model);

        Assert.Same(ArcDamageOutcome.None, ArcDamageCalculator.DamageFrame(model, health, damage));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(0)]
    [InlineData(-1)]
    public void Arc_shoot_returns_none_for_non_finite_or_non_positive_weak_spot_multiplier(double weakSpotMultiplier)
    {
        ArcDamageModel model = ArcDamageCalculatorTests.Wasp;
        double[] health = ArcDamageCalculator.FullHealth(model);
        ShotDamage shot = ArcDamageCalculatorTests.FerroI with
        {
            Damage = ArcDamageCalculatorTests.FerroI.Damage with { AiWeakSpotMultiplier = weakSpotMultiplier },
        };

        Assert.Same(ArcDamageOutcome.None, ArcDamageCalculator.Shoot(s_arcRules, model, health, 3, shot, 300));
    }

    [Fact]
    public void Arc_shoot_and_destroy_validate_part_id_and_health_length()
    {
        ArcDamageModel model = ArcDamageCalculatorTests.Wasp;
        double[] health = ArcDamageCalculator.FullHealth(model);

        Assert.Throws<ArgumentOutOfRangeException>(() => ArcDamageCalculator.Shoot(s_arcRules, model, health, -1, ArcDamageCalculatorTests.FerroI, 300));
        Assert.Throws<ArgumentOutOfRangeException>(() => ArcDamageCalculator.Shoot(s_arcRules, model, health, model.Parts.Count, ArcDamageCalculatorTests.FerroI, 300));
        Assert.Throws<ArgumentOutOfRangeException>(() => ArcDamageCalculator.DestroyPart(model, health, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ArcDamageCalculator.DestroyPart(model, health, model.Parts.Count));
        Assert.Throws<ArgumentException>(() => ArcDamageCalculator.DamageFrame(model, [], 10));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Player_damage_skips_parts_with_non_finite_bone_multiplier(double boneMultiplier)
    {
        PlayerHit hit = new([new PlayerDamagePart(ArcDamageType.Blunt, 10)], ArmorZone.Body, boneMultiplier, 1, false);
        PlayerDamageOutcome outcome = PlayerDamageCalculator.Damage(s_playerRules, hit, PlayerShield.None, 100);

        Assert.Equal(0, outcome.RawDamage);
        Assert.Equal(0, outcome.HealthDamage);
        Assert.Equal(100, outcome.CurrentHealth);
    }

    [Fact]
    public void Player_damage_treats_nan_resistance_as_zero()
    {
        PlayerHit hit = new([new PlayerDamagePart(ArcDamageType.Blunt, 10)], ArmorZone.Body, 1, 1, false);
        Dictionary<ArcDamageType, double> resistances = new() { [ArcDamageType.Blunt] = double.NaN };
        PlayerDamageOutcome outcome = PlayerDamageCalculator.Damage(s_playerRules, hit, PlayerShield.None, 100, resistances);

        Assert.Equal(10, outcome.RawDamage);
        Assert.Equal(10, outcome.HealthDamage);
        Assert.Equal(90, outcome.CurrentHealth);
    }

    [Fact]
    public void Player_damage_ignores_non_finite_and_non_positive_damage_parts()
    {
        PlayerHit hit = new(
        [
            new PlayerDamagePart(ArcDamageType.Blunt, double.NaN),
            new PlayerDamagePart(ArcDamageType.Blunt, double.PositiveInfinity),
            new PlayerDamagePart(ArcDamageType.Melee, -5),
        ], ArmorZone.Body, 1, 1, false);

        PlayerDamageOutcome outcome = PlayerDamageCalculator.Damage(s_playerRules, hit, PlayerShield.None, 100);

        Assert.Equal(0, outcome.RawDamage);
        Assert.Equal(100, outcome.CurrentHealth);
    }
}
