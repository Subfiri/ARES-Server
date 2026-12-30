using Ares.Common.Game.Inventory;
using Ares.Raid.World.Inventory.Handling;
using Ares.Structs.Game.Inventory;
using static Ares.Raid.Tests.World.HandlingRig;

namespace Ares.Raid.Tests.World;

/// <summary>The recoil of made-up guns, against values worked out by hand from the client's formulas.</summary>
public sealed class WeaponRecoilTests
{
    /// <summary>Half of the smallest step the recoil is stored in is 0.003 degrees.</summary>
    private const double Tolerance = 0.004;

    private static readonly Guid s_gun = Guid.NewGuid();

    /// <summary>
    /// Four shots along its curves, each 2 degrees up and 1 to the left, half of it while aiming. Later ones go 1 to 3 up and
    /// up to 1 to either side, a quarter turn of the swing further each. It goes away in 0.2 s, six ticks.
    /// </summary>
    private static readonly RecoilProfile s_recoil = new([Key(0, 0), Key(4, 4)], new RecoilRange(-1, 1), [Key(0, 0), Key(4, 8)], new RecoilRange(1, 3),
        SwingSpeed: 4, RecoverySeconds: 0.2, RecoveryDelaySeconds: 0, ZoomGainMultiplier: 0.5, LerpSpeed: 0.25, Samples: 4);

    [Theory]
    [InlineData(false, false, 2, -1)]
    [InlineData(true, true, 1, -0.5)]
    [InlineData(true, false, 1, -0.5)]
    public void A_shot_on_the_tick_that_ends_the_aim_kicks_as_an_aimed_one(bool aimedShot, bool aimsAfter, double pitch, double yaw)
    {
        WeaponRecoil recoil = new WeaponRecoil().Advance(Tick(0, Gun(recoil: s_recoil), s_gun) with { Fired = true, ZoomedShot = aimedShot, Zoomed = aimsAfter });

        Assert.Equal(pitch, Degrees(recoil, WeaponHandlingFields.RecoilPitchField), Tolerance);
        Assert.Equal(yaw, Degrees(recoil, WeaponHandlingFields.RecoilYawField), Tolerance);

        // The shown recoil goes a quarter of the way for the shot and a quarter for the tick.
        Assert.Equal(pitch / 2, Degrees(recoil, WeaponHandlingFields.RecoilPitchField + 1), Tolerance);
        Assert.Equal(yaw / 2, Degrees(recoil, WeaponHandlingFields.RecoilYawField + 1), Tolerance);
    }

    // The curve ends with the first shot, straight up. The swing starts where the sideways recoil, 0, lies in the range: in its
    // middle at 0, at its lower end (or below it) at a quarter turn, at its upper end at a quarter turn back. A shot then adds
    // the end of the range the next quarter turn goes to.
    [Theory]
    [InlineData(-1, 1, 0, -1, 0, 1)]
    [InlineData(-0.5, -1.5, Math.PI / 2, -1.5, -3, -3.5)]
    [InlineData(1, 1, Math.PI / 2, 1, 2, 3)]
    [InlineData(-1, -1, -Math.PI / 2, -1, -2, -3)]
    public void Shots_after_the_curve_swing_within_the_range(double least, double most, double swing, double second, double third, double fourth)
    {
        FirearmStats gun = Gun(recoil: s_recoil with { Yaw = [Key(0, 0), Key(4, 0)], Pitch = [Key(0, 0), Key(4, 2)], YawRange = new RecoilRange(least, most), Samples = 1 });
        WeaponRecoil recoil = new();
        List<WeaponRecoil> shots = [];
        for (int shot = 0; shot < 4; shot++)
        {
            recoil = recoil.Advance(Tick(shot, gun, s_gun) with { Fired = true });
            shots.Add(recoil);
        }

        Assert.Equal(0UL, shots[0].Flags & WeaponHandlingFields.SwingingFlag);
        Assert.Equal(WeaponHandlingFields.SwingingFlag, shots[1].Flags & WeaponHandlingFields.SwingingFlag);
        Assert.Equal(swing, Read(shots[1].Values(), WeaponHandlingFields.YawSwingField, -Math.PI, Math.PI), 0.0001);
        Assert.Equal([0, second, third, fourth], shots.Select(shot => Degrees(shot, WeaponHandlingFields.RecoilYawField)), Near);

        // Upward it always starts at a quarter turn: 1 degree twice, then 3.
        Assert.Equal([2, 3, 4, 7], shots.Select(shot => Degrees(shot, WeaponHandlingFields.RecoilPitchField)), Near);
    }

