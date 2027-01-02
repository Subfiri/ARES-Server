using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Common.GameData;

/// <summary>
/// What an ARC that lands uses against the people around it: the mines it lays, the lightning trails it sends, the shock it
/// lets out while it stands, and its hot hull; and what it does to land and to dock. Times are in seconds, distances in
/// centimetres and angles in degrees.
/// </summary>
/// <param name="ArcClass">The ARC's Blueprint class path.</param>
public sealed record ArcHazardSet(string ArcClass)
{
    /// <summary>The mines it lays, or null.</summary>
    public ArcMineLayer? Mines { get; init; }

    /// <summary>The lightning trails it sends at a target, or null.</summary>
    public ArcTrailStrike? Strike { get; init; }

    /// <summary>The shock it lets out while it stands on the ground, or null.</summary>
    public ArcThump? Thump { get; init; }

    /// <summary>Its take-offs, the quick one among them; empty for an ARC that does not land.</summary>
    public IReadOnlyList<ArcTakeoff> Takeoffs { get; init; } = [];

    /// <summary>The call that tells other ARCs whom it knows of, or null.</summary>
    public ArcAlertCall? Alert { get; init; }

    /// <summary>How its hull burns who stands on it, or null.</summary>
    public ArcHotHull? Hull { get; init; }

    /// <summary>What it does while it lands, or null for an ARC without a capability for it.</summary>
    public ArcTimedCapability? Land { get; init; }

    /// <summary>What it does while it docks at a ship, or null for an ARC that does not.</summary>
    public ArcTimedCapability? Dock { get; init; }

    /// <summary>How a raider on it sends it to the ship or away from it, or null for an ARC that does not dock.</summary>
    public ArcBreach? Breach { get; init; }

    /// <summary>The capabilities of the set, in no order.</summary>
    public IEnumerable<ArcTimedCapability> Capabilities() =>
        new[] { Mines?.Capability, Strike?.Capability, Thump?.Capability, Alert?.Capability, Land, Dock }.OfType<ArcTimedCapability>().Concat(Takeoffs.Select(takeoff => takeoff.Capability));

    /// <summary>The actors it lays or sends.</summary>
    /// <returns>Their class paths.</returns>
    public IEnumerable<string> ActorClasses() => new[] { Mines?.MineClass, Strike?.PodClass, Strike?.SeekerClass }.OfType<string>();
}

/// <summary>Whether an ARC can still use what it is made for.</summary>
public static class ArcTimedCapabilityParts
{
    /// <summary>Whether enough of a capability's parts are whole.</summary>
    /// <param name="capability">The capability.</param>
    /// <param name="health">The current health of every part of the ARC, by part id.</param>
    /// <returns>True when it can start and go on.</returns>
    public static bool Works(this ArcTimedCapability capability, IReadOnlyList<double> health)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(health);
        return capability.PartIds.Count(part => health[part] > 0) >= Math.Max(Math.Floor(capability.PartIds.Count * capability.RequiredIntactness), 1);
    }
}

/// <summary>A capability that winds up, waits, does its work and winds down.</summary>
/// <param name="CapabilityId">The capability id.</param>
/// <param name="Name">The capability's name (<c>OptionalName</c>).</param>
/// <param name="PartIds">The parts that have it, by part id.</param>
/// <param name="RequiredIntactness">Share of these parts it needs to work.</param>
/// <param name="StateMachineClass">Class path of its state machine.</param>
/// <param name="WindUpSeconds">Time it winds up (<c>WindUpTime</c>).</param>
/// <param name="ReadySeconds">Time it waits wound up (<c>ReadyTime</c>).</param>
/// <param name="WindDownSeconds">Time it winds down (<c>WindDownTime</c>).</param>
public sealed record ArcTimedCapability(
    int CapabilityId,
    string Name,
    IReadOnlyList<int> PartIds,
    double RequiredIntactness,
    string StateMachineClass,
    double WindUpSeconds,
    double ReadySeconds,
    double WindDownSeconds);

