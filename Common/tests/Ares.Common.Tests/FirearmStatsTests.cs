using Ares.Common.Game.Enemies;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Inventory;

namespace Ares.Common.Tests;

/// <summary>
/// <see cref="FirearmStats"/> over made-up values, and the extracted ammunition, firearm and weapon mod tables (skipped
/// without <see cref="RealGameData.DirectoryVariable"/>).
/// </summary>
public sealed class FirearmStatsTests
{
    private const string LightMagazine = "DA_Item_WeaponMod_MagazineLight_Extended_01";
    private const string ActiveStabilizer = "DA_Item_WeaponMod_Stock_ActiveStabilizer_01";
    private const double Precision = 1e-5;

    private static readonly FirearmDefinition s_rifle = SyntheticFirearms.Ferro with { ClipSize = 20, FireRate = 400 };

    [Fact]
    public void A_bare_firearm_keeps_its_authored_values()
    {
        FirearmStats stats = FirearmStats.Of(s_rifle, 0, []);

        Assert.Equal((20, 400.0, 2.5, 1), (stats.ClipSize, stats.FireRate, stats.ReloadSeconds, stats.BurstSize));
        Assert.Equal((FiringMode.Single, true, 20), (stats.FiringMode, stats.BlocksSprint, stats.LoadedRounds));
        Assert.Equal((s_rifle.Damage, 0.0), (stats.Damage.Damage, stats.Damage.PlayerShieldBonus));
        Assert.Equal((s_rifle.ZoomSeconds, 1.5, 0.25), (stats.ZoomSeconds, stats.EquipSeconds(1.5), stats.UnequipSeconds(0.25)));
    }

    [Fact]
    public void Additions_and_what_ratios_have_over_1_add_up_and_the_other_ratios_multiply()
    {
        WeaponModDefinition magazine = Mod((WeaponStat.ClipSize, new WeaponStatModifier(5, 1, 1)));
        WeaponModDefinition stock = Mod((WeaponStat.FireRate, new WeaponStatModifier(0, 1.15, 1)), (WeaponStat.ReloadTime, new WeaponStatModifier(0, 0.8, 0.5)));
        WeaponModDefinition grip = Mod((WeaponStat.ClipSize, new WeaponStatModifier(3, 1, 1)), (WeaponStat.FireRate, new WeaponStatModifier(0, 1.1, 2)));

        FirearmStats stats = FirearmStats.Of(s_rifle, 0, [magazine, stock, grip]);

        Assert.Equal(28, stats.ClipSize);
        Assert.Equal(400 * 1.25 * 2, stats.FireRate, 1e-3);
        Assert.Equal(1, stats.ReloadSeconds, Precision);
    }

    [Fact]
    public void A_fractional_magazine_rounds_up_but_a_rounding_error_does_not()
    {
        Assert.Equal(21, FirearmStats.Of(s_rifle, 0, [Mod((WeaponStat.ClipSize, new WeaponStatModifier(0, 1.01, 1)))]).ClipSize);
        Assert.Equal(11, FirearmStats.Of(s_rifle with { ClipSize = 10 }, 0, [Mod((WeaponStat.ClipSize, new WeaponStatModifier(0, 1.1, 1)))]).ClipSize);
    }

    [Fact]
    public void A_gun_takes_the_modifiers_of_its_own_quality_and_of_its_upgrades()
    {
        FirearmDefinition firearm = s_rifle with
        {
            Qualities = [WeaponModifiers.None, Modifiers((WeaponStat.ReloadTime, new WeaponStatModifier(-0.5, 1, 1)))],
            Upgrades = [Modifiers((WeaponStat.PhysicalDamage, new WeaponStatModifier(-2, 1, 1))) with { FiringMode = FiringMode.Auto, BlocksSprint = false, AiNoise = -20 }],
        };

        FirearmStats first = FirearmStats.Of(firearm, 0, []), second = FirearmStats.Of(firearm, 1, []);

        Assert.Equal((2.5, 2.0), (first.ReloadSeconds, second.ReloadSeconds));
        Assert.Equal((38.0, FiringMode.Auto, false, -20.0), (first.Damage.Damage.Physical, first.FiringMode, first.BlocksSprint, first.AiNoise));
        Assert.Equal(2.5, FirearmStats.Of(firearm, 7, []).ReloadSeconds);
    }

    [Fact]
    public void A_faster_zoom_takes_less_time_and_a_round_by_round_reload_loads_whole_rounds()
    {
        FirearmDefinition shotgun = s_rifle with { ZoomSeconds = 0.6, LoopingReload = new LoopingReload(0.3, 0.5, 0.3, 1) };
        FirearmStats stats = FirearmStats.Of(shotgun, 0,
            [Mod((WeaponStat.ZoomSpeed, new WeaponStatModifier(0, 3, 1)), (WeaponStat.LoopingReloadAmount, new WeaponStatModifier(1, 1, 1)))]);

        Assert.Equal(0.2, stats.ZoomSeconds, Precision);
        Assert.Equal(2, stats.LoadedRounds);
    }

