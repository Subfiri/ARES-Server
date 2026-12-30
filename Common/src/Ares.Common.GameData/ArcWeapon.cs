using System.Text.Json.Serialization;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Common.GameData;

/// <summary>The weapons of an ARC class: the capabilities of its capability service that fire a trace projectile ability.</summary>
/// <param name="ArcClass">The ARC's Blueprint class path.</param>
/// <param name="Weapons">Its weapon capabilities, by capability id.</param>
public sealed record ArcWeaponSet(string ArcClass, IReadOnlyList<ArcWeapon> Weapons);

/// <summary>
/// A weapon capability of an ARC: its parts, the turret state machine that drives it and the projectile ability it fires.
/// </summary>
/// <param name="CapabilityId">
/// The capability id: its place among the capabilities the capability service's definitions make, where a definition makes
/// one, one per matching part, or none when no part matches it.
/// </param>
/// <param name="Name">The capability's name (<c>OptionalName</c>), for example <c>Rifle</c>.</param>
/// <param name="PartIds">
/// The parts whose tags match the capability's required tags, or the one of them a capability made per matching part
/// belongs to, by part id (see <see cref="ArcDamageModel"/>).
/// </param>
/// <param name="RequiredIntactness">
/// Share of <paramref name="PartIds"/> that must be intact for the capability to work (<c>RequiredIntactnessUNorm</c>): it
/// needs at least <c>max(floor(parts × share), 1)</c> intact parts.
/// </param>
/// <param name="RequireTargetToStart">Whether the capability starts only with a target (<c>bRequireTargetToStart</c>).</param>
/// <param name="StateMachineClass">Class path of the capability's state machine.</param>
/// <param name="WindUpSeconds">Time the turret tracks its target before it fires (<c>WindUpTime</c>).</param>
/// <param name="WindDownSeconds">Time the turret stays on after firing (<c>WindDownTime</c>).</param>
/// <param name="LockBeforeActivation">Whether the turret locks its aim before it fires (<c>LockBeforeActivation</c>).</param>
/// <param name="Pattern">The activation pattern of one firing.</param>
/// <param name="Ability">The projectile ability each activation fires.</param>
/// <param name="Damage">
/// The damage one bullet's impact effects deal before the target's modifiers: the damage the ARC's balancing entry gives
/// <paramref name="PartIds"/> (a <c>DamageData</c> section whose query matches the part's tags), else
/// <see cref="ArcWeaponDefaults.DamageType"/> and <see cref="ArcWeaponDefaults.Damage"/>.
/// </param>
/// <param name="Muzzles">The muzzle of each part in <paramref name="PartIds"/>, in the same order; of a <see cref="Barrage"/> those of the parts it is fired from, which are others.</param>
public sealed record ArcWeapon(
    int CapabilityId,
    string Name,
    IReadOnlyList<int> PartIds,
    double RequiredIntactness,
    bool RequireTargetToStart,
    string StateMachineClass,
    double WindUpSeconds,
    double WindDownSeconds,
    bool LockBeforeActivation,
    ArcActivationPattern Pattern,
    ArcProjectileAbility Ability,
    ArcAttackDamage Damage,
    IReadOnlyList<ArcMuzzle> Muzzles)
{
    /// <summary>What it fires when that is a missile, an actor that explodes where it hits; null for a weapon that fires bullets.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ArcMissile? Missile { get; init; }

    /// <summary>How it aims when what it fires are shells in a high arc, each an actor that explodes where it hits; null for any other weapon.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ArcMortar? Mortar { get; init; }

    /// <summary>How it covers a piece of ground with shells, one after the other; null for any other weapon.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ArcBarrage? Barrage { get; init; }

    /// <summary>The pellets each activation fires, for a shotgun; null for any other weapon.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ArcPellets? Pellets { get; init; }

    /// <summary>Whether each of its shots is an actor that explodes where it hits, not a bullet.</summary>
    [JsonIgnore]
    public bool FiresMissiles => Missile is not null || Mortar is not null || Barrage is not null;

    /// <summary>The class paths of what it fires: its projectile, then the grenades that bursts into if it does.</summary>
    [JsonIgnore]
    public IEnumerable<string> ProjectileClasses =>
        Mortar?.Scatter is { } scatter ? [Ability.ProjectileClass, scatter.Grenade.ProjectileClass] : [Ability.ProjectileClass];

    /// <summary>
    /// How it fires at nearer targets, the nearest first, for a weapon whose state machine chooses by the target's distance;
    /// its own timing and pattern then are for a target farther than all of them. Null for any other weapon.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ArcRangeMode>? Nearer { get; init; }

    /// <summary>
    /// How it fires with many targets, for a weapon whose state machine chooses by how many its ARC has; its own timing and
    /// pattern then are for fewer. Null for any other weapon.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ArcCrowdMode? Crowded { get; init; }
}