/// <summary>The mines an ARC throws around itself in a spiral.</summary>
/// <param name="Capability">Its capability.</param>
/// <param name="AbilityClass">Class path of its ability.</param>
/// <param name="ProjectileClass">Class path of the projectile that carries a mine to the ground.</param>
/// <param name="MineClass">Class path of the mine.</param>
/// <param name="DelaySeconds">Time from its activation to the first mine (<c>ActivationDelay</c>).</param>
/// <param name="Count">How many mines it lays (<c>NumProjectilesTotal</c>).</param>
/// <param name="ShotSeconds">Time between two mines (<c>ShotDelay</c>).</param>
/// <param name="TurnDegrees">How far the spiral turns in all (<c>TotalAngleDegrees</c>).</param>
/// <param name="MinPitch">The pitch of the first mine (<c>MinFirePitch</c>).</param>
/// <param name="MaxPitch">The pitch of the last mine (<c>MaxFirePitch</c>).</param>
/// <param name="SpreadDegrees">How far a mine strays from its direction (<c>ScatterVarianceDegrees</c>).</param>
/// <param name="MinSpeed">The slowest throw, in cm/s (<c>MinMuzzleSpeed</c>).</param>
/// <param name="MaxSpeed">The fastest throw, in cm/s (<c>MaxMuzzleSpeed</c>).</param>
/// <param name="Mine">What a mine does.</param>
public sealed record ArcMineLayer(
    ArcTimedCapability Capability,
    string AbilityClass,
    string ProjectileClass,
    string MineClass,
    double DelaySeconds,
    int Count,
    double ShotSeconds,
    double TurnDegrees,
    double MinPitch,
    double MaxPitch,
    double SpreadDegrees,
    double MinSpeed,
    double MaxSpeed,
    ArcMine Mine);

/// <summary>
/// A mine that feels who moves near it: fast movement builds it up until it goes off. Speeds are in cm/s and rates in shares
/// of a whole build-up per second.
/// </summary>
/// <param name="Health">Its health; it goes off when it is shot.</param>
/// <param name="Radius">How near it feels someone (<c>RadiusToCheck</c>).</param>
/// <param name="MinSpeed">The slowest movement it feels (<c>MinBuildUpSpeed</c>).</param>
/// <param name="MaxSpeed">The speed from which it builds up fastest (<c>MaxBuildUpSpeed</c>).</param>
/// <param name="MinRate">How fast it builds up at the slowest speed (<c>MinBuildUpRate</c>).</param>
/// <param name="MaxRate">How fast it builds up at the highest (<c>MaxBuildUpRate</c>).</param>
/// <param name="Exponent">How the rate grows between the two (<c>BuildUpExponent</c>).</param>
/// <param name="FarFactor">What the rate is multiplied by at the edge of its radius (<c>MinProximityMultiplier</c>).</param>
/// <param name="NearFactor">What the rate is multiplied by at the mine (<c>MaxProximityMultiplier</c>).</param>
/// <param name="DecayRate">How fast it calms down when nobody moves (<c>DecayRate</c>).</param>
/// <param name="LowThreshold">The build-up from which it warns (<c>DetectionStateLowThreshold</c>).</param>
/// <param name="HighThreshold">The build-up from which it warns loudly (<c>DetectionStateHighThreshold</c>).</param>
/// <param name="FuseSeconds">Time from a full build-up to the explosion (<c>PointOfNoReturnDuration</c>).</param>
/// <param name="MinTimeoutSeconds">The shortest time a mine told to go off waits (the delay <c>DelayedNoReturn</c>).</param>
/// <param name="MaxTimeoutSeconds">The longest time it waits.</param>
/// <param name="Area">Where its explosion reaches.</param>
/// <param name="DamageEffect">Class path of the effect that deals its damage.</param>
/// <param name="Damage">The damage at its middle.</param>
/// <param name="Push">How its explosion pushes.</param>
public sealed record ArcMine(
    double Health,
    double Radius,
    double MinSpeed,
    double MaxSpeed,
    double MinRate,
    double MaxRate,
    double Exponent,
    double FarFactor,
    double NearFactor,
    double DecayRate,
    double LowThreshold,
    double HighThreshold,
    double FuseSeconds,
    double MinTimeoutSeconds,
    double MaxTimeoutSeconds,
    BlastArea Area,
    string DamageEffect,
    ArcAttackDamage Damage,
    JumpMinePush Push);

