using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>Runtime evaluation of verified fallen Emperor compactor killbox windows at a given elapsed cycle time.</summary>
/// <param name="CompactorKillboxActive">True once elapsed cycle time reaches <see cref="WalkerCompactorDefaults.KillboxCompactorActivationOffset"/>.</param>
/// <param name="MachineryKillboxActive">True once elapsed cycle time reaches <see cref="WalkerCompactorDefaults.KillboxMachineryActivationOffset"/>.</param>
/// <param name="TravelDistanceCm">Sampled displacement in centimeters along <c>C_Collector_Compactor_01</c>.</param>
/// <param name="PauseTimeSeconds">Pause duration from the CDO, or <see langword="null"/> when absent (never guessed).</param>
public readonly record struct WalkerCompactorSample(
    bool CompactorKillboxActive,
    bool MachineryKillboxActive,
    double TravelDistanceCm,
    double? PauseTimeSeconds);

/// <summary>Runtime evaluation of verified fallen Emperor electrofield rotation and paired status effects.</summary>
/// <param name="AngleDegrees">Sampled angle in degrees along the selected electrofield curve.</param>
/// <param name="StunEffect">Paired stun status effect (<c>GE_CollectorStun</c>; magnitude remains <see langword="null"/>).</param>
/// <param name="BurnEffect">Paired burn status effect (<c>GE_CollectorBurn_01</c>).</param>
/// <param name="SpinStart">Native-only <c>SpinStart</c>; <see langword="null"/> until decoded.</param>
/// <param name="SpinWindDownStart">Native-only <c>WindDownStart</c>; <see langword="null"/> until decoded.</param>
/// <param name="SpinSymmetryFoldCount">Native-only <c>SpinSymmetryFoldCount</c>; <see langword="null"/> until decoded.</param>
public readonly record struct WalkerElectrofieldSample(
    double AngleDegrees,
    WalkerStatusEffectDefaults StunEffect,
    WalkerStatusEffectDefaults BurnEffect,
    double? SpinStart,
    double? SpinWindDownStart,
    int? SpinSymmetryFoldCount);

/// <summary>
/// Deterministic runtime helpers wiring the extracted <c>LI_Walker_01_Int_04</c> CDO defaults
/// (<see cref="WalkerInteriorClasses"/>) into Raid simulation without inventing values for fields that remain
/// <see langword="null"/> in the Blueprint CDOs.
/// </summary>
public static class WalkerInteriorTrapRuntime
{
    /// <summary>
    /// Samples <paramref name="curve"/> at <paramref name="timeSeconds"/> using the curve's cooked interpolation mode
    /// (<c>linear</c> or <c>cubic</c> Hermite). Clamps outside the curve's key domain when <paramref name="loop"/> is false.
    /// </summary>
    private static double SampleCurve(WalkerCurveDefinition curve, double timeSeconds, bool loop = false)
    {
        ArgumentNullException.ThrowIfNull(curve);
        switch (curve.Keys.Count)
        {
            case 0:
                return 0.0;
            case 1:
                return curve.Keys[0].Value;
        }

        if (!double.IsFinite(timeSeconds))
        {
            return curve.Keys[0].Value;
        }

        double duration = curve.Keys[^1].Time;
        double t = loop && duration > 0.0
            ? PositiveModulo(timeSeconds, duration)
            : Math.Clamp(timeSeconds, curve.Keys[0].Time, duration);

        for (int i = 0; i < curve.Keys.Count - 1; i++)
        {
            WalkerCurveKey k0 = curve.Keys[i];
            WalkerCurveKey k1 = curve.Keys[i + 1];
            if (t > k1.Time && i < curve.Keys.Count - 2)
            {
                continue;
            }

            double dt = k1.Time - k0.Time;
            if (dt <= 0.0)
            {
                return k1.Value;
            }

            double u = Math.Clamp((t - k0.Time) / dt, 0.0, 1.0);
            return string.Equals(curve.Interpolation, "cubic", StringComparison.OrdinalIgnoreCase)
                ? EvaluateCubicHermite(k0.Value, k0.LeaveTangent * dt, k1.Value, k1.ArriveTangent * dt, u)
                : k0.Value + ((k1.Value - k0.Value) * u);
        }

        return curve.Keys[^1].Value;
    }