/// <summary>How a weapon fires while its ARC has many targets (see <see cref="ArcWeapon.Crowded"/>).</summary>
/// <param name="Targets">How many targets that takes at least.</param>
/// <param name="WindUpSeconds">Time the turret tracks its target before it fires.</param>
/// <param name="WindDownSeconds">Time the turret stays on after firing.</param>
/// <param name="Pattern">The activation pattern of one firing.</param>
public sealed record ArcCrowdMode(int Targets, double WindUpSeconds, double WindDownSeconds, ArcActivationPattern Pattern);

/// <summary>How a weapon fires at a target up to a distance (see <see cref="ArcWeapon.Nearer"/>).</summary>
/// <param name="Within">Level distance up to which it fires like this, in centimetres.</param>
/// <param name="WindUpSeconds">Time the turret tracks its target before it fires.</param>
/// <param name="WindDownSeconds">Time the turret stays on after firing.</param>
/// <param name="Pattern">The activation pattern of one firing.</param>
public sealed record ArcRangeMode(double Within, double WindUpSeconds, double WindDownSeconds, ArcActivationPattern Pattern);

/// <summary>What a weapon's missile does besides flying like its bullet would (see <see cref="ArcProjectileAbility"/>).</summary>
/// <param name="Area">Where its explosion reaches, and how the weapon's damage weakens there.</param>
public sealed record ArcMissile(BlastArea Area)
{
    /// <summary>How it finds its target by itself; null for one that flies straight on.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ArcHoming? Homing { get; init; }
}

/// <summary>
/// How a capability's state machine spaces the activations of one firing (<c>FCapabilityActivationPatternData</c>). Times
/// are in seconds.
/// </summary>
/// <param name="Kind">The pattern kind.</param>
/// <param name="NumberOfActivations">Activations of a pattern of a fixed count (<c>NumberOfActivations</c>).</param>
/// <param name="TimeBetweenActivations">Delay between two activations inside a burst (<c>TimeBetweenActivations</c>).</param>
/// <param name="TimeBetweenActivationsRandomness">
/// How far a procedural delay inside a burst is drawn either side of <paramref name="TimeBetweenActivations"/>
/// (<c>TimeBetweenActivationsRandomness</c>, 0 for none).
/// </param>
/// <param name="DesiredPatternDuration">Length a procedural pattern plans its activation count from (<c>DesiredPatternDuration</c>).</param>
/// <param name="AddImmediateInitialBurst">Whether a procedural pattern's first activation comes at once (<c>bAddImmediateInitialBurst</c>).</param>
/// <param name="BurstType">How a procedural pattern splits its activations into bursts (<c>BurstType</c>).</param>
public sealed record ArcActivationPattern(
    ArcActivationPatternKind Kind,
    int NumberOfActivations,
    double TimeBetweenActivations,
    double TimeBetweenActivationsRandomness,
    double DesiredPatternDuration,
    bool AddImmediateInitialBurst,
    ArcProceduralBurstType BurstType);

