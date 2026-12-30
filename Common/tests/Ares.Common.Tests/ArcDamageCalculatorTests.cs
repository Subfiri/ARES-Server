using Ares.Common.Game.Enemies;
using Ares.Common.Game.Inventory;
using Ares.Common.Testing;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;

namespace Ares.Common.Tests;

/// <summary>
/// <see cref="ArcDamageCalculator"/> on a Wasp-shaped model (frame 110, four thrusters of 30, a core of 1300, weapons of
/// 1000 that cannot break) with the shipped damage rules and the Ferro I's damage values.
/// </summary>
public sealed class ArcDamageCalculatorTests
{
    private const int Frame = 0;
    private const int ArmorLeft = 1;
    private const int Core = 3;
    private const int ThrusterLeftFront = 5;
    private const int ThrusterLeftRear = 6;
    private const int WeaponLeft = 9;
    private const double Close = 300;
    private const double Mid = 3000;
    private const double Precision = 1e-5;

    private static readonly ArcDamageRules s_rules = ShippedContent.Value.ArcDamage;

    /// <summary>The Ferro I: 40 damage, x1.2 up to 5 m, x1.001 from 15 m to 180 m, x0.6 at 200 m.</summary>
    internal static ShotDamage FerroI { get; } = Shot(SyntheticFirearms.Ferro.Damage);

    /// <summary>A model shaped like the Wasp's: every part hangs from the frame; a health group per thruster and one for both weapons.</summary>
    internal static ArcDamageModel Wasp { get; } = new("/Game/Enemies/C_Wasp.C_Wasp_C", Frame,
    [
        Part(Frame, "Frame_01", ArcResistanceGroup.Normal, -1, 110),
        Part(ArmorLeft, "Armor_Side_L_01", ArcResistanceGroup.Normal, 0, 100),
        Part(2, "Armor_Side_R_01", ArcResistanceGroup.Normal, 0, 100),
        Part(Core, "Core_01", ArcResistanceGroup.Critical, 0, 1300, critical: true),
        Part(4, "Head_01", ArcResistanceGroup.Fragile, 0, 1000),
        Part(ThrusterLeftFront, "Thruster_L_01", ArcResistanceGroup.Fragile, 0, 30, thruster: true),
        Part(ThrusterLeftRear, "Thruster_L_02", ArcResistanceGroup.Fragile, 0, 30, thruster: true),
        Part(7, "Thruster_R_01", ArcResistanceGroup.Fragile, 0, 30, thruster: true),
        Part(8, "Thruster_R_02", ArcResistanceGroup.Fragile, 0, 30, thruster: true),
        Part(WeaponLeft, "Weapon_LightRifle_L_01", ArcResistanceGroup.Sturdy, 0, 1000, indestructible: true),
        Part(10, "Weapon_LightRifle_R_01", ArcResistanceGroup.Sturdy, 0, 1000, indestructible: true),
    ],
    [
        new ArcHealthGroup([Frame], -1, 1),
        new ArcHealthGroup([ThrusterLeftFront], 0, 1),
        new ArcHealthGroup([7], 0, 1),
        new ArcHealthGroup([ThrusterLeftRear], 0, 1),
        new ArcHealthGroup([8], 0, 1),
        new ArcHealthGroup([WeaponLeft, 10], 0, 1),
    ],
    [
        new ArcCollisionClass(ArcCollisionType.VerySmall, 20, null, true),
        new ArcCollisionClass(ArcCollisionType.Small, 100, null, true),
        new ArcCollisionClass(ArcCollisionType.Medium, 300, null, true),
        new ArcCollisionClass(ArcCollisionType.VeryHeavy, 800, null, true),
    ], CanFly: true);

