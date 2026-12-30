using Ares.Common.Game.Inventory;
using Ares.Raid.World.Inventory.Handling;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using static Ares.Raid.Tests.World.HandlingRig;

namespace Ares.Raid.Tests.World;

/// <summary>
/// The spread of made-up guns, against values worked out by hand from the client's formulas. Every change blends over a
/// second in a straight line. The client counts it in steps of 1/75 s and from the end of the tick it happens on: on that
/// tick it is 1/150 of the way, 14 ticks later 71/150.
/// </summary>
public sealed class WeaponSpreadTests
{
    /// <summary>The spread is stored in steps of 0.0015, and up to three stored values make it up.</summary>
    private const double Tolerance = 0.003;

    private const double Begun = 1 / 150.0;
    private const double Halfway = 71 / 150.0;

    /// <summary>A tick by which a change on the first one is over; changes at its number take the shares above.</summary>
    private const int Settled = 60;

    /// <summary>A weight that keeps a weighted curve between two keys a second and 1 apart straight.</summary>
    private const float Straight = 0.47140452f;

    private static readonly Guid s_gun = Guid.NewGuid();

    private static readonly SpreadSettings s_settings = new(SpreadProfile.Default, new SpreadCurves([Key(0, 0), Key(1, 1)], [Key(0, 0), Key(1, 1)], [Key(0, 0), Key(1, 1)],
        [Key(0, 0), Key(1, 1)], [Key(0, 0), Key(1, 1)], [Key(0, 0), Key(1, 1)], [new WeightedCurveKey(0, 0, 1, Straight, 1, Straight), new WeightedCurveKey(1, 1, 1, Straight, 1, Straight)]));

    [Fact]
    public void A_shot_on_the_tick_that_ends_the_aim_spreads_as_an_aimed_one()
    {
        // Aiming leaves 0.3 of the spread at rest, 1, and half of what a shot adds, 1 for good and 2 for 0.3 s.
        FirearmStats gun = Gun(SpreadProfile.Default with
        {
            Modes = [.. SpreadProfile.Default.Modes.Select(mode => mode with { ZoomFireMultiplier = 0.5 })],
            FireGain = [Key(0, 1), Key(4, 1)],
            RecoverySeconds = 1000,
        });
        WeaponSpread spread = new();
        for (int tick = 0; tick < Settled; tick++)
        {
            spread = spread.Advance(s_settings, Tick(tick, gun, s_gun) with { ZoomedShot = true, Zoomed = true });
        }

        Assert.Equal(0.3, Current(spread), Tolerance);
        spread = spread.Advance(s_settings, Tick(Settled, gun, s_gun) with { Fired = true, ZoomedShot = true });
        Assert.Equal(0.5, Fire(spread), Tolerance);
        Assert.Equal(Hip(Begun) + 2, Current(spread), Tolerance);

        for (int tick = 1; tick <= 14; tick++)
        {
            spread = spread.Advance(s_settings, Tick(Settled + tick, gun, s_gun));
        }

        Assert.Equal(Hip(Halfway), Current(spread), Tolerance);
        return;

        static double Hip(double share) => 0.3 + (0.7 * share) + (0.5 * (0.5 + (0.5 * share)));
    }

    [Fact]
    public void Another_gun_blends_over_from_the_spread_of_the_one_before()
    {
        FirearmStats narrow = Gun(AtRest(2));
        FirearmStats wide = Gun(AtRest(4));
        Guid next = Guid.NewGuid();
        WeaponSpread spread = new();
        for (int tick = 0; tick < Settled; tick++)
        {
            spread = spread.Advance(s_settings, Tick(tick, narrow, s_gun));
        }

        Assert.Equal(2, Current(spread), Tolerance);
        spread = spread.Advance(s_settings, Tick(Settled, wide, next));
        Assert.Equal(2 + (2 * Begun), Current(spread), Tolerance);
        Assert.Equal(1UL, Stored(spread.Values(gun => gun == next ? 1UL : 0), WeaponHandlingFields.WeaponField));
        for (int tick = 1; tick <= 14; tick++)
        {
            spread = spread.Advance(s_settings, Tick(Settled + tick, wide, next));
        }

        Assert.Equal(2 + (2 * Halfway), Current(spread), Tolerance);
        return;

        static SpreadProfile AtRest(double amount) => SpreadProfile.Default with { Modes = [.. SpreadProfile.Default.Modes.Select(mode => mode with { Amount = amount })] };
    }

    [Fact]
    public void A_new_character_has_the_spread_a_new_client_has()
    {
        WeaponSpread spread = new();

        // The gun is a link, to none at first; the rest are numbers.
        Assert.Equal(0UL, Stored(spread.Values(_ => 1), WeaponHandlingFields.WeaponField));
        Assert.All(spread.Values(_ => 0).Where(value => value.Field != WeaponHandlingFields.WeaponField),
            value => Assert.Equal((value.Field, Default(value.Field)), (value.Field, value.Value)));
        Assert.Equal(DefaultFlags & WeaponHandlingFields.FirePendingFlag, spread.Flags);

        // It opens up from nothing to the spread at rest, 1.
        spread = spread.Advance(s_settings, Tick(0));
        Assert.Equal(Begun, Current(spread), Tolerance);
        for (int tick = 1; tick <= 14; tick++)
        {
            spread = spread.Advance(s_settings, Tick(tick));
        }

        Assert.Equal(Halfway, Current(spread), Tolerance);
    }