/// <summary>
/// The trace projectile ability a weapon capability fires (a Blueprint deriving from <c>UTraceProjectileAbility</c>): its
/// class default's members, or <see cref="ArcWeaponDefaults"/> where it sets none. Distances are in centimetres.
/// </summary>
/// <param name="AbilityClass">Class path of the ability.</param>
/// <param name="ProjectileClass">Class path of the projectile whose bullets it fires (<c>ProjectileClass</c>).</param>
/// <param name="DamageEffects">Class paths of the gameplay effects a bullet applies on impact, in stored order (<c>ImpactEffects</c>).</param>
/// <param name="MuzzleSpeed">Bullet speed, in centimetres per second (<c>MuzzleSpeed</c>).</param>
/// <param name="BulletRangeMultiplier">The bullet's range over its speed (<c>BulletRangeMultiplier</c>).</param>
/// <param name="GravityScale">Gravity scale of the bullet (<c>ProjectileGravityScale</c>).</param>
/// <param name="PredictTargetMovement">Whether a shot leads its target (<c>bPredictTargetMovement</c>).</param>
/// <param name="PredictionWeight">Share of the target's velocity a lead uses (<c>PredictionWeight</c>).</param>
/// <param name="OnlyPredictMovementWithSight">Whether a shot leads only a target the ARC sees (<c>bOnlyPredictMovementWithSight</c>).</param>
/// <param name="MaxMuzzleDeviationDegrees">
/// Most a shot may turn away from the direction its gun points in, in degrees (<c>MaxMuzzleDeviationAngleDeg</c>). It does not
/// limit how far a gun leads its target, since the gun itself turns to the lead.
/// </param>
/// <param name="SpawnLocationOutOffset">How far along the shot direction a bullet starts in front of the muzzle (<c>SpawnLocationOutOffset</c>).</param>
/// <param name="MuzzleSocketName">The name of the muzzle socket the ability fires from (<c>MuzzleSocketName</c>).</param>
/// <param name="UseComplexBallistics">
/// Whether a shot is aimed with the game's complex ballistic prediction instead of its simple one
/// (<c>bUseComplexBallistic</c>). Both take the bullet's speed and gravity and the target's velocity.
/// </param>
public sealed record ArcProjectileAbility(
    string AbilityClass,
    string ProjectileClass,
    IReadOnlyList<string> DamageEffects,
    double MuzzleSpeed,
    double BulletRangeMultiplier,
    double GravityScale,
    bool PredictTargetMovement,
    double PredictionWeight,
    bool OnlyPredictMovementWithSight,
    double MaxMuzzleDeviationDegrees,
    double SpawnLocationOutOffset,
    string MuzzleSocketName,
    bool UseComplexBallistics = ArcWeaponDefaults.UseComplexBallistics)
{
    /// <summary>The bullet's range: <see cref="MuzzleSpeed"/> × <see cref="BulletRangeMultiplier"/>.</summary>
    public double Range => MuzzleSpeed * BulletRangeMultiplier;
}

/// <summary>The muzzle of a weapon part: a socket of the ARC's skeletal mesh on the part's bone, or a bone.</summary>
/// <param name="PartId">The part.</param>
/// <param name="Socket">The name of the socket or bone.</param>
/// <param name="Transform">The socket in the mesh's space with every bone in its reference pose.</param>
public sealed record ArcMuzzle(int PartId, string Socket, Transform Transform);

/// <summary>A capability's activation pattern kind (<c>ECapabilityActivationPattern</c>).</summary>
public enum ArcActivationPatternKind
{
    /// <summary>One activation.</summary>
    Single = 0,

    /// <summary>A burst of <see cref="ArcActivationPattern.NumberOfActivations"/>.</summary>
    Burst = 1,

    /// <summary>Activations until stopped.</summary>
    Continuous = 2,

    /// <summary>Activations at authored times.</summary>
    CustomPattern = 3,

    /// <summary>Activations for a duration.</summary>
    Duration = 4,

    /// <summary>Every activation at once.</summary>
    AtOnce = 5,

    /// <summary>No activation.</summary>
    NoActivation = 6,

    /// <summary>Bursts the server and clients generate from a shared seed.</summary>
    Procedural = 7,
}

/// <summary>How a procedural activation pattern splits its activations into bursts (<c>ECapabilityProceduralBurstType</c>).</summary>
public enum ArcProceduralBurstType
{
    /// <summary>Medium-length bursts.</summary>
    Mixed = 0,