    [Theory]
    [InlineData(Close, 57.6)]
    [InlineData(Mid, 48.048)]
    public void A_thruster_hit_breaks_the_thruster_and_the_frame_takes_the_whole_hit(double distance, double damage)
    {
        double[] health = ArcDamageCalculator.FullHealth(Wasp);
        ArcDamageOutcome hit = ArcDamageCalculator.Shoot(s_rules, Wasp, health, ThrusterLeftFront, FerroI, distance);

        Assert.Equal(damage, hit.TakenDamage, Precision);
        Assert.Equal(ArcDamageSeverity.Effective, hit.Severity);
        Assert.Collection(hit.Changes,
            thruster =>
            {
                Assert.Equal((ThrusterLeftFront, 0.0, -30.0, ArcDamageReason.Destroyed, false), (thruster.PartId, thruster.Health, thruster.Change, thruster.Reason, thruster.Propagated));
                Assert.Equal(damage, thruster.Taken, Precision);
            },
            frame =>
            {
                Assert.Equal((Frame, ArcDamageReason.Damaged, ArcDamageSeverity.Normal, true), (frame.PartId, frame.Reason, frame.Severity, frame.Propagated));
                Assert.Equal(110 - damage, frame.Health, Precision);
                Assert.Equal(damage, frame.Taken, Precision);
            });
        Assert.False(hit.FrameDestroyed);
    }

    [Theory]
    [InlineData(Close, 48.0, 72.0)]
    [InlineData(Mid, 40.04, 60.06)]
    public void Frame_and_core_hits_follow_their_resistance_groups(double distance, double frameDamage, double coreDamage)
    {
        double[] health = ArcDamageCalculator.FullHealth(Wasp);
        ArcDamageOutcome frame = ArcDamageCalculator.Shoot(s_rules, Wasp, health, Frame, FerroI, distance);
        ArcDamageOutcome core = ArcDamageCalculator.Shoot(s_rules, Wasp, health, Core, FerroI, distance);

        Assert.Equal(frameDamage, Assert.Single(frame.Changes).Taken, Precision);
        Assert.Equal(ArcDamageSeverity.Normal, frame.Severity);
        Assert.Equal(coreDamage, core.TakenDamage, Precision);
        Assert.Equal(ArcDamageSeverity.EffectiveCritical, core.Severity);
        Assert.Equal([Core, Frame], core.Changes.Select(change => change.PartId));
        Assert.Equal(110 - coreDamage, core.Changes[1].Health, Precision);
    }

    [Fact]
    public void Two_close_thruster_hits_destroy_the_wasp_through_its_frame()
    {
        double[] health = ArcDamageCalculator.FullHealth(Wasp);
        ArcDamageCalculator.Shoot(s_rules, Wasp, health, ThrusterLeftFront, FerroI, Close).ApplyTo(health);
        ArcDamageOutcome second = ArcDamageCalculator.Shoot(s_rules, Wasp, health, ThrusterLeftRear, FerroI, Close);

        Assert.True(second.FrameDestroyed);
        ArcPartChange frame = second.Changes.Single(change => change.PartId == Frame);
        Assert.Equal((0.0, ArcDamageReason.Destroyed), (frame.Health, frame.Reason));
        Assert.Equal(-(110 - 57.6), frame.Change, Precision);

        // The frame's group takes its subgroups along: the two standing thrusters and both weapons.
        Assert.Equal([7, 8, WeaponLeft, 10], second.Changes.Where(change => change.Reason == ArcDamageReason.GroupDestroyed).Select(change => change.PartId).Order());
        Assert.Equal(ArcDamageOutcome.None, ArcDamageCalculator.Shoot(s_rules, Wasp, Applied(health, second), Core, FerroI, Close));
    }

    [Fact]
    public void Two_mid_range_thruster_hits_leave_the_frame_standing_at_about_14()
    {
        double[] health = ArcDamageCalculator.FullHealth(Wasp);
        ArcDamageCalculator.Shoot(s_rules, Wasp, health, ThrusterLeftFront, FerroI, Mid).ApplyTo(health);
        ArcDamageOutcome second = ArcDamageCalculator.Shoot(s_rules, Wasp, health, ThrusterLeftRear, FerroI, Mid);
        second.ApplyTo(health);

        Assert.False(second.FrameDestroyed);
        Assert.Equal(110 - (2 * 48.048), health[Frame], Precision);
        Assert.Equal((0.0, 0.0), (health[ThrusterLeftFront], health[ThrusterLeftRear]));
        Assert.Equal(ArcDamageOutcome.None, ArcDamageCalculator.Shoot(s_rules, Wasp, health, ThrusterLeftFront, FerroI, Mid));
    }

