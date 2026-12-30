using Ares.Common.Game.Inventory;
using Ares.Common.Testing;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Inventory.Handling;
using Ares.Structs.Game.Inventory;
using static Ares.Raid.Tests.World.HandlingRig;

namespace Ares.Raid.Tests.World;

/// <summary>
/// Deterministic unit tests for extended magazine, muzzle, barrel, choke, silencer, and remaining grip modifiers
/// grounded in <c>weapon-mods.json</c>, plus reload/zoom divide-by-zero guards. Does not depend on <c>TestGameData.Raid</c>.
/// </summary>
public sealed class WeaponModAndReloadEdgeTests
{
    private const double Tolerance = 0.004;
    private static readonly Guid s_gun = Guid.NewGuid();

    private static readonly RecoilProfile s_recoil = new(
        [Key(0, 0), Key(4, 4)],
        new RecoilRange(-1, 1),
        [Key(0, 0), Key(4, 8)],
        new RecoilRange(1, 3),
        SwingSpeed: 4,
        RecoverySeconds: 0.2,
        RecoveryDelaySeconds: 0,
        ZoomGainMultiplier: 0.5,
        LerpSpeed: 0.25,
        Samples: 4);

    [Theory]
    [InlineData("MagazineLight_Extended_01", 5)]
    [InlineData("MagazineLight_Extended_02", 10)]
    [InlineData("MagazineLight_Extended_03", 15)]
    [InlineData("MagazineMedium_Extended_01", 4)]
    [InlineData("MagazineMedium_Extended_02", 8)]
    [InlineData("MagazineMedium_Extended_03", 12)]
    [InlineData("MagazineShotgun_Extended_01", 2)]
    [InlineData("MagazineShotgun_Extended_02", 4)]
    [InlineData("MagazineShotgun_Extended_03", 6)]
    public void Extended_magazines_add_expected_clip_size(string modName, int addedRounds)
    {
        WeaponModDefinition mag = Mod(modName, new Dictionary<WeaponStat, WeaponStatModifier>
        {
            [WeaponStat.ClipSize] = new(addedRounds, 1, 1),
        });
        FirearmDefinition baseFirearm = SyntheticFirearms.Ferro with { ClipSize = 10 };

        FirearmStats stats = FirearmStats.Of(baseFirearm, 0, [mag]);

        Assert.Equal(10 + addedRounds, stats.ClipSize);
    }

    [Theory]
    [InlineData("AngledGrip01", 1.0, 0.8)]
    [InlineData("AngledGrip02", 1.0, 0.7)]
    [InlineData("VerticalGrip01", 0.8, 1.0)]
    [InlineData("VerticalGrip02", 0.7, 1.0)]
    public void Tier_one_and_two_grips_scale_vertical_and_horizontal_recoil(string modName, double verticalAddMultiply, double horizontalAddMultiply)
    {
        Dictionary<WeaponStat, WeaponStatModifier> stats = new();
        if (verticalAddMultiply != 1.0)
        {
            stats[WeaponStat.VerticalRecoil] = new(0, verticalAddMultiply, 1);
        }

        if (horizontalAddMultiply != 1.0)
        {
            stats[WeaponStat.HorizontalRecoil] = new(0, horizontalAddMultiply, 1);
        }

        WeaponModDefinition grip = Mod(modName, stats);
        FirearmStats gun = FirearmStats.Of(SyntheticFirearms.Ferro with { FireRate = 60, Recoil = s_recoil }, 0, [grip]);
        WeaponRecoil recoil = new WeaponRecoil().Advance(Tick(0, gun, s_gun) with { Fired = true });

        Assert.Equal(2 * verticalAddMultiply, Read(recoil.Values(), WeaponHandlingFields.RecoilPitchField, -WeaponHandlingFields.MostRecoil, WeaponHandlingFields.MostRecoil), Tolerance);
        Assert.Equal(-1 * horizontalAddMultiply, Read(recoil.Values(), WeaponHandlingFields.RecoilYawField, -WeaponHandlingFields.MostRecoil, WeaponHandlingFields.MostRecoil), Tolerance);
    }