/// <summary>A pod an ARC throws up, which bursts into seekers that each leave a trail of lightning.</summary>
/// <param name="Capability">Its capability.</param>
/// <param name="AbilityClass">Class path of its ability.</param>
/// <param name="PodClass">Class path of the pod.</param>
/// <param name="SeekerClass">Class path of a seeker.</param>
/// <param name="TiltDegrees">How far the throw leans from its muzzle's direction towards the target (<c>AngularTiltTowardsTarget</c>).</param>
/// <param name="PodSpeed">The speed of the throw, in cm/s (<c>MuzzleSpeed</c>).</param>
/// <param name="OutOffset">How far in front of its muzzle the pod appears (<c>SpawnLocationOutOffset</c>).</param>
/// <param name="Muzzles">Where it throws from: one of these.</param>
/// <param name="BurstSeconds">Time from the throw to the burst.</param>
/// <param name="Seekers">How many seekers the pod bursts into (<c>ScatterAmount</c>).</param>
/// <param name="SeekerSpeed">The speed they start with, in cm/s (<c>ScatterInitialVelocity</c>).</param>
/// <param name="MinDistance">The nearest target a seeker is sent at (<c>MinDistanceToTarget</c>).</param>
/// <param name="MaxDistance">The farthest (<c>MaxDistanceToTarget</c>).</param>
/// <param name="StartDegrees">How far off its target's direction a seeker starts at most (<c>MaxScatterDirectionDegreesFromTargetDir</c>).</param>
/// <param name="SensedSeconds">How long ago a target was sensed at most (<c>TimeSinceAnySenseRequired</c>).</param>
/// <param name="MinAside">How near the target a seeker without a target of its own goes (<c>AdditionalScattersRandom2DDistanceFromTarget</c>).</param>
/// <param name="MaxAside">How far from it.</param>
/// <param name="Seeker">How a seeker flies and what its trail does.</param>
public sealed record ArcTrailStrike(
    ArcTimedCapability Capability,
    string AbilityClass,
    string PodClass,
    string SeekerClass,
    double TiltDegrees,
    double PodSpeed,
    double OutOffset,
    IReadOnlyList<ArcMuzzle> Muzzles,
    double BurstSeconds,
    int Seekers,
    double SeekerSpeed,
    double MinDistance,
    double MaxDistance,
    double StartDegrees,
    double SensedSeconds,
    double MinAside,
    double MaxAside,
    ArcTrailSeeker Seeker);

/// <summary>A seeker that flies at its target and leaves a trail, which lightning runs along some time later.</summary>
/// <param name="TrackingSpeed">How fast it turns towards its target (<c>TargetTrackingSpeed</c>).</param>
/// <param name="MaxSpeed">Its speed, in cm/s (<c>MaxSpeed</c>).</param>
/// <param name="LeadSeconds">How far ahead of its target's movement it aims (<c>TargetVelocityPredictionTime</c>).</param>
/// <param name="AvoidanceStrength">How hard it turns away from what is in its way (<c>AvoidanceStrength</c>).</param>
/// <param name="PointDistance">The longest way between two points of the trail (<c>MaxTravelDistanceBetweenPoints</c>).</param>
/// <param name="PointSeconds">The longest time between two points (<c>TimeBetweenPoints</c>).</param>
/// <param name="MinPointDistance">The shortest way between two points (<c>MinimumDistanceBetweenPoints</c>).</param>
/// <param name="MaxPoints">How many points a trail has at most (<c>MaximumTrailPoints</c>).</param>
/// <param name="IgnitionSeconds">Time from its start until the lightning runs (<c>TimeUntilIgnition</c>).</param>
/// <param name="IgnitionSpeed">How fast the lightning runs along the trail, in cm/s (<c>IgnitionTrailSpeed</c>).</param>
/// <param name="Backwards">Whether the lightning starts at the end of the trail (<c>bIgniteBackwards</c>).</param>
/// <param name="Radius">How near the trail it hurts (<c>ExplosionRadius</c>).</param>
/// <param name="CharacterDamage">What it does to a character (<c>ActorDamagePerHit</c>).</param>
/// <param name="ArcDamage">What it does to an ARC (<c>ArcDamagePerHit</c>).</param>
/// <param name="DamageType">The damage type.</param>
/// <param name="EndFactor">How much more it does at the end of the trail (<c>AdditionalEndOfTrailSphereDamageMultipler</c>).</param>
/// <param name="EndArea">Where the explosion at the end of the trail reaches, or null when there is none.</param>
/// <param name="Effects">Class paths of the effects it applies besides its damage.</param>
/// <param name="StunSeconds">How long a character it hits is stunned; 0 for not.</param>
public sealed record ArcTrailSeeker(
    double TrackingSpeed,
    double MaxSpeed,
    double LeadSeconds,
    double AvoidanceStrength,
    double PointDistance,
    double PointSeconds,
    double MinPointDistance,
    int MaxPoints,
    double IgnitionSeconds,
    double IgnitionSpeed,
    bool Backwards,
    double Radius,
    double CharacterDamage,
    double ArcDamage,
    ArcDamageType DamageType,
    double EndFactor,
    BlastArea? EndArea,
    IReadOnlyList<string> Effects,
    double StunSeconds);

