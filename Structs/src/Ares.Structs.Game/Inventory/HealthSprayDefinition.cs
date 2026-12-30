using System.Collections.Immutable;
using Ares.Structs.Core.Geometry;

namespace Ares.Structs.Game.Inventory;

/// <summary>One of the balls the shape of a spray is made of.</summary>
/// <param name="Centre">Its centre on the shape's own axes, in centimetres. The shape stands upright, with its narrow end on top.</param>
/// <param name="Radius">Its radius, in centimetres.</param>
public readonly record struct SprayBall(Vector3D Centre, double Radius);

/// <summary>
/// The shape a spray reaches characters with (<c>UBaseSprayItem</c>), held in front of the raider who sprays. Walls do not stop it
/// (<c>bLimitFromCollision</c>).
/// </summary>
/// <param name="ForwardsOffset">How far in front of the raider it is held, in centimetres (<c>SprayCollisionForwardsOffset</c>).</param>
/// <param name="UpwardsOffset">How far above the raider's middle it is held, in centimetres (<c>SprayCollisionUpwardsOffset</c>).</param>
/// <param name="Scale">How much larger than its balls it is (<c>SprayCollisionScale</c>).</param>
/// <param name="Balls">What it is made of, before it is scaled.</param>
public sealed record SprayReach(double ForwardsOffset, double UpwardsOffset, double Scale, ImmutableArray<SprayBall> Balls);

/// <summary>
/// A spray that heals (<c>UHealthSpray</c>), from its Blueprint class and its item asset. Its primary use heals the raider who holds
/// it, its secondary use those in front of them, both for as long as the control is held.
/// </summary>
/// <param name="TechnicalName">The item's technical name.</param>
/// <param name="ItemClass">The item's Blueprint class path.</param>
/// <param name="HealthPerApplication">Health each application gives (<c>DamagePerApplication</c>, which is negative).</param>
/// <param name="ApplicationPeriod">Seconds between two applications (<c>HealingEffectPeriod</c>).</param>
/// <param name="WearPerSecond">Share of its durability a second of the primary use takes.</param>
/// <param name="SecondaryWearPerSecond">Share of its durability a second of the secondary use takes.</param>
/// <param name="WalkOnPrimaryUse">Whether its holder can only walk during the primary use.</param>
/// <param name="WalkOnSecondaryUse">Whether its holder can only walk during the secondary use.</param>
/// <param name="BlockSprintDuringUse">Whether its holder cannot sprint during either use (<c>bBlockSprintDuringPrimaryUse</c>).</param>
/// <param name="Reach">Whom the secondary use reaches.</param>
public sealed record HealthSprayDefinition(
    string TechnicalName,
    string ItemClass,
    double HealthPerApplication,
    double ApplicationPeriod,
    double WearPerSecond,
    double SecondaryWearPerSecond,
    bool WalkOnPrimaryUse,
    bool WalkOnSecondaryUse,
    bool BlockSprintDuringUse,
    SprayReach Reach);
