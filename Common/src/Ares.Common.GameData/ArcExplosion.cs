using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Common.GameData;

/// <summary>The explosions of an ARC class: the capabilities of its capability service that blow one of its parts up.</summary>
/// <param name="ArcClass">The ARC's Blueprint class path.</param>
/// <param name="Explosions">Its explosion capabilities, by capability id.</param>
public sealed record ArcExplosionSet(string ArcClass, IReadOnlyList<ArcExplosion> Explosions);

/// <summary>
/// A capability of an ARC that blows it up: its parts, the state machine that winds it up, the ability's timer and what the
/// blast does. Times are in seconds.
/// </summary>
/// <param name="CapabilityId">The capability id (see <see cref="ArcWeapon"/>).</param>
/// <param name="Name">The capability's name (<c>OptionalName</c>), for example <c>Explode</c>.</param>
/// <param name="PartIds">The parts the capability belongs to, by part id (see <see cref="ArcDamageModel"/>); the blast starts from them.</param>
/// <param name="RequiredIntactness">Share of <paramref name="PartIds"/> that must be intact for the capability to work (see <see cref="ArcWeapon"/>).</param>
/// <param name="RequireTargetToStart">Whether the capability starts only with a target (<c>bRequireTargetToStart</c>).</param>
/// <param name="StateMachineClass">Class path of the capability's state machine.</param>
/// <param name="WindUpSeconds">Time from the state machine's wind-up to its activation (<c>WindUpTime</c>).</param>
/// <param name="WindDownSeconds">Time from an interrupted wind-up to its stop (<c>WindDownTime</c>).</param>
/// <param name="AbilityClass">Class path of the ability the activation runs.</param>
/// <param name="TimerSeconds">Time from the activation to the blast (<c>ExplosionTimer</c>).</param>
/// <param name="DamageEffect">Class path of the gameplay effect the blast applies (<c>ExplosionEffect</c>).</param>
/// <param name="Damage">The damage of each type at the full share, before the target's modifiers.</param>
/// <param name="Area">Where the blast reaches and how it weakens.</param>
/// <param name="DestroyedPartIds">The ARC's own parts the blast breaks outright once it has dealt its damage (<c>ForceDestroyPartQuery</c>).</param>
/// <param name="ReadySeconds">Time a state machine that is no turret waits between its wind-up and its activation (<c>ReadyTime</c>); 0 for a turret.</param>
public sealed record ArcExplosion(
    int CapabilityId,
    string Name,
    IReadOnlyList<int> PartIds,
    double RequiredIntactness,
    bool RequireTargetToStart,
    string StateMachineClass,
    double WindUpSeconds,
    double WindDownSeconds,
    string AbilityClass,
    double TimerSeconds,
    string DamageEffect,
    IReadOnlyList<ArcAttackDamage> Damage,
    BlastArea Area,
    IReadOnlyList<int> DestroyedPartIds,
    double ReadySeconds = 0)
{
    /// <summary>How far above the ARC's middle what shields from the blast is looked for, in centimetres (<c>OcclusionCheckZOffset</c> of a shockwave).</summary>
    public double RaisedBy { get; init; }

    /// <summary>How it pushes the characters it reaches; null when it does not.</summary>
    public BlastPush? Push { get; init; }

    /// <summary>The foot it comes from, for an ARC that stomps; null for any other. <see cref="TimerSeconds"/> is how long the foot is on its way.</summary>
    public ArcStomp? Stomp { get; init; }
}

/// <summary>The class defaults of the explosion scripts, which an ARC's explosion takes where its cooked objects set none.</summary>
public static class ArcExplosionDefaults
{
    /// <summary><c>ExplosionTimer</c> of an explode ability, in seconds.</summary>
    public const double TimerSeconds = 3;

    /// <summary><c>Radius</c> of a sphere target type, in centimetres.</summary>
    public const double Radius = 100;

    /// <summary><c>bAffectedByOcclusion</c> of a sphere target type.</summary>
    public const bool Occluded = true;

    /// <summary><c>bUseSphericOcclusionSource</c> of a sphere target type.</summary>
    public const bool SphericOcclusionSource = false;

    /// <summary><c>SphereSourceRadius</c> of a sphere target type, in centimetres.</summary>
    public const double SourceRadius = 100;

    /// <summary><c>SphereSourceRadiusTraceMarginFraction</c> of a sphere target type.</summary>
    public static Vector3D SourceMargins => Vector3D.One;

    /// <summary><c>OcclusionEffectContribution</c> of a sphere target type.</summary>
    public static BlastLines SourceLines { get; } = new(0.5, 0.3, 0.2);

    /// <summary><c>bCheckTeam</c> of a sphere target type.</summary>
    public const bool ChecksTeam = false;

    /// <summary><c>bIgnoreSelf</c> of a part's explosion settings.</summary>
    public const bool IgnoresSelf = false;

    /// <summary>The collision channel that shields a character from a blast.</summary>
    public const CollisionChannel OcclusionTraceChannel = GameCollisionChannels.DamageOcclusion;

    /// <summary>The collision channel that shields the parts of an ARC from a blast.</summary>
    public const CollisionChannel PartOcclusionTraceChannel = CollisionChannel.Visibility;
}