    /// <summary>Evaluates laser beam direct damage and paired burn effect metadata for <paramref name="hitCount"/> beam hits.</summary>
    public static (double Damage, WalkerStatusEffectDefaults BurnEffect) EvaluateLaserHit(int hitCount = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(hitCount);
        WalkerLaserDefaults defaults = WalkerInteriorClasses.LaserDefaults;
        return (defaults.DamagePerBeam * hitCount, defaults.BurnEffect);
    }

    /// <summary>
    /// Samples the motion curve belonging to the specified laser Blueprint class
    /// (<c>BP_Collector_Laser_01</c> or <c>BP_Collector_Laser_02</c>) so the two classes' curves are never mixed up.
    /// </summary>
    public static double SampleLaserCurve(string blueprint, double elapsedSeconds, bool loop = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(blueprint);
        return WalkerInteriorClasses.LaserCurvesByBlueprint.TryGetValue(blueprint, out WalkerCurveDefinition? curve)
            ? SampleCurve(curve, elapsedSeconds, loop)
            : throw new ArgumentException($"Unknown laser Blueprint '{blueprint}'.", nameof(blueprint));
    }

    /// <summary>
    /// Samples the compactor trap at <paramref name="elapsedSeconds"/> using the verified CDO killbox activation offsets
    /// and travel curve. <see cref="WalkerCompactorSample.PauseTimeSeconds"/> stays <see langword="null"/>.
    /// </summary>
    public static WalkerCompactorSample SampleCompactor(double elapsedSeconds)
    {
        WalkerCompactorDefaults defaults = WalkerInteriorClasses.CompactorDefaults;
        double clamped = double.IsFinite(elapsedSeconds) ? Math.Max(0.0, elapsedSeconds) : 0.0;
        double travel = SampleCurve(defaults.Curves[0], clamped, loop: false);
        return new WalkerCompactorSample(
            CompactorKillboxActive: clamped >= defaults.KillboxCompactorActivationOffset,
            MachineryKillboxActive: clamped >= defaults.KillboxMachineryActivationOffset,
            TravelDistanceCm: travel,
            PauseTimeSeconds: defaults.PauseTime);
    }

    /// <summary>
    /// Samples the electrofield trap rotation at <paramref name="elapsedSeconds"/> along the selected curve index
    /// (<c>0</c> = <c>C_Collector_Electrofield_01</c>, <c>1</c> = <c>C_Collector_Electrofield_02</c>).
    /// Native-only spin timing fields remain <see langword="null"/>.
    /// </summary>
    public static WalkerElectrofieldSample SampleElectrofield(double elapsedSeconds, int curveIndex = 0)
    {
        WalkerElectrofieldDefaults defaults = WalkerInteriorClasses.ElectrofieldDefaults;
        ArgumentOutOfRangeException.ThrowIfNegative(curveIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(curveIndex, defaults.Curves.Count);

        double angle = SampleCurve(defaults.Curves[curveIndex], elapsedSeconds, loop: true);
        return new WalkerElectrofieldSample(
            AngleDegrees: angle,
            StunEffect: defaults.StunEffect,
            BurnEffect: defaults.BurnEffect,
            SpinStart: defaults.SpinStart,
            SpinWindDownStart: defaults.SpinWindDownStart,
            SpinSymmetryFoldCount: defaults.SpinSymmetryFoldCount);
    }

    /// <summary>Samples the piston lift displacement in centimeters at <paramref name="elapsedSeconds"/> along <c>C_Collector_Piston_01</c>.</summary>
    public static double SamplePistonLiftCm(double elapsedSeconds) =>
        SampleCurve(WalkerInteriorClasses.PistonLiftCurve, elapsedSeconds, loop: false);

    private static double EvaluateCubicHermite(double p0, double m0, double p1, double m1, double u)
    {
        double u2 = u * u;
        double u3 = u2 * u;
        double h00 = (2.0 * u3) - (3.0 * u2) + 1.0;
        double h10 = u3 - (2.0 * u2) + u;
        double h01 = (-2.0 * u3) + (3.0 * u2);
        double h11 = u3 - u2;
        return (h00 * p0) + (h10 * m0) + (h01 * p1) + (h11 * m1);
    }

    private static double PositiveModulo(double value, double modulus)
    {
        double result = value % modulus;
        return result < 0.0 ? result + modulus : result;
    }
}