    [Theory]
    [InlineData("Muzzle_Brake_03", 1.2)]
    [InlineData("Muzzle_Compensator_03", 1.2)]
    [InlineData("Muzzle_Silencer_03", 1.2)]
    [InlineData("ShotgunMuzzle_Choke_03", 1.2)]
    public void Tier_three_muzzles_scale_burn_rate(string modName, double burnRateAddMultiply)
    {
        WeaponModDefinition muzzle = Mod(modName, new Dictionary<WeaponStat, WeaponStatModifier>
        {
            [WeaponStat.BurnRate] = new(0, burnRateAddMultiply, 1),
        });
        FirearmDefinition baseFirearm = SyntheticFirearms.Ferro with { BurnRate = 0.05 };

        FirearmStats stats = FirearmStats.Of(baseFirearm, 0, [muzzle]);

        Assert.Equal(0.05 * burnRateAddMultiply, stats.BurnRate, precision: 6);
    }

    [Theory]
    [InlineData("Muzzle_ExtendedBarrel_01", 1.1, 0.95)]
    [InlineData("Muzzle_ExtendedBarrel_02", 1.2, 0.9)]
    [InlineData("Muzzle_ExtendedBarrel_03", 1.3, 0.85)]
    public void Extended_barrels_scale_launch_speed_and_falloff_distance(string modName, double speedAddMultiply, double falloffAddMultiply)
    {
        WeaponModDefinition barrel = Mod(modName, new Dictionary<WeaponStat, WeaponStatModifier>
        {
            [WeaponStat.LaunchSpeed] = new(0, speedAddMultiply, 1),
            [WeaponStat.FalloffDistance] = new(0, falloffAddMultiply, 1),
        });
        FirearmStats stats = FirearmStats.Of(SyntheticFirearms.Ferro, 0, [barrel]);

        Assert.Equal(1000 * speedAddMultiply, stats.Apply(WeaponStat.LaunchSpeed, 1000), precision: 3);
        Assert.Equal(100 * falloffAddMultiply, stats.Apply(WeaponStat.FalloffDistance, 100), precision: 3);
    }

    [Theory]
    [InlineData("Muzzle_Silencer_01", -15)]
    [InlineData("Muzzle_Silencer_02", -20)]
    [InlineData("Muzzle_Silencer_03", -25)]
    [InlineData("ShotgunMuzzle_Silencer_01", -20)]
    public void Silencers_reduce_ai_noise(string modName, double aiNoiseDelta)
    {
        WeaponModDefinition silencer = new(modName, 1, new WeaponModifiers(new Dictionary<WeaponStat, WeaponStatModifier>(), null, null, aiNoiseDelta));

        FirearmStats stats = FirearmStats.Of(SyntheticFirearms.Ferro, 0, [silencer]);

        Assert.Equal(aiNoiseDelta, stats.AiNoise, precision: 6);
    }

    [Fact]
    public void Partial_reloads_with_zero_duration_fall_back_safely_without_nan()
    {
        FirearmDefinition firearm = SyntheticFirearms.Ferro with
        {
            PartialReload = true,
            PartialReloadAnimationScale = 1,
            PartialReloadSeconds = 0,
            PartialReloadSteps = [new PartialReloadStep(0.5, 0.2, true, 1)],
        };

        int step = PartialReloads.Step(firearm, fullSeconds: 2.0, leftSeconds: 0.5);
        double resume = PartialReloads.ResumeSeconds(firearm, fullSeconds: 2.0, step: 0);

        Assert.Equal(-1, step);
        Assert.False(double.IsNaN(resume));
        Assert.False(double.IsInfinity(resume));
        Assert.Equal(2.0, resume, precision: 9);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-0.5)]
    public void Firearm_stats_zoom_seconds_guards_against_non_positive_zoom_speed(double addMultiply)
    {
        WeaponModDefinition zeroZoom = Mod("ZeroZoom", new Dictionary<WeaponStat, WeaponStatModifier>
        {
            [WeaponStat.ZoomSpeed] = new(0, addMultiply, 1),
        });
        FirearmDefinition firearm = SyntheticFirearms.Ferro with { ZoomSeconds = 0.5 };

        FirearmStats stats = FirearmStats.Of(firearm, 0, [zeroZoom]);

        Assert.False(double.IsNaN(stats.ZoomSeconds));
        Assert.False(double.IsInfinity(stats.ZoomSeconds));
        Assert.Equal(0.0, stats.ZoomSeconds, precision: 9);
    }

    private static WeaponModDefinition Mod(string name, IReadOnlyDictionary<WeaponStat, WeaponStatModifier> stats) =>
        new(name, 1, new WeaponModifiers(stats, null, null, 0));
}
