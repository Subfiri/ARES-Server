using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>The character's knockout, revive and loot interaction components (<see cref="DownedProtocol"/>).</summary>
/// <param name="Knockout">The knockout interaction's network id.</param>
/// <param name="Revive">The revive interaction's network id.</param>
/// <param name="Loot">The loot interaction's network id.</param>
public readonly record struct DownedInteractions(ulong Knockout, ulong Revive, ulong Loot);

/// <summary>
/// An effect a character applies to itself, as its active effects list holds it: its exported class default, how long it
/// lasts and how often it executes.
/// </summary>
/// <param name="Definition">The effect's exported class default.</param>
/// <param name="Duration">Seconds it lasts; <see cref="ActiveGameplayEffects.InfiniteDuration"/> until removed.</param>
/// <param name="Period">Seconds between its executions; 0 for none.</param>
public readonly record struct SelfEffect(ulong Definition, float Duration, float Period)
{
    /// <summary>The magnitudes of the effect's modifiers the client is told (<see cref="ActiveEffect.ModifierMagnitudes"/>); none by default.</summary>
    public IReadOnlyList<float> ModifierMagnitudes { get; init; } = [];
}

/// <summary>
/// A character going down, being revived and dying as clients see it: its life state on the character and the player
/// state, its downed effects, its knockout, revive and loot interactions, its interactor, its crouched capsule and, for
/// other clients, its tag counts and health attributes.
/// </summary>
public sealed partial class WorldState
{
    private readonly Dictionary<ulong, DownedInteractions> _downedInteractions = [];

    /// <summary>The character's life state on the character (<c>PlayerStatusVar</c>).</summary>
    /// <param name="status">The life state.</param>
    /// <returns>The character's content.</returns>
    public ActorContentBlock PawnStatusContent(PlayerStateStatus status) =>
        Replication.Encode(PawnClass, new Dictionary<string, object?> { [PropertyNames.PlayerStatusVar] = (ulong)status }, Objects([]));

    /// <summary>
    /// The player's life state on their player state (<c>PlayerStatus</c>) and, when given, whether their round is over
    /// (<c>bFinishedRound</c>, which a dead player's death exit sets with <see cref="PlayerStateStatus.Defeated"/>).
    /// </summary>
    /// <param name="status">The life state.</param>
    /// <param name="finishedRound">Whether the round is over; null leaves it unsent.</param>
    /// <returns>The player state's content.</returns>
    public ActorContentBlock PlayerStateStatusContent(PlayerStateStatus status, bool? finishedRound = null)
    {
        Dictionary<string, object?> values = new() { [PropertyNames.PlayerStatus] = (ulong)status };
        if (finishedRound is { } finished)
        {
            values[PropertyNames.FinishedRound] = finished;
        }

        return Replication.Encode(PlayerClasses.PlayerState.Class, values, Objects([]));
    }

    /// <summary>Whether the character lies on its crouched capsule (<c>bIsCrouched</c>), as a downed character does.</summary>
    /// <param name="crouched">Whether it does.</param>
    /// <returns>The character's content.</returns>
    public ActorContentBlock CrouchedContent(bool crouched) =>
        Replication.Encode(PawnClass, new Dictionary<string, object?> { [PropertyNames.IsCrouched] = crouched }, Objects([]));

    /// <summary>Whether the character's interactor may start interactions (<c>bInteractionsEnabled</c>).</summary>
    /// <param name="player">The player.</param>
    /// <param name="enabled">Whether it may.</param>
    /// <returns>The interactor's content.</returns>
    public StableSubobjectContent InteractionsEnabledContent(WorldPlayer player, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new StableSubobjectContent(player.Interactor, Replication.Encode(ClassPaths.InteractorComponent,
            new Dictionary<string, object?> { [PropertyNames.InteractionsEnabled] = enabled }, Objects([])));
    }

    /// <summary>The network ids of the character's knockout, revive and loot interactions, given on first use.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The ids.</returns>
    public DownedInteractions DownedInteractionsOf(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        lock (_lock)
        {
            if (_downedInteractions.TryGetValue(player.Pawn, out DownedInteractions interactions))
            {
                return interactions;
            }

            interactions = new DownedInteractions(Next(), Next(), Next());
            _downedInteractions[player.Pawn] = interactions;
            return interactions;
        }
    }