    [Fact]
    public void Sturdy_weapons_resist_and_keep_a_sliver_of_health()
    {
        double[] health = ArcDamageCalculator.FullHealth(Wasp);
        health[WeaponLeft] = 5;
        ArcDamageOutcome hit = ArcDamageCalculator.Shoot(s_rules, Wasp, health, WeaponLeft, FerroI, Mid);

        // 40.04 x (1 - 0.6) = 16.016: at most 0.3 of the raw damage would be ineffective; 0.4 is normal.
        Assert.Equal(16.016, hit.TakenDamage, Precision);
        Assert.Equal(ArcDamageSeverity.Normal, hit.Severity);
        Assert.Equal((0.0001, ArcDamageReason.Damaged), (hit.Changes[0].Health, hit.Changes[0].Reason));
        Assert.Equal(110 - 16.016, hit.Changes[1].Health, Precision);
    }

    [Fact]
    public void Armor_parts_take_the_armor_piercing_and_pass_on_the_armor_propagation()
    {
        ArcDamageModel armored = Wasp with { Parts = [.. Wasp.Parts.Select(part => part.PartId == ArmorLeft ? part with { ResistanceGroup = ArcResistanceGroup.Armor } : part)] };
        double[] health = ArcDamageCalculator.FullHealth(armored);
        ArcDamageOutcome ferro = ArcDamageCalculator.Shoot(s_rules, armored, health, ArmorLeft, FerroI, Mid);
        ArcDamageOutcome weak = ArcDamageCalculator.Shoot(s_rules, armored, health, ArmorLeft, Shot(FerroI.Damage with { AiArmorMultiplier = 0.2, AiArmorPropagation = 0.1 }), Mid);

        // Ferro I: resistance 1 - 1.5 x 0.4 = 0.4, so 40.04 x 0.6 = 24.024; the armor's frame share becomes the weapon's armor propagation, 1.
        Assert.Equal(24.024, ferro.TakenDamage, Precision);
        Assert.Equal(24.024, ferro.Changes[1].Taken, Precision);

        // A weak gun: resistance 1 - 0.2 x 0.4 = 0.92 leaves 3.2032, ineffective; the frame gets 10 %.
        Assert.Equal(40.04 * 0.08, weak.TakenDamage, Precision);
        Assert.Equal(ArcDamageSeverity.Ineffective, weak.Severity);
        Assert.Equal(40.04 * 0.08 * 0.1, weak.Changes[1].Taken, Precision);
    }

    [Fact]
    public void Frame_damage_from_collisions_and_self_destruct_hits_the_frame_alone()
    {
        double[] health = ArcDamageCalculator.FullHealth(Wasp);
        ArcCollisionClass? small = ArcDamageCalculator.CollisionClass(Wasp, 266);
        Assert.Equal(ArcCollisionType.Small, small?.Type);
        Assert.Null(ArcDamageCalculator.CollisionClass(Wasp, 20));
        Assert.Equal(ArcCollisionType.VeryHeavy, ArcDamageCalculator.CollisionClass(Wasp, 5000)?.Type);

        double damage = ShippedContent.Value.ArcProfiles[Arcs.Wasp].Damage.CollisionDamage[small!.Type];
        ArcDamageOutcome bump = ArcDamageCalculator.DamageFrame(Wasp, health, damage);
        Assert.Equal((Frame, 100.0, ArcDamageReason.Damaged), (Assert.Single(bump.Changes).PartId, bump.Changes[0].Health, bump.Changes[0].Reason));

        ArcDamageOutcome destruct = ArcDamageCalculator.DamageFrame(Wasp, Applied(health, bump), double.MaxValue);
        Assert.True(destruct.FrameDestroyed);
        Assert.Equal(7, destruct.Changes.Count);
    }

