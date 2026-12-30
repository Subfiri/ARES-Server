using System.Text.Json.Serialization;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Enemies;

namespace Ares.Common.GameData;

/// <summary>The lasers of an ARC class: the capabilities of its capability service that burn along a beam.</summary>
/// <param name="ArcClass">The ARC's Blueprint class path.</param>
/// <param name="Lasers">Its laser capabilities, by capability id.</param>
public sealed record ArcLaserSet(string ArcClass, IReadOnlyList<ArcLaser> Lasers);

/// <summary>
/// A capability with which an ARC fires a beam that hurts whom it touches for as long as it touches them: its parts, the
/// state machine that times it and the ability that traces it. The beam follows its target (<see cref="Chase"/>), sweeps
/// over the place it was at (<see cref="Swipe"/>), or is one of several short ones, each fired at a place of its own. Times
/// are in seconds, distances in centimetres and speeds in cm/s.
/// </summary>
/// <param name="CapabilityId">The capability id (see <see cref="ArcWeapon"/>).</param>
/// <param name="Name">The capability's name (<c>OptionalName</c>), for example <c>Tracking Laser</c>.</param>
/// <param name="PartIds">The parts the capability belongs to, by part id (see <see cref="ArcDamageModel"/>).</param>
/// <param name="RequiredIntactness">Share of <paramref name="PartIds"/> that must be intact for the capability to work (see <see cref="ArcWeapon"/>).</param>
/// <param name="StateMachineClass">Class path of the capability's state machine.</param>
/// <param name="WindUpSeconds">Time from the state machine's wind-up to its first beam (<c>WindUpTime</c>).</param>
/// <param name="WindDownSeconds">Time from the end of its last beam until it can fire again (<c>WindDownTime</c>).</param>
/// <param name="Beams">How many beams it fires (<c>NumberOfActivations</c>).</param>
/// <param name="BeamGapSeconds">Time from the start of one beam to the next; 0 for a single beam (<c>TimeBetweenActivations</c>).</param>
/// <param name="BeamSeconds">How long a beam lasts.</param>
/// <param name="AbilityClass">Class path of the ability that traces the beam.</param>
/// <param name="Radius">Radius of the beam (<c>LaserRadius</c>).</param>
/// <param name="Beyond">How far past the place it is aimed at the beam reaches (<c>LaserExtensionPastTarget</c>).</param>
/// <param name="ShootPast">How far past its target that place is (<c>ShootPastTargetAmount</c>).</param>
/// <param name="HitsOwner">Whether a part of the ARC itself stops the beam, which ends it then (<c>bIgnoreAbilityOwner</c>).</param>
/// <param name="OncePerBeam">Whether a beam hurts whom it leaves and touches again only once (<c>bHitOnlyOnce</c>).</param>
/// <param name="DamageEffect">Class path of the gameplay effect whom it touches has meanwhile (of <c>LaserHitEffects</c>).</param>
/// <param name="Damage">The damage of each type that effect deals each time.</param>
/// <param name="DamageGapSeconds">Time from one time to the next (<c>Period</c>).</param>
/// <param name="DamageOnTouch">Whether it deals it as soon as the beam touches, not only once that time is over (<c>bExecutePeriodicEffectOnApplication</c>).</param>
/// <param name="Muzzles">Where the beam leaves each part, by part id.</param>
public sealed record ArcLaser(
    int CapabilityId,
    string Name,
    IReadOnlyList<int> PartIds,
    double RequiredIntactness,
    string StateMachineClass,
    double WindUpSeconds,
    double WindDownSeconds,
    int Beams,
    double BeamGapSeconds,
    double BeamSeconds,
    string AbilityClass,
    double Radius,
    double Beyond,
    double ShootPast,
    bool HitsOwner,
    bool OncePerBeam,
    string DamageEffect,
    IReadOnlyList<ArcAttackDamage> Damage,
    double DamageGapSeconds,
    bool DamageOnTouch,
    IReadOnlyList<ArcMuzzle> Muzzles)
{
    /// <summary>How the beam follows its target; null for one that does not.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ArcLaserChase? Chase { get; init; }

    /// <summary>How the beam sweeps over the place its target was at, one leg after the other; null for one that does not.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ArcLaserSwipeLeg>? Swipe { get; init; }

    /// <summary>The scorched ground the beam leaves; null for one that leaves none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ArcLaserScorch? Scorch { get; init; }

    /// <summary>The multi-target windup and shot schedule of a <c>UMultiTargetLaserAbility</c>; null for a single-target laser.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ArcLaserMultiTarget? MultiTarget { get; init; }

    /// <summary>The procedural pattern that spaces its beams; null for a fixed burst or a single duration beam.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ArcActivationPattern? Pattern { get; init; }
}

