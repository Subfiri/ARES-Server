using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Physics;

namespace Ares.Common.Game.Enemies;

/// <summary>A movement speed of a hovering ARC's controller.</summary>
/// <param name="MaxLean">Steepest lean into its travel, in degrees.</param>
/// <param name="RotationSpeed">Fastest it turns, in radians per second.</param>
/// <param name="AdditionalForce">Extra push toward its destination while it moves, in centimetres per second per second.</param>
public sealed record ArcHoverSpeedProfile(double MaxLean, double RotationSpeed, double AdditionalForce);

/// <summary>What a hovering ARC's movement speed is multiplied by while some of its thrusters are broken.</summary>
/// <param name="MaxLean">Multiplier of its steepest lean.</param>
/// <param name="RotationSpeed">Multiplier of its fastest turn.</param>
/// <param name="AdditionalForce">Multiplier of its extra push toward its destination.</param>
public sealed record ArcHoverSpeedMultipliers(double MaxLean, double RotationSpeed, double AdditionalForce);

/// <summary>
/// An ARC's body and hover controller, which take over from its idle movement when it is hit: its rigid body takes the
/// hit, its controller rights it and holds it where it was hit, and once it has been calm for a while it flies its idle
/// movement again. Positions are in its own axes (X forward, Z up), in centimetres from its
/// actor's origin. Its thrusters can break: each pushes from where it is, between a least and a most force, so with too
/// few left it cannot stay up.
/// </summary>
/// <param name="Mass">Mass, in kilograms.</param>
/// <param name="CenterOfMass">Centre of mass.</param>
/// <param name="Inertia">Moments of inertia about its X, Y and Z axes through its centre of mass, in kg·cm².</param>
/// <param name="LinearDamping">Linear damping, per second.</param>
/// <param name="AngularDamping">Angular damping, per second.</param>
/// <param name="Thrusters">Where its thrusters push from.</param>
/// <param name="Speeds">Its controller's movement speeds, slowest first (very slow, slow, normal, fast, very fast).</param>
/// <param name="RecoverySpeed">The speed its controller uses after a hit (one of <paramref name="Speeds"/>).</param>
/// <param name="RecoveryPush">Whether its recovery speed's extra push drives it back to where it was hit.</param>
/// <param name="HitMultipliers">How much of each force class's force a hit gives it, by class.</param>
/// <param name="CalmSeconds">Seconds without a hit after which it may go back to its idle movement.</param>
/// <param name="SettledSpin">It goes back only while it turns slower than this, in degrees per second.</param>
/// <param name="SettledTilt">It goes back only while it tilts less than this from level, in degrees.</param>
/// <param name="TiltResponse">How fast its controller wants to close a lean error, per second.</param>
/// <param name="TiltRateResponse">How fast its tilt rate follows the tilt rate its controller wants, per second.</param>
/// <param name="YawRateResponse">How fast its yaw rate follows the yaw rate its controller wants, per second.</param>
/// <param name="MinLiftShare">Smallest share of its thrust its controller counts as lifting when it is tilted (0 to 1).</param>
/// <param name="ThrusterResponse">How fast each thruster's force follows the force its controller asks of it, per second.</param>
/// <param name="MinLookAhead">Horizontal distance to its controller's aim at which it leans as far as its speed allows, in centimetres.</param>
public sealed record ArcPhysicsProfile(
    double Mass,
    Vector3D CenterOfMass,
    Vector3D Inertia,
    double LinearDamping,
    double AngularDamping,
    IReadOnlyList<Vector3D> Thrusters,
    IReadOnlyList<ArcHoverSpeedProfile> Speeds,
    ArcHoverSpeedProfile RecoverySpeed,
    bool RecoveryPush,
    IReadOnlyDictionary<ForceMagnitude, double> HitMultipliers,
    double CalmSeconds,
    double SettledSpin,
    double SettledTilt,
    double TiltResponse,
    double TiltRateResponse,
    double YawRateResponse,
    double MinLiftShare,
    double ThrusterResponse,
    double MinLookAhead)
{
    /// <summary>
    /// The impulse a hit of a force class gives it at the impact point: the class's force times its multiplier, applied at
    /// once as an impulse (the game's instant force).
    /// </summary>
    /// <param name="magnitude">The hit's force class.</param>
    /// <returns>The impulse, in kg·cm/s; 0 for a class without a fixed force.</returns>
    public double HitImpulse(ForceMagnitude magnitude) => ForceMagnitudes.Force(magnitude) * HitMultipliers.GetValueOrDefault(magnitude);

    /// <summary>
    /// How many hits of each force class push it within a second, by class; further ones do not push it. A class without a
    /// limit always does.
    /// </summary>
    public IReadOnlyDictionary<ForceMagnitude, int> HitsPerSecond { get; init; } = new Dictionary<ForceMagnitude, int>();

    /// <summary>The bone of each thruster's part, in the order of <see cref="Thrusters"/>; empty when they are not named.</summary>
    public IReadOnlyList<string> ThrusterBones { get; init; } = [];

    /// <summary>
    /// The outermost points of its body, on which it lies once it is dead or has too few thrusters left to fly; empty when
    /// they are not known, and it then lies on its collision sphere.
    /// </summary>
    public IReadOnlyList<Vector3D> Corners { get; init; } = [];

    /// <summary>
    /// The outermost points of what is left of its body once it is dead and its loose parts came off, on which its wreck
    /// lies; empty when that lies on <see cref="Corners"/> too.
    /// </summary>
    public IReadOnlyList<Vector3D> WreckCorners { get; init; } = [];

    /// <summary>Strongest force one thruster pushes with, in kg·cm/s², or null for no limit.</summary>
    public double? MaxThrusterForce { get; init; }

    /// <summary>
    /// Share of the average thrust of its working thrusters one thruster may pull down with to make a torque (0 = push only).
    /// </summary>
    public double DownforceFactorAllow { get; init; }

    /// <summary>
    /// How far broken thrusters unsettle it: the attitude its controller wants is drawn toward a noisy direction (down,
    /// toward its broken thrusters) by the broken share of its thrusters times this.
    /// </summary>
    public double DestroyedThrusterUnstableFactor { get; init; }

    /// <summary>
    /// With broken thrusters, the least share of its planned thrust its controller keeps while the working thrusters cannot
    /// give the whole torque that rights it (from 0 to 1): it gives up thrust for the torque down to this share, and torque
    /// beyond it.
    /// </summary>
    public double KeptThrustShare { get; init; }

    /// <summary>Whether with broken thrusters it turns its nose mostly away from its working thrusters.</summary>
    public bool OmniDirectional { get; init; }

    /// <summary>
    /// What its speeds are multiplied by with broken thrusters: the first entry with one broken, the next with two and so
    /// on, the last for any more; none leaves its speeds as they are.
    /// </summary>
    public IReadOnlyList<ArcHoverSpeedMultipliers> BrokenThrusterSpeedMultipliers { get; init; } = [];

    /// <summary>What is wrong with its thruster settings, or null when they are usable.</summary>
    /// <returns>A description naming the setting, or null.</returns>
    public string? ThrusterSettingsProblem()
    {
        if (ThrusterBones.Count != 0 && (ThrusterBones.Count != Thrusters.Count || ThrusterBones.Any(string.IsNullOrWhiteSpace)
            || ThrusterBones.Distinct(StringComparer.Ordinal).Count() != ThrusterBones.Count))
        {
            return "thrusterBones must name each thruster once, in the order of thrusters";
        }

        if (MaxThrusterForce is { } most && (most <= 0 || !double.IsFinite(most)))
        {
            return "maxThrusterForce must be a positive finite number";
        }

        if (DownforceFactorAllow < 0 || !double.IsFinite(DownforceFactorAllow) || DestroyedThrusterUnstableFactor is not (>= 0 and <= 1)
            || KeptThrustShare is not (>= 0 and <= 1))
        {
            return "downforceFactorAllow must be zero or more, destroyedThrusterUnstableFactor and keptThrustShare from 0 to 1";
        }

        return BrokenThrusterSpeedMultipliers.Any(scale => !(scale.MaxLean >= 0) || !(scale.RotationSpeed > 0) || !(scale.AdditionalForce >= 0)
            || !double.IsFinite(scale.MaxLean) || !double.IsFinite(scale.RotationSpeed) || !double.IsFinite(scale.AdditionalForce))
            ? "each brokenThrusterSpeedMultipliers entry needs a maxLean and additionalForce of zero or more and a positive rotationSpeed, all finite"
            : null;
    }
}

/// <summary>
/// The force class of the bullets each firearm fires, by the firearm's technical name. A variant of a firearm is named after
/// it with its changes at the end, and pushes like it unless it is listed itself.
/// </summary>
/// <param name="Default">The class of a firearm not listed.</param>
/// <param name="Firearms">The class of each listed firearm.</param>
public sealed record BulletImpacts(ForceMagnitude Default, IReadOnlyDictionary<string, ForceMagnitude> Firearms)
{
    private const char NameSeparator = '_';

    /// <summary>The force class of a firearm's bullets.</summary>
    /// <param name="firearm">The firearm's technical name, or null when unknown.</param>
    /// <returns>Its class, or <see cref="Default"/>.</returns>
    public ForceMagnitude Of(string? firearm)
    {
        for (string name = firearm ?? ""; name.Length > 0; name = name[..Math.Max(name.LastIndexOf(NameSeparator), 0)])
        {
            if (Firearms.TryGetValue(name, out ForceMagnitude magnitude))
            {
                return magnitude;
            }
        }

        return Default;
    }
}
