using System.Collections.Immutable;
using Ares.Structs.Game.Characters;

namespace Ares.Structs.Game.Inventory;

/// <summary>
/// A spray that burns whom it reaches (<c>UOffensiveSpray</c>), from its Blueprint class, its effect and its item asset. It has a
/// primary use only, which runs for as long as the control is held, and walls stop it (<c>bLimitFromCollision</c>).
/// </summary>
/// <param name="TechnicalName">The item's technical name.</param>
/// <param name="ItemClass">The item's Blueprint class path.</param>
/// <param name="Burn">The burn of everyone it reaches, for as long as it does (<c>SprayGameplayEffect</c>).</param>
/// <param name="WearPerSecond">Share of its durability a second of its use takes.</param>
/// <param name="WalkOnPrimaryUse">Whether its holder can only walk during its use.</param>
/// <param name="BlockSprintDuringUse">Whether its holder cannot sprint during its use (<c>bBlockSprintDuringPrimaryUse</c>).</param>
/// <param name="Reach">Whom it reaches.</param>
/// <param name="PartBalls">What it looks for the parts of an ARC with, held and scaled as its shape is (<c>PartOverlappers</c>).</param>
public sealed record FlameSprayDefinition(
    string TechnicalName,
    string ItemClass,
    BurningEffect Burn,
    double WearPerSecond,
    bool WalkOnPrimaryUse,
    bool BlockSprintDuringUse,
    SprayReach Reach,
    ImmutableArray<SprayBall> PartBalls)
{
    /// <summary>
    /// The base of the logarithm by which the damage grows with the number of parts of an ARC it reaches
    /// (<c>CalculateAreaDamageAffectedDegree_PartLogScaling</c>).
    /// </summary>
    public const double PartLogBase = 5;
}