    [Fact]
    public void The_recoil_goes_away_slowly_at_first()
    {
        FirearmStats gun = Gun(recoil: s_recoil);
        WeaponRecoil recoil = new WeaponRecoil().Advance(Tick(0, gun, s_gun) with { Fired = true });
        List<double> pitch = [];
        for (int tick = 1; tick <= 3; tick++)
        {
            recoil = recoil.Advance(Tick(tick, gun, s_gun));
            pitch.Add(Degrees(recoil, WeaponHandlingFields.RecoilPitchField));
        }

        // Each tick leaves 1 - 4 x (share of the 0.2 s)^3 of what the one before left: all of it, 53/54, 23/27.
        Assert.Equal([2, 2 * 53 / 54.0, 2 * 53 / 54.0 * 23 / 27], pitch, Near);
        Assert.Equal(53 / 54.0 * 23 / 27, CurveTime(recoil), Tolerance);
        Assert.Equal(WeaponHandlingFields.RecoversFlag | WeaponHandlingFields.RecoveringFlag, recoil.Flags);
    }

    [Fact]
    public void The_recoil_of_a_gun_that_never_recovers_goes_back_steadily()
    {
        FirearmStats gun = Gun(recoil: s_recoil with { RecoverySeconds = -1 });
        WeaponRecoil recoil = new WeaponRecoil().Advance(Tick(0, gun, s_gun) with { Fired = true });

        // 6 degrees a second, a fifth of a degree a tick, from the shot's own tick on.
        Assert.Equal(1.8, Degrees(recoil, WeaponHandlingFields.RecoilPitchField), Tolerance);
        Assert.Equal(-0.8, Degrees(recoil, WeaponHandlingFields.RecoilYawField), Tolerance);
        recoil = Rest(recoil, 1, 3);
        Assert.Equal(1.2, Degrees(recoil, WeaponHandlingFields.RecoilPitchField), Tolerance);
        Assert.Equal(-0.2, Degrees(recoil, WeaponHandlingFields.RecoilYawField), Tolerance);
        recoil = Rest(recoil, 4, 20);
        Assert.Equal(0, Degrees(recoil, WeaponHandlingFields.RecoilPitchField), Tolerance);
        Assert.Equal(0, Degrees(recoil, WeaponHandlingFields.RecoilYawField), Tolerance);

        // Its next shot is the second of the curve however long it waited.
        Assert.Equal(1, CurveTime(recoil), Tolerance);
        Assert.Equal(0UL, recoil.Flags & WeaponHandlingFields.RecoversFlag);
        return;

        WeaponRecoil Rest(WeaponRecoil from, int first, int last) =>
            Enumerable.Range(first, last - first + 1).Aggregate(from, (state, tick) => state.Advance(Tick(tick, gun, s_gun)));
    }

    [Fact]
    public void Another_gun_starts_its_curve_over()
    {
        // Steps of 3, which the stored time holds just below: one stored above would end the curve a shot early.
        FirearmStats gun = Gun(recoil: s_recoil with { Yaw = [Key(0, 0), Key(6, 0)], Pitch = [Key(0, 0), Key(3, 2), Key(6, 3)], Samples = 2 });
        WeaponRecoil recoil = new WeaponRecoil().Advance(Tick(0, gun, s_gun) with { Fired = true });
        recoil = recoil.Advance(Tick(1, gun, s_gun) with { Fired = true });
        Assert.Equal(0UL, recoil.Flags & WeaponHandlingFields.SwingingFlag);
        Assert.Equal(3, Degrees(recoil, WeaponHandlingFields.RecoilPitchField), Tolerance);
        Assert.Equal(6, CurveTime(recoil), Tolerance);

        // What the first gun kicked is still there; the second one's first shot adds the first 2 degrees of its curve.
        recoil = recoil.Advance(Tick(2, gun, Guid.NewGuid()) with { Fired = true });
        Assert.Equal(5, Degrees(recoil, WeaponHandlingFields.RecoilPitchField), Tolerance);
        Assert.Equal(3, CurveTime(recoil), Tolerance);
    }