    /// <summary>
    /// Names the character's knockout, revive and loot interactions. The knockout's own class is not in the replication
    /// schemas: it goes without a checksum, which the client does not check then.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns>The exports and their roots.</returns>
    public (ObjectExports Exports, ulong[] Roots) DownedInteractionExports(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        DownedInteractions interactions = DownedInteractionsOf(player);
        return (new ObjectExports([
            new DynamicActorExport(player.Pawn),
            new StableSubobjectExport(interactions.Knockout, player.Pawn, DownedProtocol.KnockoutInteraction, 0),
            new StableSubobjectExport(interactions.Revive, player.Pawn, DownedProtocol.ReviveInteraction, Replication.Catalog.Class(DownedProtocol.InteractionClass).Checksum),
            new StableSubobjectExport(interactions.Loot, player.Pawn, DownedProtocol.LootInteraction, Replication.Catalog.Class(DownedProtocol.LootInteractionClass).Checksum),
        ]), [interactions.Knockout, interactions.Revive, interactions.Loot]);
    }

    /// <summary>The state of one of the character's knockout, revive or loot interactions and, when given, its hold time.</summary>
    /// <param name="interaction">The interaction's network id (<see cref="DownedInteractionsOf"/>).</param>
    /// <param name="loot">Whether it is the loot interaction, which has its own class.</param>
    /// <param name="state">The state.</param>
    /// <param name="holdSeconds">The hold time (<c>HoldDuration</c>); null leaves it unsent.</param>
    /// <returns>The interaction's content.</returns>
    public StableSubobjectContent DownedInteractionContent(ulong interaction, bool loot, CurrentInteractionState state, double? holdSeconds = null)
    {
        Dictionary<string, object?> values = new() { [PropertyNames.CurrentInteractionState] = (ulong)state };
        if (holdSeconds is { } hold)
        {
            values[PropertyNames.HoldDuration] = (float)hold;
        }

        return new StableSubobjectContent(interaction,
            Replication.Encode(loot ? DownedProtocol.LootInteractionClass : DownedProtocol.InteractionClass, values, Objects([])));
    }