    [Fact]
    public void Destroying_a_part_breaks_it_whatever_its_immunity_in_one_change_and_breaks_its_group()
    {
        ArcDamageModel immune = Wasp with { Parts = [.. Wasp.Parts.Select(part => part.PartId == Frame ? part with { Indestructible = true } : part)] };
        double[] health = ArcDamageCalculator.FullHealth(immune);
        Assert.Equal(0.0001, Assert.Single(ArcDamageCalculator.DamageFrame(immune, health, double.MaxValue).Changes).Health);

        ArcDamageOutcome kill = ArcDamageCalculator.DestroyPart(immune, health, Frame);
        Assert.True(kill.FrameDestroyed);
        Assert.Equal((Frame, 0.0, -110.0, ArcDamageReason.Destroyed, false), (kill.Changes[0].PartId, kill.Changes[0].Health, kill.Changes[0].Change, kill.Changes[0].Reason, kill.Changes[0].Propagated));
        Assert.All(kill.Changes.Skip(1), change => Assert.Equal(ArcDamageReason.GroupDestroyed, change.Reason));
        Assert.Equal([ThrusterLeftFront, ThrusterLeftRear, 7, 8, WeaponLeft, 10], kill.Changes.Skip(1).Select(change => change.PartId).Order());
        Assert.Equal(ArcDamageOutcome.None, ArcDamageCalculator.DestroyPart(immune, Applied(health, kill), Frame));

        ArcDamageOutcome weapon = ArcDamageCalculator.DestroyPart(Wasp, health, WeaponLeft);
        Assert.False(weapon.FrameDestroyed);
        Assert.Equal((WeaponLeft, 0.0, ArcDamageReason.Destroyed), (Assert.Single(weapon.Changes).PartId, weapon.Changes[0].Health, weapon.Changes[0].Reason));
    }

    [Theory]
    [InlineData(40, 70)]
    [InlineData(200, 0)]
    public void A_group_that_breaks_damages_the_frame_by_its_destruction_damage(double damage, double left)
    {
        ArcDamageModel model = Wasp with { HealthGroups = [.. Wasp.HealthGroups, new ArcHealthGroup([Core], 0, 1) { DestructionDamage = damage }] };

        ArcDamageOutcome outcome = ArcDamageCalculator.DestroyPart(model, ArcDamageCalculator.FullHealth(model), Core);

        Assert.Equal(left, Applied(ArcDamageCalculator.FullHealth(model), outcome)[Frame], Precision);
        Assert.Equal(left <= 0, outcome.FrameDestroyed);
    }

    [Fact]
    public void Armor_bypass_damage_meets_no_resistance_and_armor_only_damage_does_not_reach_an_arc()
    {
        Assert.Equal(0, s_rules.Resistance(ArcResistanceGroup.Sturdy, ArcDamageType.ArmorBypass));
        Assert.Equal(0, s_rules.Resistance(ArcResistanceGroup.WeakPoint, ArcDamageType.ArmorBypass));
        Assert.Equal(1, s_rules.Resistance(ArcResistanceGroup.Fragile, ArcDamageType.ArmorOnly));
        Assert.Throws<ArgumentOutOfRangeException>(() => s_rules.Resistance(ArcResistanceGroup.Normal, (ArcDamageType)99));
    }