    /// <summary>Shorter bursts.</summary>
    Short = 1,

    /// <summary>Longer bursts.</summary>
    Long = 2,
}

/// <summary>
/// The class and struct defaults of the capability and projectile ability scripts that an ARC's weapon takes where its
/// cooked objects set none, and the script constants of a trace projectile ability.
/// </summary>
public static class ArcWeaponDefaults
{
    /// <summary><c>RequiredIntactnessUNorm</c> of a capability definition.</summary>
    public const double RequiredIntactness = 1;

    /// <summary><c>bRequireTargetToStart</c> of a capability definition.</summary>
    public const bool RequireTargetToStart = false;

    /// <summary><c>bCreatePerMatchingPart</c> of a capability definition.</summary>
    public const bool CreatePerMatchingPart = false;

    /// <summary><c>ActivationPattern</c> of the activation pattern data.</summary>
    public const ArcActivationPatternKind PatternKind = ArcActivationPatternKind.Single;

    /// <summary><c>NumberOfActivations</c> of the activation pattern data.</summary>
    public const int NumberOfActivations = 1;

    /// <summary><c>TimeBetweenActivations</c> of the activation pattern data, in seconds.</summary>
    public const double TimeBetweenActivations = 0.1;

    /// <summary><c>TimeBetweenActivationsRandomness</c> of the activation pattern data, in seconds.</summary>
    public const double TimeBetweenActivationsRandomness = 0;

    /// <summary><c>DesiredPatternDuration</c> of the activation pattern data, in seconds.</summary>
    public const double DesiredPatternDuration = 2;

    /// <summary><c>bAddImmediateInitialBurst</c> of the activation pattern data.</summary>
    public const bool AddImmediateInitialBurst = false;

    /// <summary><c>BurstType</c> of the activation pattern data.</summary>
    public const ArcProceduralBurstType BurstType = ArcProceduralBurstType.Mixed;

    /// <summary><c>MuzzleSocketName</c> of a projectile ability.</summary>
    public const string MuzzleSocketName = "Muzzle";

    /// <summary><c>SpawnLocationOutOffset</c> of a projectile ability, in centimetres.</summary>
    public const double SpawnLocationOutOffset = 0;

    /// <summary><c>MuzzleSpeed</c> of a projectile ability, in centimetres per second.</summary>
    public const double MuzzleSpeed = 1000;

    /// <summary><c>bPredictTargetMovement</c> of a projectile ability.</summary>
    public const bool PredictTargetMovement = false;

    /// <summary><c>PredictionWeight</c> of a projectile ability.</summary>
    public const double PredictionWeight = 1;

    /// <summary><c>bOnlyPredictMovementWithSight</c> of a projectile ability.</summary>
    public const bool OnlyPredictMovementWithSight = true;

    /// <summary><c>MaxMuzzleDeviationAngleDeg</c> of a projectile ability, in degrees.</summary>
    public const double MaxMuzzleDeviationDegrees = 5;

    /// <summary><c>ProjectileGravityScale</c> of a projectile ability.</summary>
    public const double GravityScale = 1;

    /// <summary><c>bUseComplexBallistic</c> of a projectile ability.</summary>
    public const bool UseComplexBallistics = false;

    /// <summary><c>BulletRangeMultiplier</c> of a trace projectile ability.</summary>
    public const double BulletRangeMultiplier = 2;

    /// <summary>Seconds a missile flies before it is gone, which is its range over its speed.</summary>
    public const double MissileLifetime = 30;

    /// <summary>
    /// The damage type of an attacking part its ARC's balancing entry gives no damage, and of a damage section that stores
    /// none (<c>DamageType</c>).
    /// </summary>
    public const ArcDamageType DamageType = ArcDamageType.Blunt;

    /// <summary>
    /// The damage of an attacking part its ARC's balancing entry gives no damage, and of a damage section that stores none
    /// (<c>Damage</c>).
    /// </summary>
    public const double Damage = 0;

    /// <summary>The collision channel a trace projectile ability's bullets trace on.</summary>
    public const CollisionChannel BulletTraceChannel = GameCollisionChannels.AiTraceProjectile;
}