/// <summary>The shock an ARC that stands on the ground lets out, which pushes everybody near it away and hurts nobody.</summary>
/// <param name="Capability">Its capability.</param>
/// <param name="AbilityClass">Class path of its ability.</param>
/// <param name="Push">How hard it pushes.</param>
public sealed record ArcThump(ArcTimedCapability Capability, string AbilityClass, BlastPush Push);

/// <summary>A take-off of an ARC that stands on the ground.</summary>
/// <param name="Capability">Its capability.</param>
/// <param name="AbilityClass">Class path of its ability.</param>
/// <param name="Emergency">Whether it is the quick one, which it takes when it is attacked.</param>
public sealed record ArcTakeoff(ArcTimedCapability Capability, string AbilityClass, bool Emergency);

/// <summary>A call that tells the ARCs around whom an ARC knows of.</summary>
/// <param name="Capability">Its capability.</param>
/// <param name="AbilityClass">Class path of its ability.</param>
/// <param name="Range">How far it reaches (<c>NetworkAlertRange</c>).</param>
public sealed record ArcAlertCall(ArcTimedCapability Capability, string AbilityClass, double Range);

/// <summary>A hull that heats up under who stands on it.</summary>
/// <param name="BuildUpSeconds">Time until it burns (<c>BuildUpTime</c>).</param>
/// <param name="ActiveSeconds">How long it burns (<c>ActiveTime</c>).</param>
/// <param name="CooldownSeconds">How long it cools down after (<c>CooldownTime</c>).</param>
/// <param name="TickSeconds">How often it sets who stands on it on fire (<c>TickFrequency</c>).</param>
/// <param name="BurningEffect">Class path of the effect it applies (<c>BurningGameplayEffect</c>).</param>
/// <param name="PartIds">The parts that burn who stands on them.</param>
/// <param name="Reach">How far from its middle somebody can stand on it (<c>DistanceToCheck</c>).</param>
/// <param name="MiddleHeight">How far above the ARC's place that middle is.</param>
public sealed record ArcHotHull(
    double BuildUpSeconds,
    double ActiveSeconds,
    double CooldownSeconds,
    double TickSeconds,
    string BurningEffect,
    IReadOnlyList<int> PartIds,
    double Reach,
    double MiddleHeight);

/// <summary>The hold with which a raider breaches an ARC that carries raiders to a ship.</summary>
/// <param name="Interaction">The hold and its animation.</param>
/// <param name="Place">Where its prompt is, in the ARC's own axes.</param>
/// <param name="Seconds">How long the ARC stays breached.</param>
public sealed record ArcBreach(BunkerInteraction Interaction, Vector3D Place, double Seconds);

/// <summary>The class defaults of the scripts of these attacks, which take their place where an ARC's cooked objects set none.</summary>
public static class ArcHazardDefaults
{
    /// <summary><c>ShotDelay</c> of a mine layer, in seconds.</summary>
    public const double ShotSeconds = 0.05;

    /// <summary><c>MaxFirePitch</c> of a mine layer.</summary>
    public const double MaxPitch = 0;

    /// <summary><c>MaxBuildUpSpeed</c> of a mine, in cm/s.</summary>
    public const double MaxBuildUpSpeed = 500;

    /// <summary><c>MaxBuildUpRate</c> of a mine.</summary>
    public const double MaxBuildUpRate = 2;

    /// <summary><c>MaxProximityMultiplier</c> of a mine.</summary>
    public const double NearFactor = 2;

    /// <summary><c>BuildUpExponent</c> of a mine.</summary>
    public const double BuildUpExponent = 3;

    /// <summary><c>DecayRate</c> of a mine.</summary>
    public const double DecayRate = 0.1;

    /// <summary><c>DetectionStateHighThreshold</c> of a mine.</summary>
    public const double HighThreshold = 0.6;

    /// <summary><c>MaxDistanceToTarget</c> of a pod, in centimetres.</summary>
    public const double MaxTargetDistance = 15000;

    /// <summary><c>MaximumTrailPoints</c> of a seeker.</summary>
    public const int MaxTrailPoints = 40;

    /// <summary><c>TimeUntilIgnition</c> of a seeker, in seconds.</summary>
    public const double IgnitionSeconds = 2.5;

    /// <summary><c>AdditionalEndOfTrailSphereDamageMultipler</c> of a seeker.</summary>
    public const double EndFactor = 1.5;

    /// <summary><c>EndOfTrailExplosionRadius</c> of a seeker, in centimetres.</summary>
    public const double EndRadius = 500;

    /// <summary><c>NetworkAlertRange</c>, in centimetres.</summary>
    public const double AlertRange = 25000;

    /// <summary><c>TickFrequency</c> of a hot hull, in seconds.</summary>
    public const double HullTickSeconds = 0.5;
}