    [Theory]
    [InlineData("StableStock01", 0.8)]
    [InlineData("StableStock02", 0.65)]
    [InlineData("StableStock03", 0.5)]
    public void Stable_stock_speeds_up_dispersion_recovery(string modName, double recoveryAddMultiply)
    {
        // Grounded in weapon-mods.json: Stable Stock I/II/III set DispersionRecoverySpeed addMultiply to 0.8 / 0.65 / 0.5.
        WeaponModDefinition stock = new(modName, 1, new WeaponModifiers(
            new Dictionary<WeaponStat, WeaponStatModifier> { [WeaponStat.DispersionRecoverySpeed] = new(0, recoveryAddMultiply, 1) },
            null, null, 0));
        SpreadProfile profile = SpreadProfile.Default with
        {
            FireGain = [Key(0, 1), Key(4, 1)],
            RecoverySeconds = 1,
            LinearRecovery = true,
        };
        FirearmStats bare = Gun(profile);
        FirearmStats scaled = Gun(profile with { RecoverySeconds = recoveryAddMultiply });
        FirearmStats modded = Gun(profile, mods: [stock]);

        WeaponSpread bareSpread = FireAndRest(bare);
        WeaponSpread scaledSpread = FireAndRest(scaled);
        WeaponSpread moddedSpread = FireAndRest(modded);

        Assert.Equal(Fire(scaledSpread), Fire(moddedSpread), Tolerance);
        Assert.True(Fire(moddedSpread) < Fire(bareSpread));
        return;

        static WeaponSpread FireAndRest(FirearmStats gun)
        {
            WeaponSpread state = new WeaponSpread().Advance(s_settings, Tick(0, gun, s_gun) with { Fired = true });
            for (int tick = 1; tick <= 6; tick++)
            {
                state = state.Advance(s_settings, Tick(tick, gun, s_gun));
            }

            return state;
        }
    }

    [Theory]
    [InlineData("AngledGrip03", 0.7)]
    [InlineData("VerticalGrip03", 0.7)]
    [InlineData("HorizontalGrip01", 0.7)]
    public void Tier_three_and_horizontal_grips_slow_zoom_speed(string modName, double zoomSpeedAddMultiply)
    {
        // Grounded in weapon-mods.json: Angled Grip III, Vertical Grip III, and Horizontal Grip set ZoomSpeed addMultiply to 0.7.
        WeaponModDefinition grip = new(modName, 2, new WeaponModifiers(
            new Dictionary<WeaponStat, WeaponStatModifier> { [WeaponStat.ZoomSpeed] = new(0, zoomSpeedAddMultiply, 1) },
            null, null, 0));
        SpreadProfile profile = SpreadProfile.Default with
        {
            ZoomDuration = 1,
            Modes = [.. SpreadProfile.Default.Modes.Select(mode => mode with { ZoomScale = 0 })],
        };
        FirearmStats bare = Gun(profile);
        FirearmStats scaled = Gun(profile with { ZoomDuration = zoomSpeedAddMultiply });
        FirearmStats modded = Gun(profile, mods: [grip]);

        WeaponSpread bareSpread = AdvanceAiming(bare, 15);
        WeaponSpread scaledSpread = AdvanceAiming(scaled, 15);
        WeaponSpread moddedSpread = AdvanceAiming(modded, 15);

        Assert.Equal(Current(scaledSpread), Current(moddedSpread), Tolerance);
        Assert.True(Current(moddedSpread) > Current(bareSpread));
        return;

        static WeaponSpread AdvanceAiming(FirearmStats gun, int ticks)
        {
            WeaponSpread state = new();
            for (int tick = 0; tick < Settled; tick++)
            {
                state = state.Advance(s_settings, Tick(tick, gun, s_gun));
            }

            for (int tick = 0; tick < ticks; tick++)
            {
                state = state.Advance(s_settings, Tick(Settled + tick, gun, s_gun) with { Zoomed = true, ZoomedShot = true });
            }

            return state;
        }
    }

    [Fact]
    public void Zero_mode_zoom_duration_falls_back_to_profile_zoom_duration_without_nan()
    {
        SpreadProfile profile = SpreadProfile.Default with
        {
            ZoomDuration = 1,
            Modes = [.. SpreadProfile.Default.Modes.Select(mode => mode with { OverridesZoom = true, ZoomDuration = 0, ZoomScale = 0 })],
        };
        FirearmStats gun = Gun(profile);
        WeaponSpread spread = new();
        for (int tick = 0; tick < Settled; tick++)
        {
            spread = spread.Advance(s_settings, Tick(tick, gun, s_gun));
        }

        spread = spread.Advance(s_settings, Tick(Settled, gun, s_gun) with { Zoomed = true, ZoomedShot = true });
        double current = Current(spread);
        Assert.False(double.IsNaN(current));
        Assert.False(double.IsInfinity(current));
        Assert.True(current > 0 && current <= 1.0);
    }

    private static double Current(WeaponSpread spread) => Read(spread.Values(_ => 0), WeaponHandlingFields.SpreadField, 0, WeaponHandlingFields.MostSpread);

    private static double Fire(WeaponSpread spread) => Read(spread.Values(_ => 0), WeaponHandlingFields.FireSpreadField, 0, WeaponHandlingFields.MostSpread);
}
