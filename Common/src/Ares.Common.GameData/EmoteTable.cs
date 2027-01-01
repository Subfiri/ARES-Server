using Ares.Structs.Game.Characters;

namespace Ares.Common.GameData;

/// <summary>
/// The emotes of the game, the default emote lists of the raider character, and the character expression tree, which a
/// player chooses the emotes of a raid in. Lists of emotes hold asset ids of <paramref name="Emotes"/>.
/// </summary>
/// <param name="CharacterClass">Class path of the raider character whose emote component holds the default lists.</param>
/// <param name="Emotes">Every emote data asset with an asset id, ordered by technical name (ordinal).</param>
/// <param name="DefaultEmotes">
/// The emote component's <c>DefaultEmotes</c>, in list order: the emote list a client and the server fall back to when
/// the server never sends the player's own list (<c>Client_SetEmoteActions</c>), which the index of
/// <c>Server_SetEmoteData</c> then points into. A client leaves out sprays (emote type <c>EmoteType.Spray</c>) unless
/// sprays are enabled.
/// </param>
/// <param name="DefaultSelfieEmotes">
/// The emote component's <c>DefaultSelfieEmotes</c>, in list order: the fallback list that the index of
/// <c>Server_SetSelfieEmoteData</c> points into.
/// </param>
/// <param name="Expressions">The items of the character expression tree, ordered by technical name (ordinal).</param>
public sealed record EmoteTable(
    string CharacterClass,
    IReadOnlyList<EmoteDefinition> Emotes,
    IReadOnlyList<long> DefaultEmotes,
    IReadOnlyList<long> DefaultSelfieEmotes,
    IReadOnlyList<ExpressionItem> Expressions);

/// <summary>What an item of the character expression tree is.</summary>
public enum ExpressionItemKind
{
    /// <summary>The root (<c>UCharacterExpressionTreeRootItem</c>), which has the wheel slots.</summary>
    Root,

    /// <summary>A slot for a wheel (<c>UCharacterExpressionWheelSlotDataAsset</c>).</summary>
    WheelSlot,

    /// <summary>A wheel (<c>UCharacterExpressionWheelDataAsset</c>), which has action slots.</summary>
    Wheel,

    /// <summary>A slot for an emote (<c>UCharacterExpressionActionSlotDataAsset</c>).</summary>
    ActionSlot,
}

/// <summary>
/// An item of the character expression tree, in which an inventory holds the emotes of a player's wheels: the root has two
/// wheel slots, each with its wheel, and a wheel has eight action slots, each with an emote or none.
/// </summary>
/// <param name="AssetId">The item's asset id.</param>
/// <param name="TechnicalName">The data asset's name.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Tags">The item's gameplay tags, in stored order.</param>
/// <param name="Children">Asset ids of the slots a root or a wheel has, in order and with repeats, or of the items a slot can hold.</param>
/// <param name="DefaultChild">Asset id of the item a slot holds by default; null when it has none.</param>
public sealed record ExpressionItem(
    long AssetId,
    string TechnicalName,
    ExpressionItemKind Kind,
    IReadOnlyList<string> Tags,
    IReadOnlyList<long> Children,
    long? DefaultChild);

/// <summary>
/// An emote: an emote data asset (<c>UEmoteDataAsset</c>), an inventory item. Members its data asset does not store hold
/// the script's defaults (<see cref="EmoteDefaults"/>).
/// </summary>
/// <param name="AssetId">
/// The emote's asset id, which inventories and the emote list RPCs name it by: its <c>OverrideItemAssetId</c> when
/// <c>bOverrideItemAssetId</c> is set, else its persistence asset's.
/// </param>
/// <param name="TechnicalName">The data asset's name.</param>
/// <param name="ObjectPath">The data asset's object path, which the default lists and <c>Client_AddEmote</c> name it by.</param>
/// <param name="Tags">The item's gameplay tags, in stored order.</param>
/// <param name="EmoteType">The emote's type tag (<c>EmoteType</c>), for example <c>EmoteType.Greet</c>; null when unset.</param>
/// <param name="Animation">The animations the emote plays (<c>AnimationData</c>).</param>
/// <param name="HighestAllowedLocoMode">
/// The fastest locomotion the emote allows (<c>HighestAllowedLocoMode</c>). The replicated animation data takes it from
/// here, not from <paramref name="Animation"/>.
/// </param>
/// <param name="AllowInCrouch">Whether the emote plays while crouching (<c>bAllowInCrouch</c>); also taken into the replicated animation data.</param>
/// <param name="Synced">Whether two players play the emote together (<c>bSyncedEmote</c>); the replicated animation data's <c>bIsSyncedEmote</c>.</param>
/// <param name="BlockShooting">Whether the emote blocks firing while it plays (<c>bBlockShooting</c>).</param>
/// <param name="HasDuration">
/// Whether the emote lasts (<c>bHasDuration</c>); an emote without one ends as soon as it starts, its animation playing on.
/// </param>
/// <param name="Duration">
/// Seconds after which the emote ends by itself (<c>Duration</c>); zero for none, so that only a cancel ends it.
/// </param>
/// <param name="CanBeCanceled">Whether movement, firing and the like cancel the emote (<c>bCanBeCanceled</c>); otherwise it immobilizes the character.</param>
/// <param name="GameplayCue">The gameplay cue the emote executes (<c>GameplayCue</c>); null when none.</param>
/// <param name="EffectClass">Class path of the gameplay effect the emote applies to its character (<c>EmoteEffect</c>); null when none.</param>
/// <param name="DialogueTag">The voice line bucket the emote plays (<c>DialogueTag</c>); null when none.</param>
/// <param name="DialogueDelay">Seconds between the emote's start and its voice line (<c>DialogueDelay</c>).</param>
/// <param name="AlwaysLoud">Whether the voice line is always loud, whatever the player's voice option (<c>bAlwaysLoud</c>).</param>
/// <param name="AlwaysSubtle">Whether the voice line is always subtle (<c>bAlwaysSubtle</c>).</param>
public sealed record EmoteDefinition(
    long AssetId,
    string TechnicalName,
    string ObjectPath,
    IReadOnlyList<string> Tags,
    string? EmoteType,
    EmoteAnimation Animation,
    EmoteLocoMode HighestAllowedLocoMode,
    bool AllowInCrouch,
    bool Synced,
    bool BlockShooting,
    bool HasDuration,
    double Duration,
    bool CanBeCanceled,
    string? GameplayCue,
    string? EffectClass,
    string? DialogueTag,
    double DialogueDelay,
    bool AlwaysLoud,
    bool AlwaysSubtle);

/// <summary>
/// The animations of an emote (<c>FEmoteAnimationData</c>): object paths of its animation sequences, null where unset. At
/// least one sequence is set.
/// </summary>
/// <param name="Enter">The sequence that leads into <paramref name="Loop"/> (<c>Enter</c>).</param>
/// <param name="Loop">The sequence that repeats while the emote lasts (<c>Loop</c>).</param>
/// <param name="AnimSequence">The emote's single sequence (<c>AnimSequence</c>).</param>
/// <param name="AnimTag">The animation tag that selects how the animation graph plays it (<c>AnimTag</c>); null when unset.</param>
/// <param name="Looping">Whether the animation loops (<c>bLooping</c>).</param>
/// <param name="Fullbody">Whether the animation plays on the whole body rather than the upper body (<c>bIsFullbody</c>).</param>
public sealed record EmoteAnimation(string? Enter, string? Loop, string? AnimSequence, string? AnimTag, bool Looping, bool Fullbody);