    [Fact]
    public void Falloff_modifiers_stretch_the_curve_and_soften_what_it_takes_away()
    {
        ArcDamageRules rules = ShippedContent.Value.ArcDamage;
        FloatCurveKey[] falloff = [new(0, 1.5f, CurveInterpolation.Linear, 0, 0), new(1000, 0.5f, CurveInterpolation.Linear, 0, 0)];
        FirearmDefinition firearm = s_rifle with { Damage = s_rifle.Damage with { Falloff = falloff } };
        ShotDamage shot = FirearmStats.Of(firearm, 0,
            [Mod((WeaponStat.FalloffDistance, new WeaponStatModifier(0, 0.5, 1)), (WeaponStat.FalloffDamageMultiplier, new WeaponStatModifier(0, 1.2, 1)))]).Damage;

        Assert.Equal(1, ArcDamageCalculator.Falloff(rules, shot, 1000), Precision);
        Assert.Equal(0.6, ArcDamageCalculator.Falloff(rules, shot, 2000), Precision);
    }

    [Fact]
    public void A_shots_damage_follows_its_charge_only_with_a_curve()
    {
        FloatCurveKey[] charge = [new(0, 1, CurveInterpolation.Linear, 0, 0), new(1, 3, CurveInterpolation.Linear, 0, 0)];
        ShotDamage charged = FirearmStats.Of(s_rifle with { Damage = s_rifle.Damage with { ByCharge = charge } }, 0, []).Damage;
        ShotDamage plain = FirearmStats.Of(s_rifle, 0, []).Damage;

        Assert.Equal(80, charged.At(0.5).Damage.Physical, Precision);
        Assert.Equal(40, plain.At(0.5).Damage.Physical);
    }

    [RealDataFact]
    public void Every_firearm_loads_a_catalogue_ammunition_item_and_the_ferro_loads_heavy_ammo()
    {
        ItemCatalog items = RealGameData.Data.Items;
        Assert.All(items.Firearms, firearm => Assert.EndsWith("Ammo", items.ByTechnicalName[Assert.IsType<string>(firearm.AmmoType)].TechnicalName, StringComparison.Ordinal));
        Assert.Equal(ItemTechnicalNames.HeavyAmmo, items.FirearmsByClass[items.ByTechnicalName[ItemTechnicalNames.FerroI].ItemClass].AmmoType);
    }

    [RealDataFact]
    public void Extended_magazines_add_rounds_and_the_active_stabilizer_raises_the_fire_rate()
    {
        ItemCatalog items = RealGameData.Data.Items;
        FirearmDefinition light = items.Firearms.First(firearm => firearm.AmmoType == "DA_Item_LightAmmo");
        FirearmStats bare = FirearmStats.Of(light, 0, []);
        Assert.Equal(bare.ClipSize + 5, FirearmStats.Of(light, 0, [ModNamed(LightMagazine)]).ClipSize);
        Assert.Equal(bare.FireRate * 1.15, FirearmStats.Of(light, 0, [ModNamed(ActiveStabilizer)]).FireRate, 1e-3);
        Assert.Equal(items.All.Count(item => items.WeaponModsByClass.ContainsKey(item.ItemClass)), items.WeaponMods.Length);
    }

    /// <summary>The upgraded pistols, whose upgrades change how they fire, and the higher tiers of the Ferro, which reload faster.</summary>
    [RealDataFact]
    public void Upgrades_and_tiers_change_what_a_gun_fires_with()
    {
        FirearmStats pistol = FirearmStats.Of(Named("DA_Item_Pistol_01"), 0, []);
        FirearmStats automatic = FirearmStats.Of(Named("DA_Item_Pistol_01_FullAuto"), 0, []);
        Assert.Equal((FiringMode.Single, FiringMode.Auto), (pistol.FiringMode, automatic.FiringMode));
        Assert.Equal(pistol.Damage.Damage.Physical - 2, automatic.Damage.Damage.Physical, Precision);
        Assert.True(automatic.FireRate > pistol.FireRate);
        Assert.False(FirearmStats.Of(Named("DA_Item_Pistol_01_SprintShooting"), 0, []).BlocksSprint);

        FirearmDefinition ferro = RealGameData.Data.Names.FerroIFirearm;
        double[] burn = [.. Enumerable.Range(0, 4).Select(quality => FirearmStats.Of(ferro, quality, []).BurnRate)];
        double[] reload = [.. Enumerable.Range(0, 4).Select(quality => FirearmStats.Of(ferro, quality, []).ReloadSeconds)];
        Assert.Equal(burn.OrderDescending(), burn);
        Assert.Equal(reload.OrderDescending(), reload);
        Assert.True(burn[0] > burn[3] && reload[0] > reload[3]);
    }

    [Fact]
    public void Null_mod_entry_is_refused()
    {
        Assert.Throws<ArgumentException>(() => FirearmStats.Of(s_rifle, 0, [null!]));
    }

    private static FirearmDefinition Named(string name) => RealGameData.Data.Items.FirearmsByClass[RealGameData.Data.Items.ByTechnicalName[name].ItemClass];

    private static WeaponModDefinition ModNamed(string name) => RealGameData.Data.Items.WeaponModsByClass[RealGameData.Data.Items.ByTechnicalName[name].ItemClass];

    private static WeaponModifiers Modifiers(params (WeaponStat Stat, WeaponStatModifier Modifier)[] stats) =>
        WeaponModifiers.None with { Stats = stats.ToDictionary(entry => entry.Stat, entry => entry.Modifier) };

    private static WeaponModDefinition Mod(params (WeaponStat Stat, WeaponStatModifier Modifier)[] stats) =>
        new("/Game/Mods/BP_Mod.BP_Mod_C", 1, Modifiers(stats));
}
