using Ares.Structs.Game.Characters;

namespace Ares.Structs.Game.Inventory;

/// <summary>What a healing item restores when its use completes.</summary>
public enum HealingEffectKind
{
    /// <summary>Restores health (<c>UHealingDualUseItem</c>): <c>Healing</c>, instantly or over time.</summary>
    Health,

    /// <summary>Restores the equipped shield (<c>UShieldRepairItem</c>): <c>ArmorToRepair</c>.</summary>
    Shield,

    /// <summary>Revives a downed raider with health (<c>UDefibItem</c>): <c>ReviveWithHealth</c>.</summary>
    Revive,

    /// <summary>
    /// Restores stamina, through the effects it applies: a <c>UDualUseItem</c> whose <c>PrimaryAffectedAttribute</c> is the stamina, or
    /// that names none and has an effect that gives stamina.
    /// </summary>
    Stamina,
}

/// <summary>Where an item's effect plays on its user (<c>EItemUseEffectPositionSource</c>).</summary>
public enum ItemUseEffectPositionSource
{
    /// <summary>At the character.</summary>
    Character = 0,

    /// <summary>At the character's right foot.</summary>
    CharacterRightFoot = 1,

    /// <summary>At the character's left foot.</summary>
    CharacterLeftFoot = 2,

    /// <summary>At the character's right hand.</summary>
    CharacterRightHand = 3,

    /// <summary>At the character's left hand.</summary>
    CharacterLeftHand = 4,

    /// <summary>At the item.</summary>
    Item = 5,
}

/// <summary>Shield repair over time (<c>FArmorOverTimeConfig</c>).</summary>
/// <param name="ArmorPerSecond">Shield restored per second (<c>ArmorPerSecond</c>).</param>
/// <param name="ReceivePeriod">Seconds between two repair steps (<c>ReceivePeriod</c>).</param>
/// <param name="InitialExtraDelay">Seconds before the first step (<c>InitialExtraDelay</c>).</param>
public sealed record ArmorOverTimeConfig(double ArmorPerSecond, double ReceivePeriod, double InitialExtraDelay);

/// <summary>
/// The authored use values of a healing item: its item class default object's members (or the script class defaults
/// where it sets none) and the use flags of its item data asset.
/// </summary>
/// <param name="TechnicalName">Name of the item data asset (<see cref="ItemDefinition.TechnicalName"/>).</param>
/// <param name="ItemClass">Class path of the item, as <see cref="ItemDefinition.ItemClass"/> names it.</param>
/// <param name="Kind">What the item restores.</param>
/// <param name="Amount">
/// Health or shield restored by one use (<c>Healing</c>, <c>ArmorToRepair</c>, <c>ReviveWithHealth</c>), or the stamina its
/// effects give at once.
/// </param>
/// <param name="OverTime">Whether the amount is restored over time (<c>bOverTime</c>, <c>bRepairOverTime</c>), or an effect gives stamina over time too.</param>
/// <param name="Duration">
/// Seconds a health heal over time lasts (<c>Duration</c>; authored on instant heals too, unused there), or the longest effect
/// that gives stamina; 0 for other items.
/// </param>
/// <param name="RepairOverTime">Shield repair over time (<c>RepairOverTimeConfig</c>); null for other items.</param>
/// <param name="HoldDuration">Seconds the use button is held before the use completes (<c>HoldDuration</c>).</param>
/// <param name="UseDistance">Reach of a use on another raider, in centimetres (<c>UseDistance</c>).</param>
/// <param name="Cooldown">Seconds between two uses of an item with infinite uses (<c>Cooldown</c>); 0 when none.</param>
/// <param name="InfiniteUses">Whether a use leaves the item in place (<c>bInfiniteUses</c>).</param>
/// <param name="ConsumedOnUse">Whether a completed use takes one from the stack (<c>bConsumedOnUse</c>); an item with <paramref name="InfiniteUses"/> is never consumed.</param>
/// <param name="StopWhenAtMax">Whether the item cannot be used at full health or shield (<c>bStopWhenAtMax</c>).</param>
/// <param name="BlockUseWhenBeingHealedOverTime">Whether a running heal over time blocks a use (<c>bBlockUseWhenBeingHealedOverTime</c>).</param>
/// <param name="EnablesPrediction">Whether the client predicts the use itself (<c>bEnablesPrediction</c>).</param>
/// <param name="WalkOnPrimaryUse">Whether the raider walks while using it (<c>bWalkOnPrimaryUse</c>).</param>
/// <param name="BlockSprintDuringPrimaryUse">Whether sprinting is blocked while using it (<c>bBlockSprintDuringPrimaryUse</c>).</param>
/// <param name="EffectClass">Class path of the gameplay effect the item applies (<c>Effect</c>), or null when none.</param>
/// <param name="FinishUseEffect">
/// Object path of the effect data asset the user's inventory plays when a use completes (<c>FinishUseEffect</c>), or
/// null when none.
/// </param>
/// <param name="FinishUseEffectSource">Where <paramref name="FinishUseEffect"/> plays (<c>FinishUseEffectSource</c>).</param>
public sealed record HealingItemDefinition(
    string TechnicalName,
    string ItemClass,
    HealingEffectKind Kind,
    double Amount,
    bool OverTime,
    double Duration,
    ArmorOverTimeConfig? RepairOverTime,
    double HoldDuration,
    double UseDistance,
    double Cooldown,
    bool InfiniteUses,
    bool ConsumedOnUse,
    bool StopWhenAtMax,
    bool BlockUseWhenBeingHealedOverTime,
    bool EnablesPrediction,
    bool WalkOnPrimaryUse,
    bool BlockSprintDuringPrimaryUse,
    string? EffectClass,
    string? FinishUseEffect,
    ItemUseEffectPositionSource FinishUseEffectSource)
{
    /// <summary>
    /// The gameplay effects of an item that restores stamina: <see cref="EffectClass"/> and those it applies along with
    /// itself; null for other items.
    /// </summary>
    public IReadOnlyList<GameplayEffectDefinition>? StaminaEffects { get; init; }

    /// <summary>Health the effects of an item that restores stamina give at once; 0 for other items.</summary>
    public double Health { get; init; }

    /// <summary>Damage the effects of an item that restores stamina deal to who it is used on, past their shield; 0 for other items.</summary>
    public double Damage { get; init; }

    /// <summary>
    /// Whether the item cannot be used while a run on fumes keeps the raider's stamina from recharging
    /// (<c>bBlockUseWhileStaminaRegenBlockedByForrestRun</c>).
    /// </summary>
    public bool BlockUseWhileStaminaRechargeBlocked { get; init; }
}
