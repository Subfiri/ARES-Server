namespace Ares.Structs.Game.Characters;

/// <summary>
/// What the raider character class defines about being downed and dying: its health component's downed settings, the
/// downed effects it applies, and what becomes of its items when it dies or extracts. The downed health a raider goes down with is
/// <see cref="PlayerHealthDefinition.MaxDbnoHealth"/>; values the class does not store are in
/// <see cref="PlayerDownedDefaults"/>.
/// </summary>
/// <param name="CharacterClass">Class path of the raider character.</param>
/// <param name="TimeToReviveFromDbno">
/// Seconds a revive of a downed raider takes before the reviver's speed multiplier (<c>TimeToReviveFromDBNO</c>): the
/// revive interaction's hold time is this divided by the reviver's <c>RevivingSpeedMultiplier</c>.
/// </param>
/// <param name="CanReviveFromDead">Whether a dead raider can be revived (<c>bCanReviveFromDead</c>).</param>
/// <param name="BleedEffect">
/// The effect that drains a downed raider's downed health while they are down (<c>DBNOBleedEffect</c>).
/// </param>
/// <param name="MovementBleedEffect">
/// The extra drain while a downed raider crawls (<c>MovementIncreasedDBNOBleedEffect</c>), applied while they move and
/// removed when they stop.
/// </param>
/// <param name="StatusEffect">The effect a downed raider has while down (<c>DBNOStatus</c>): the abilities it blocks.</param>
/// <param name="BleedBlockEffect">An effect that pauses the bleed while active (<c>BleedBlockEffect</c>).</param>
/// <param name="DeathBrokenItemTransforms">
/// What a dying raider's broken items (durability 0 or less) become (<c>BrokenItemTransforms</c> of the inventory's
/// <c>DeathItemTransmutationTableDataAsset</c>): the first entry that matches an item applies.
/// </param>
/// <param name="DeathDirectItemTransforms">
/// What a dying raider's items become whatever their durability (<c>DirectItemTransforms</c>), tried after the broken
/// item transforms.
/// </param>
/// <param name="ExtractionBrokenItemTransforms">
/// What an extracting raider's broken items become (<c>BrokenItemTransforms</c> of the inventory's
/// <c>PostSessionItemTransformTableDataAsset</c>), chosen like those of a death.
/// </param>
/// <param name="ExtractionDirectItemTransforms">
/// What an extracting raider's items become whatever their durability (<c>DirectItemTransforms</c>): items that are only good
/// for the raid they come from, such as security codes.
/// </param>
/// <param name="ItemsDestroyedWithOwner">
/// Technical names of the items destroyed rather than dropped when their owner dies (<c>bDestroyWhenOwnerDead</c>),
/// ordered by name (ordinal).
/// </param>
public sealed record PlayerDownedDefinition(
    string CharacterClass,
    double TimeToReviveFromDbno,
    bool CanReviveFromDead,
    GameplayEffectDefinition BleedEffect,
    GameplayEffectDefinition MovementBleedEffect,
    GameplayEffectDefinition StatusEffect,
    GameplayEffectDefinition BleedBlockEffect,
    IReadOnlyList<ItemTransform> DeathBrokenItemTransforms,
    IReadOnlyList<ItemTransform> DeathDirectItemTransforms,
    IReadOnlyList<ItemTransform> ExtractionBrokenItemTransforms,
    IReadOnlyList<ItemTransform> ExtractionDirectItemTransforms,
    IReadOnlyList<string> ItemsDestroyedWithOwner);

/// <summary>
/// An item transform of an item transmutation table (<c>FItemTransformData</c>): an item that has any of
/// <see cref="TargetItemTags"/> among its item type tags becomes its amount times <see cref="OutputAmount"/> of
/// <see cref="OutputItem"/>, in stacks of at most the output item's largest stack.
/// </summary>
/// <param name="TargetItemTags">Item type tags (<c>Inventory.ItemType.*</c>) that select an item.</param>
/// <param name="OutputItem">Technical name of the resulting item.</param>
/// <param name="OutputAmount">Resulting items per transformed item.</param>
public sealed record ItemTransform(IReadOnlyList<string> TargetItemTags, string OutputItem, int OutputAmount);

/// <summary>
/// The class defaults of the downed and death members of the raider character scripts (<c>UHealthComponent</c>,
/// <c>APioneerPlayerCharacter</c>, <c>UItemBase</c>, <c>FItemTransformData</c>) that the character takes where its
/// cooked objects set none, and the script values no cooked object can set.
/// </summary>
public static class PlayerDownedDefaults
{
    /// <summary><c>UHealthComponent.TimeToReviveFromDBNO</c>, in seconds.</summary>
    public const double TimeToReviveFromDbno = 4;

    /// <summary><c>APioneerPlayerCharacter.bCanReviveFromDead</c>.</summary>
    public const bool CanReviveFromDead = true;

    /// <summary><c>UItemBase.bDestroyWhenOwnerDead</c>.</summary>
    public const bool DestroyWhenOwnerDead = false;

    /// <summary>
    /// Script classes whose items are destroyed when their owner dies unless their class default says otherwise: the empty
    /// hand, the integrated defibrillator and the integrated shield recharger.
    /// </summary>
    public static IReadOnlyList<string> DestroyedWithOwnerScriptClasses { get; } = ["UUnarmedItem", "UIntegratedDefibItem", "UIntegratedShieldRepairItem"];

    /// <summary><c>FItemTransformData.OutputAmount</c>.</summary>
    public const int TransformOutputAmount = 1;

    /// <summary>
    /// Health a raider is revived with (<c>APioneerPlayerCharacter.ReviveWithHealth</c>); a defibrillator revives with its
    /// own amount.
    /// </summary>
    public const double ReviveWithHealth = 20;

    /// <summary>Seconds a revived raider gets up for, in which they neither move, jump, fire nor aim.</summary>
    public const double GettingUpSeconds = 1.5;

    /// <summary>Share of the downed health maximum a raider goes down with (<c>UHealthComponent.StartingDBNOHealthPercentage</c>).</summary>
    public const double StartingDbnoHealthFraction = 1;

    /// <summary>Seconds a raider cannot move after going down (<c>UHealthComponent.TimeImmobilizedAfterDBNO</c>).</summary>
    public const double TimeImmobilizedAfterDbno = 1.5;

    /// <summary>
    /// Seconds a hit's attacker has to decide between reviving and knocking out a downed raider
    /// (<c>APioneerPlayerCharacter.ReviveOrKnockoutDecisionTimeout</c>).
    /// </summary>
    public const double ReviveOrKnockoutDecisionTimeout = 3;

    /// <summary>Seconds the knockout interaction on a downed raider is held (<c>APioneerPlayerCharacter</c> knockout interaction).</summary>
    public const double KnockoutHoldDuration = 3.5;

    /// <summary>Seconds a dead raider's revive takes before the reviver's speed multiplier (<c>UHealthComponent.TimeToReviveFromDead</c>).</summary>
    public const double TimeToReviveFromDead = 15;

    /// <summary>Health a raider revived from dead has (<c>UHealthComponent.RestoreHealthOnReviveFromDead</c>).</summary>
    public const double RestoreHealthOnReviveFromDead = 20;
}
