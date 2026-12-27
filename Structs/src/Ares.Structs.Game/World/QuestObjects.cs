using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;

namespace Ares.Structs.Game.World;

/// <summary>
/// An object a map places whose use counts for a quest. Some of its interactions may be for players on the quest alone
/// (<see cref="QuestInteraction.Limited"/>).
/// </summary>
/// <param name="Cell">Package of the level it is in.</param>
/// <param name="Actor">Name of its actor.</param>
/// <param name="Interactions">The interactions that count, by component name.</param>
/// <param name="Location">World location of the actor, in centimetres; null when it has no component with a place, and in game data older than it.</param>
/// <param name="State">What a use may switch on in the object; null for one without it.</param>
public sealed record QuestObject(
    string Cell,
    string Actor,
    ImmutableArray<QuestInteraction> Interactions,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Vector3D? Location = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] QuestObjectState? State = null);

/// <summary>A class whose objects count for quests when used, wherever they come from: what a raid spawns, or a raider.</summary>
/// <param name="Class">Path of the Blueprint class.</param>
/// <param name="Interactions">The interactions that count, by component name; without a location.</param>
public sealed record QuestClass(string Class, ImmutableArray<QuestInteraction> Interactions);

/// <summary>An interaction whose use counts for quests.</summary>
/// <param name="Component">Name of its component.</param>
/// <param name="Quests">Asset names of what a use counts as (<c>UInteractQuestDataAsset</c>, see <see cref="QuestTarget"/>), for the quests that ask for it.</param>
/// <param name="Limited">
/// Whether only players on one of the quests may use it. A client offers such an interaction to everyone until the server limits
/// it (<see cref="InteractionAccess.AllowedById"/>); from then on only to a character whose interactor lists it. Everyone may use
/// the others, such as the search of a container.
/// </param>
/// <param name="Location">World location of a limited interaction, in centimetres; null for the others and in game data older than it.</param>
/// <param name="Interaction">How a limited interaction is used; null for the others and in game data older than it.</param>
/// <param name="Item">What a use gives; null when it gives nothing.</param>
public sealed record QuestInteraction(
    string Component,
    ImmutableArray<string> Quests,
    bool Limited = true,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Vector3D? Location = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BunkerInteraction? Interaction = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] QuestItemSpawn? Item = null);

/// <summary>The item the use of a quest object gives (<c>UInteractQuestItemSpawnComponent</c>).</summary>
/// <param name="Item">The item's technical name.</param>
/// <param name="Amount">How many of it.</param>
public sealed record QuestItemSpawn(string Item, int Amount);

/// <summary>
/// The component of a quest object that is on or off for every player (<c>USimpleReplicatedStateComponent</c>), such as a recording
/// that a use plays.
/// </summary>
/// <param name="Component">Name of the component.</param>
/// <param name="RunSeconds">Seconds it stays on; null when it stays on until something switches it off.</param>
/// <param name="StartsActive">Whether it is on when the raid starts.</param>
/// <param name="StartDelaySeconds">Seconds between being switched on and running.</param>
public sealed record QuestObjectState(string Component, double? RunSeconds, bool StartsActive, double StartDelaySeconds);

/// <summary>The component that ties a placed object's interactions to quests (<c>UInteractQuestComponent</c>), and its assets.</summary>
public static class InteractQuestMembers
{
    /// <summary>Script path of the component's class.</summary>
    public const string ClassPath = "/Script/Angelscript.InteractQuestComponent";

    /// <summary>Script path of the same component on raiders (<c>UInteractQuestComponentNonReplicating</c>).</summary>
    public const string NonReplicatingClassPath = "/Script/Angelscript.InteractQuestComponentNonReplicating";

    /// <summary>
    /// Script path of the class derived from it whose use also gives an item (<c>UInteractQuestItemSpawnComponent</c>):
    /// <see cref="SpawnedItem"/>, <see cref="SpawnedAmount"/> of it.
    /// </summary>
    public const string ItemSpawnClassPath = "/Script/Angelscript.InteractQuestItemSpawnComponent";

    /// <summary><c>UInteractQuestItemSpawnComponent.ItemToSpawn</c>: the item's data asset.</summary>
    public const string SpawnedItem = "ItemToSpawn";

    /// <summary><c>UInteractQuestItemSpawnComponent.AmountToSpawn</c>; <see cref="DefaultSpawnedAmount"/> when not stored.</summary>
    public const string SpawnedAmount = "AmountToSpawn";

    /// <summary>The class default of <see cref="SpawnedAmount"/>.</summary>
    public const int DefaultSpawnedAmount = 1;

    /// <summary>
    /// The function the event graphs of some quest objects call to give an item instead; its first argument is the item's data
    /// asset and its fourth the amount.
    /// </summary>
    public const string SpawnPickup = "SpawnPickup";

    /// <summary>Script path of the component that is on or off for every player (<c>USimpleReplicatedStateComponent</c>).</summary>
    public const string StateClassPath = "/Script/Angelscript.SimpleReplicatedStateComponent";

    /// <summary><c>USimpleReplicatedStateComponent.RunDuration</c>: seconds; not stored or negative when nothing ends it.</summary>
    public const string RunDuration = "RunDuration";

    /// <summary><c>USimpleReplicatedStateComponent.bShouldStartActive</c>; false when not stored.</summary>
    public const string StartsActive = "bShouldStartActive";

    /// <summary><c>USimpleReplicatedStateComponent.StartDelay</c>: seconds; 0 when not stored.</summary>
    public const string StartDelay = "StartDelay";

    /// <summary><c>UQuestComponentBase.Quests</c>: the assets a use counts as.</summary>
    public const string Quests = "Quests";

    /// <summary><c>UInteractQuestComponent.TargetInteractions</c>: the interactions it is about, each a struct with a <see cref="Selector"/>.</summary>
    public const string TargetInteractions = "TargetInteractions";

    /// <summary>The component selection in <see cref="TargetInteractions"/>, which names a component by <see cref="HuskClasses.SelectedComponent"/>.</summary>
    public const string Selector = "Selector";

    /// <summary>
    /// <c>UInteractQuestDataAsset.bLimitInteractionToQuestHavers</c>: whether only players on the quest may use the
    /// interactions. False when an asset does not store it: a use then only counts for the quest, as a search of a container does.
    /// </summary>
    public const string LimitsToQuestHavers = "bLimitInteractionToQuestHavers";

    /// <summary>The interaction of an object whose component stores no <see cref="TargetInteractions"/>: its class sets this one.</summary>
    public const string DefaultInteraction = "InteractionComponent";

    /// <summary>Script name of the component's events, which some placed objects store listeners of.</summary>
    public const string EventName = "FInteractQuestEventSignature";

    /// <summary>How those listeners are stored.</summary>
    public static StructSchema Event { get; } = StructSchema.NativeStruct(EventName[1..], NativeLayout.MulticastDelegate);
}