/// <summary>
/// How a multi-target laser winds up on each target and staggers its shots (<c>UMultiTargetLaserAbility</c>). Any field the
/// cooked Blueprint does not set is <see langword="null"/>. Times are in seconds; angles are in degrees.
/// </summary>
/// <param name="MaxNumTargets">Maximum targets it can acquire in one activation (<c>MaxNumTargets</c>).</param>
/// <param name="TargetConeAngleDegrees">Target acquisition cone angle (<c>TargetConeAngleDegrees</c>).</param>
/// <param name="TimeBetweenWindups">Delay between winding up successive targets (<c>TimeBetweenWindups</c>).</param>
/// <param name="TimeBetweenLastWindupAndFirstActivation">Delay from the last windup to the first beam (<c>TimeBetweenLastWindupAndFirstActivation</c>).</param>
/// <param name="TimeBetweenShots">Delay between consecutive target beams (<c>TimeBetweenShots</c>).</param>
/// <param name="TrackTargetDuringWindup">Whether it keeps tracking targets while winding up (<c>bTrackTargetDuringWindup</c>).</param>
/// <param name="TrackTargetDuringActive">Whether it keeps tracking targets while firing (<c>bTrackTargetDuringActive</c>).</param>
/// <param name="AllowIntentionalMisses">Whether intentional misses are allowed (<c>bShouldAllowIntentionalMisses</c>).</param>
/// <param name="MinTargetClearShot">Minimum clear-shot value required for a target (<c>MinTargetClearShot</c>).</param>
public sealed record ArcLaserMultiTarget(
    int? MaxNumTargets,
    double? TargetConeAngleDegrees,
    double? TimeBetweenWindups,
    double? TimeBetweenLastWindupAndFirstActivation,
    double? TimeBetweenShots,
    bool? TrackTargetDuringWindup,
    bool? TrackTargetDuringActive,
    bool? AllowIntentionalMisses,
    double? MinTargetClearShot)
{
    /// <summary>Utility curve by number of viable targets (<c>NumViableTargetsUtilityCurve</c>); null when unset.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FloatCurveKey>? NumViableTargetsUtilityCurve { get; init; }
}

/// <summary>How the place a beam is aimed at goes after its target: faster the farther the target is from the ARC.</summary>
/// <param name="NearSpeed">Its speed for a target that is near (<c>MinChaseSpeed</c>).</param>
/// <param name="NearDistance">Up to where a target is near.</param>
/// <param name="FarSpeed">Its speed for a target that is far (<c>MaxChaseSpeed</c>).</param>
/// <param name="FarDistance">From where a target is far.</param>
/// <param name="MaxDistance">Farthest place it is aimed at (<c>MaxCapabilityTraceLength</c>).</param>
public sealed record ArcLaserChase(double NearSpeed, double NearDistance, double FarSpeed, double FarDistance, double MaxDistance);

/// <summary>A leg of the way a beam sweeps, on a line from the ARC through the place its target was at.</summary>
/// <param name="From">Where it starts, that far past the target; before it when negative (<c>StartOffset</c>).</param>
/// <param name="To">Where it ends, counted the same way (<c>EndOffset</c>).</param>
/// <param name="Seconds">How long it takes (<c>Duration</c>).</param>
public sealed record ArcLaserSwipeLeg(double From, double To, double Seconds);

/// <summary>The ground a beam scorches where it meets the world, which burns whoever stands on it.</summary>
/// <param name="ActorClass">Class path of the actor that shows the scorched places (<c>SphereDamageActorClass</c>).</param>
/// <param name="Effect">Class path of the gameplay effect that burns (<c>ScorchEffect</c>).</param>
/// <param name="Radius">How far each place burns, and how far the next one is from it (<c>Radius</c>).</param>
/// <param name="Seconds">How long each place burns (<c>Duration</c>).</param>
/// <param name="MaxSlope">Steepest ground it scorches, in degrees (<c>MaxScorchAllowedSlopeAngle</c>).</param>
public sealed record ArcLaserScorch(string ActorClass, string Effect, double Radius, double Seconds, double MaxSlope);

/// <summary>The class defaults of the laser scripts, which an ARC's laser takes where its cooked objects set none.</summary>
public static class ArcLaserDefaults
{
    /// <summary><c>LaserRadius</c>, in centimetres.</summary>
    public const double Radius = 10;

    /// <summary><c>LaserExtensionPastTarget</c>, in centimetres.</summary>
    public const double Beyond = 500;

    /// <summary><c>MaxScorchAllowedSlopeAngle</c>, in degrees.</summary>
    public const double MaxSlope = 45;

    /// <summary><c>bIgnoreAbilityOwner</c>.</summary>
    public const bool IgnoresOwner = true;

    /// <summary><c>Duration</c> of the laser ability, in seconds.</summary>
    public const double Seconds = 100;

    /// <summary><c>bHitOnlyOnce</c>.</summary>
    public const bool OncePerBeam = false;

    /// <summary><c>Speed</c> of a chase, in cm/s.</summary>
    public const double ChaseSpeed = 500;

    /// <summary><c>Distance</c> of a chase, in centimetres.</summary>
    public const double ChaseDistance = 3000;

    /// <summary><c>Radius</c> of a scorched place, in centimetres.</summary>
    public const double ScorchRadius = 100;

    /// <summary><c>Duration</c> of a scorched place, in seconds.</summary>
    public const double ScorchSeconds = 5;
}