    [Fact]
    public void Falloff_follows_the_curve_and_is_capped()
    {
        Assert.Equal(1.2, ArcDamageCalculator.Falloff(s_rules, FerroI, 0), 1e-6);
        Assert.Equal((1.2f + 1.001f) / 2, ArcDamageCalculator.Falloff(s_rules, FerroI, 1000), 1e-6);
        Assert.Equal(0.6, ArcDamageCalculator.Falloff(s_rules, FerroI, 1e6), 1e-6);
        Assert.Equal(1, ArcDamageCalculator.Falloff(s_rules, Shot(FerroI.Damage with { Falloff = [] }), 1000));
        ShotDamage hot = Shot(FerroI.Damage with { Falloff = [new FloatCurveKey(0, 5, CurveInterpolation.Constant, 0, 0)] });
        Assert.Equal(s_rules.MaxFalloff, ArcDamageCalculator.Falloff(s_rules, hot, 10));
        FloatCurveKey[] cubic = [new(0, 0, CurveInterpolation.Cubic, 0, 0), new(10, 1, CurveInterpolation.Linear, 0, 0)];
        Assert.Equal(0.5, ArcDamageCalculator.Evaluate(cubic, 5, 0), Precision);
        Assert.Equal(ThrusterLeftRear, ArcDamageCalculator.PartOfBone(Wasp, "Thruster_L_02")?.PartId);
        Assert.Equal(ThrusterLeftRear, ArcDamageCalculator.HitPart(Wasp, "Thruster_L_02")?.PartId);

        // An unknown bone hits nothing, unless the ARC has only one part.
        Assert.Null(ArcDamageCalculator.HitPart(Wasp, "None"));
        Assert.Equal(Wasp.Parts[0], ArcDamageCalculator.HitPart(Wasp with { Parts = [Wasp.Parts[0]] }, "None"));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_falloff_distance_clamps_to_minimum_distance(double distance)
    {
        double expected = ArcDamageCalculator.Falloff(s_rules, FerroI, 1);
        double actual = ArcDamageCalculator.Falloff(s_rules, FerroI, distance);

        Assert.True(double.IsFinite(actual));
        Assert.Equal(expected, actual, Precision);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_physical_damage_inflicts_no_damage(double physical)
    {
        double[] health = ArcDamageCalculator.FullHealth(Wasp);
        ShotDamage invalid = Shot(FerroI.Damage with { Physical = physical });

        ArcDamageOutcome outcome = ArcDamageCalculator.Shoot(s_rules, Wasp, health, Frame, invalid, Close);

        Assert.Equal(ArcDamageOutcome.None, outcome);
        Assert.Equal(110, health[Frame], Precision);
    }

    [Fact]
    public void Weapon_damage_multipliers_apply_to_weak_spots_falloff_and_player_shields()
    {
        WeaponModifiers bonus = new(
            new Dictionary<WeaponStat, WeaponStatModifier>
            {
                [WeaponStat.AiWeakSpotDamageMultiplier] = new(0, 1.25, 1),
                [WeaponStat.FalloffDamageMultiplier] = new(0, 0.5, 1),
                [WeaponStat.PlayerArmorDamageBonus] = new(0.2, 1, 1),
            },
            null,
            null,
            0);
        WeaponModifierSum modifiers = new([bonus]);
        FirearmStats stats = FirearmStats.Of(SyntheticFirearms.Ferro with { Upgrades = [bonus] }, 0, []);

        // At long range (200 m -> 0.6 curve < 1), FalloffDamageMultiplier 0.5 halves the falloff to 0.3.
        Assert.Equal(0.3, ArcDamageCalculator.Falloff(s_rules, stats.Damage, 1e6), 1e-6);
        Assert.Equal(0.2, stats.Damage.PlayerShieldBonus, 1e-6);

        // Weak-spot / critical multiplier scales core hit damage by 1.25x compared to unmodified Ferro I.
        double[] baseHealth = ArcDamageCalculator.FullHealth(Wasp);
        double[] modHealth = ArcDamageCalculator.FullHealth(Wasp);
        ArcDamageOutcome baseCore = ArcDamageCalculator.Shoot(s_rules, Wasp, baseHealth, Core, FerroI, Close);
        ArcDamageOutcome modCore = ArcDamageCalculator.Shoot(s_rules, Wasp, modHealth, Core, stats.Damage, Close);
        Assert.Equal(baseCore.TakenDamage * 1.25, modCore.TakenDamage, Precision);

        // Non-finite charge on ShotDamage.At leaves damage finite and unchanged.
        ShotDamage charged = new(FerroI.Damage with { ByCharge = [new FloatCurveKey(0, 0.5f, CurveInterpolation.Linear, 0, 0), new FloatCurveKey(1, 2f, CurveInterpolation.Linear, 0, 0)] }, modifiers);
        Assert.Equal(charged.Damage.Physical, charged.At(double.NaN).Damage.Physical, Precision);
    }

    private static double[] Applied(double[] health, ArcDamageOutcome outcome)
    {
        double[] copy = [.. health];
        outcome.ApplyTo(copy);
        return copy;
    }

    private static ShotDamage Shot(FirearmDamage damage) => new(damage, new WeaponModifierSum([]));

    private static ArcDamagePart Part(int id, string bone, ArcResistanceGroup group, int parent, double health, bool critical = false, bool thruster = false, bool indestructible = false) =>
        new(id, bone, [], group, parent, health, indestructible, thruster, critical, PreferParent: false);
}