    [Fact]
    public void A_new_character_has_the_recoil_a_new_client_has()
    {
        WeaponRecoil recoil = new();

        Assert.All(recoil.Values(), value => Assert.Equal((value.Field, Default(value.Field)), (value.Field, value.Value)));
        Assert.Equal(DefaultFlags & ~WeaponHandlingFields.FirePendingFlag, recoil.Flags);
    }

    [Theory]
    [InlineData("StableStock01", 0.8)]
    [InlineData("StableStock02", 0.65)]
    [InlineData("StableStock03", 0.5)]
    public void Stable_stock_speeds_up_recoil_recovery(string modName, double recoveryAddMultiply)
    {
        // Grounded in weapon-mods.json: Stable Stock I/II/III set RecoilRecoveryTime addMultiply to 0.8 / 0.65 / 0.5.
        WeaponModDefinition stock = new(modName, 1, new WeaponModifiers(
            new Dictionary<WeaponStat, WeaponStatModifier> { [WeaponStat.RecoilRecoveryTime] = new(0, recoveryAddMultiply, 1) },
            null, null, 0));
        FirearmStats gun = Gun(recoil: s_recoil, mods: [stock]);

        WeaponRecoil recoil = new WeaponRecoil().Advance(Tick(0, gun, s_gun) with { Fired = true });
        recoil = recoil.Advance(Tick(1, gun, s_gun));
        recoil = recoil.Advance(Tick(2, gun, s_gun));

        // One tick of recovery leaves 1 - 4 * (1 / (30 * 0.2 * m))^3 of the 2-degree kick.
        double scaledRecovery = s_recoil.RecoverySeconds * recoveryAddMultiply;
        double expected = 2 * (1 - (4 * Math.Pow(1 / (30 * scaledRecovery), 3)));
        Assert.Equal(expected, Degrees(recoil, WeaponHandlingFields.RecoilPitchField), Tolerance);
    }

    [Theory]
    [InlineData("AngledGrip03", 1.0, 0.6)]
    [InlineData("VerticalGrip03", 0.6, 1.0)]
    [InlineData("HorizontalGrip01", 0.7, 0.7)]
    public void Grips_scale_vertical_and_horizontal_recoil(string modName, double verticalAddMultiply, double horizontalAddMultiply)
    {
        // Grounded in weapon-mods.json: Angled Grip III (0.6 horiz), Vertical Grip III (0.6 vert), Horizontal Grip (0.7 both).
        Dictionary<WeaponStat, WeaponStatModifier> stats = new();
        if (verticalAddMultiply != 1.0)
        {
            stats[WeaponStat.VerticalRecoil] = new(0, verticalAddMultiply, 1);
        }

        if (horizontalAddMultiply != 1.0)
        {
            stats[WeaponStat.HorizontalRecoil] = new(0, horizontalAddMultiply, 1);
        }

        WeaponModDefinition grip = new(modName, 2, new WeaponModifiers(stats, null, null, 0));
        WeaponRecoil recoil = new WeaponRecoil().Advance(Tick(0, Gun(recoil: s_recoil, mods: [grip]), s_gun) with { Fired = true });

        Assert.Equal(2 * verticalAddMultiply, Degrees(recoil, WeaponHandlingFields.RecoilPitchField), Tolerance);
        Assert.Equal(-1 * horizontalAddMultiply, Degrees(recoil, WeaponHandlingFields.RecoilYawField), Tolerance);
    }

    private static double Degrees(WeaponRecoil recoil, int field) => Read(recoil.Values(), field, -WeaponHandlingFields.MostRecoil, WeaponHandlingFields.MostRecoil);

    private static double CurveTime(WeaponRecoil recoil) => Read(recoil.Values(), WeaponHandlingFields.PitchCurveTimeField, 0, WeaponHandlingFields.MostCurveTime);

    private static bool Near(double expected, double actual) => Math.Abs(expected - actual) <= Tolerance;
}