    /// <summary>
    /// Adds effects the character applies to itself to its active effects, in one change: each at the default level, with
    /// the character as its instigator and causer, starting now.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="effects">The effects.</param>
    /// <param name="startedAt">World time the effects start at, in seconds.</param>
    /// <param name="keys">The client's active effect keys before the change.</param>
    /// <returns>The content, the keys after it and the effects' replication ids in order.</returns>
    public (StableSubobjectContent Content, ActiveEffectKeys Keys, int[] Ids) SelfEffectsAdded(WorldPlayer player, IReadOnlyList<SelfEffect> effects,
        double startedAt, ActiveEffectKeys keys)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(effects);
        int[] ids = [.. effects.Select((_, index) => keys.LastId + 1 + index)];
        ActiveEffectKeys after = keys.Next with { LastId = keys.LastId + effects.Count };
        ActiveEffect[] added = [.. effects.Select((effect, index) => new ActiveEffect(ids[index], effect.Definition, effect.Duration, (float)startedAt)
        {
            Period = effect.Period,
            Instigator = player.Pawn,
            EffectCauser = player.Pawn,
            Level = ActiveGameplayEffects.DefaultLevel,
            ModifierMagnitudes = effect.ModifierMagnitudes,
            SendsEmptyArrays = false,
        })];
        return (new StableSubobjectContent(player.AbilitySystem, Field(CharacterDefaults.AbilitySystem.Class, PropertyNames.ActiveGameplayEffects,
            writer => ActiveGameplayEffects.WriteAdded(writer, after.Key, keys.BaseKey, added))), after, ids);
    }

    /// <summary>Removes effects from the character's active effects, in one change.</summary>
    /// <param name="player">The player.</param>
    /// <param name="replicationIds">The effects' replication ids.</param>
    /// <param name="keys">The client's active effect keys before the change.</param>
    /// <returns>The content and the keys after it.</returns>
    public (StableSubobjectContent Content, ActiveEffectKeys Keys) EffectsRemoved(WorldPlayer player, IReadOnlyList<int> replicationIds, ActiveEffectKeys keys)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(replicationIds);
        ActiveEffectKeys after = keys.Next;
        return (new StableSubobjectContent(player.AbilitySystem, Field(CharacterDefaults.AbilitySystem.Class, PropertyNames.ActiveGameplayEffects,
            writer => ActiveGameplayEffects.WriteRemoved(writer, after.Key, keys.BaseKey, replicationIds))), after);
    }

    /// <summary>A change of the character's tag counts as other clients see them: tags it loses and tags it gains.</summary>
    /// <param name="player">The character's player.</param>
    /// <param name="removed">The tags it loses.</param>
    /// <param name="added">The tags it gains.</param>
    /// <returns>The ability system's content.</returns>
    public StableSubobjectContent TagCountChange(WorldPlayer player, IReadOnlyList<NetGameplayTag> removed, IReadOnlyList<NetGameplayTag> added)
    {
        ArgumentNullException.ThrowIfNull(player);
        GameplayTagCountDelta change = new(removed, added);
        return new StableSubobjectContent(player.AbilitySystem, Field(CharacterDefaults.AbilitySystem.Class, PropertyNames.GameplayTagCountContainer, change.Write));
    }

    /// <summary>
    /// Creates the character attribute set on another client's copy of the character when it shows up, with the health,
    /// weight and stamina values (which every client gets).
    /// </summary>
    /// <param name="player">The observed player.</param>
    /// <param name="health">The health values.</param>
    /// <param name="weight">The carried weight and carrying limit; null leaves them at their defaults.</param>
    /// <param name="stamina">The stamina values.</param>
    /// <returns>The construction block.</returns>
    public DynamicSubobjectContent ObservedAttributeSetCreation(WorldPlayer player, HealthAttributes health, WeightAttributes? weight, StaminaAttributes stamina)
    {
        ArgumentNullException.ThrowIfNull(player);
        Dictionary<string, object?> values = [];
        SetHealth(values, health);
        if (weight is { } carried)
        {
            SetCreatedWeight(values, carried);
        }

        SetCreatedStamina(values, stamina);
        return new DynamicSubobjectContent(player.AttributeSets[CharacterAttributeSetIndex], _imports.Classes[ClassPaths.PioneerCharacterAttributeSet],
            Replication.Encode(ClassPaths.PioneerCharacterAttributeSet, values, Objects([])), null);
    }

    /// <summary>
    /// The character attribute set's change on another client's copy of the character: the health and weight values that
    /// changed, and the speed its load, an electric shock or an ARC's hold leaves it.
    /// </summary>
    /// <param name="player">The observed player.</param>
    /// <param name="health">The health values.</param>
    /// <param name="before">The health values the client has.</param>
    /// <param name="weight">The carried weight and carrying limit, with the ones the client has, if any; null leaves them unsent.</param>
    /// <param name="maxSpeed">The speed attribute's current value; null leaves it unsent.</param>
    /// <returns>The attribute set's content.</returns>
    public StableSubobjectContent ObservedAttributesContent(WorldPlayer player, HealthAttributes health, HealthAttributes before,
        (WeightAttributes Now, WeightAttributes? Before)? weight = null, float? maxSpeed = null)
    {
        ArgumentNullException.ThrowIfNull(player);
        Dictionary<string, object?> values = [];
        SetHealth(values, health, before);
        if (weight is { } carried)
        {
            SetWeight(values, carried.Now, carried.Before);
        }

        if (maxSpeed is { } speed)
        {
            SetMaxSpeed(values, speed);
        }

        return new StableSubobjectContent(player.AttributeSets[CharacterAttributeSetIndex], Replication.Encode(ClassPaths.PioneerCharacterAttributeSet, values, Objects([])));
    }

    // The carried weight and the carrying limit, or the one that differs from what the client has.
    private static void SetWeight(Dictionary<string, object?> values, WeightAttributes weight, WeightAttributes? before)
    {
        if (before is not { } limit || !limit.MaxWeight.Equals(weight.MaxWeight) || !limit.BaseMaxWeight.Equals(weight.BaseMaxWeight))
        {
            SetAttribute(values, PropertyNames.MaxWeight, weight.BaseMaxWeight, weight.MaxWeight);
        }

        if (before is not { } had || !had.Weight.Equals(weight.Weight))
        {
            SetAttribute(values, PropertyNames.Weight, weight.Weight);
        }
    }

    private static int CharacterAttributeSetIndex => CharacterDefaults.AttributeSets.Select(set => set.Class).ToList().IndexOf(ClassPaths.PioneerCharacterAttributeSet);
}
