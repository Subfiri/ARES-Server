using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Movement;

namespace Ares.Structs.Game.Loot;

/// <summary>
/// Loot container Blueprints: every container class is a Blueprint below <see cref="BaseBlueprint"/>, whose parent is
/// the script class <see cref="ScriptActor"/>. The script class creates the components (<see cref="RootComponent"/>,
/// the search interaction, the item container, the quest component, the socket mesh); each Blueprint of the chain stores
/// its component templates as differences from its parent's, as subobjects of its class default object.
/// </summary>
public static class LootContainerBlueprintMembers
{
    /// <summary>Package of the Blueprint every container class derives from.</summary>
    public const string BaseBlueprint = "/Game/Pioneer/Items/LootSpawners/SalvageContainers/BP_SalvageContainer";

    /// <summary>Script class the base Blueprint derives from.</summary>
    public const string ScriptActor = "ASalvageContainerSingle";

    /// <summary>
    /// Name prefixes of container Blueprint packages. The card reader is the printer of the Locked Gate's security codes; the
    /// containers of the onboarding raid have names of their own.
    /// </summary>
    public static IReadOnlyList<string> BlueprintPrefixes { get; } =
    [
        "BP_SalvageContainer_", "BP_SocketContainer_", "BP_CardReader",
        "BP_DownedRaider_Onboarding", "BP_MedicalBag_Onboarding", "BP_RaiderBackpack_Onboarding", "BP_Shrub_Onboarding", "BP_TutorialContainer_Onboarding",
    ];

    /// <summary>Prefix of the name of a Blueprint's event graph function, before the Blueprint's own name.</summary>
    public const string EventGraphPrefix = "ExecuteUbergraph_";

    /// <summary>
    /// The function a container's event graph calls to draw new contents. The few Blueprints that do so give the container
    /// back after a wait (<see cref="Delay"/>).
    /// </summary>
    public const string SpawnLoot = "SpawnDynamicLoot_Server";

    /// <summary>Name of the engine function that makes an event graph wait; its second argument is the seconds.</summary>
    public const string Delay = "Delay";

    /// <summary><c>ASalvageContainerSingle.bInstantLoot</c>: whether the container disappears once a raider has collected it, as plants do.</summary>
    public const string InstantLoot = "bInstantLoot";

    /// <summary><c>ALootContainer.bPlayersCanDepositItems</c>.</summary>
    public const string PlayersCanDepositItems = "bPlayersCanDepositItems";

    /// <summary>Script name of the native component selection struct, <see cref="ComponentSelection"/>.</summary>
    public const string ComponentSelectionStruct = "FEmbarkComponentSelection";

    /// <summary>
    /// <c>FEmbarkComponentSelection</c>, a native struct naming a component of the actor (the interaction's loot and prompt
    /// proxy selectors, the lid animation's tracks): a property block of two names and an object reference.
    /// </summary>
    public static StructSchema ComponentSelection { get; } = new("EmbarkComponentSelection",
    [
        new PropertyField("Unknown0", PropertyType.Name),
        new PropertyField("Unknown1", PropertyType.Name),
        new PropertyField("Unknown2", PropertyType.Object),
    ]);

    /// <summary>Name of the lid animation component (a <see cref="AnimationScriptClass"/>).</summary>
    public const string AnimationComponent = "SimpleAnimationSequenceComponent";

    /// <summary>Script class of the lid animation component.</summary>
    public const string AnimationScriptClass = "USimpleAnimationSequenceComponent";

    /// <summary>Class path of the lid animation component.</summary>
    public const string AnimationClassPath = "/Script/Angelscript.SimpleAnimationSequenceComponent";

    /// <summary><c>USimpleAnimationSequenceComponent.AnimationTracks</c>: the animated parts.</summary>
    public const string AnimationTracks = "AnimationTracks";

    /// <summary><c>FSimpleAnimationSequenceTrack.CurveTranslateRotate</c>: the curve asset a track plays.</summary>
    public const string TrackCurve = "CurveTranslateRotate";

    /// <summary><c>ALootContainerSingle.bUseLidAnimDurationForOpenDelay</c>: whether the lid animation sets the open delay.</summary>
    public const string UseLidAnimationForOpenDelay = "bUseLidAnimDurationForOpenDelay";

    /// <summary><c>ALootContainerSingle.MinOpenDelay</c>: the shortest open delay the lid animation sets.</summary>
    public const string MinOpenDelay = "MinOpenDelay";

    /// <summary><c>ULootInteractionComponent.bDisableHoldAfterFirstOpen</c>: whether an opened container opens again without a hold.</summary>
    public const string DisableHoldAfterFirstOpen = "bDisableHoldAfterFirstOpen";

    /// <summary><c>ULootInteractionComponent.LootAcquisitionMethod</c>: how a raider gets the contents (<see cref="Loot.LootAcquisitionMethod"/>).</summary>
    public const string AcquisitionMethod = "LootAcquisitionMethod";

    /// <summary><c>ULootInteractionComponent.DispenserLocations</c>: the places the contents of a <see cref="Loot.LootAcquisitionMethod.Dispenser"/> fall from.</summary>
    public const string DispenserLocations = "DispenserLocations";

    /// <summary><c>ULootInteractionComponent.WaitDelayOnFirstOpen</c>: the wait before a first search opens the contents.</summary>
    public const string WaitDelayOnFirstOpen = "WaitDelayOnFirstOpen";

    /// <summary>Name of the search interaction component.</summary>
    public const string InteractionComponent = "LootInteractionComponent";

    /// <summary>Name of the item container component.</summary>
    public const string ItemContainerComponent = "ItemContainerComponent";

    /// <summary>Name of the quest component of the search.</summary>
    public const string QuestComponent = "SearchInteractQuestComponent";

    /// <summary>Name of the root component, a static mesh component.</summary>
    public const string RootComponent = "Mesh";

    /// <summary>Name of the static mesh component a socketed container shows.</summary>
    public const string SocketMeshComponent = "SocketLootContainerMesh";

    /// <summary>Script class of <see cref="InteractionComponent"/>.</summary>
    public const string InteractionScriptClass = "ULootInteractionComponent";

    /// <summary>Script class of <see cref="QuestComponent"/>.</summary>
    public const string QuestScriptClass = "UInteractQuestComponent";

    /// <summary><c>UQuestComponentBase.Quests</c>: the interactions (<c>UInteractQuestDataAsset</c>) a search counts as.</summary>
    public const string Quests = "Quests";

    /// <summary>Script path of <see cref="InteractionScriptClass"/>.</summary>
    public const string InteractionClassPath = "/Script/Angelscript.LootInteractionComponent";

    /// <summary>Script path of <see cref="ItemContainerComponentMembers.ScriptClass"/>.</summary>
    public const string ItemContainerClassPath = "/Script/Angelscript.ItemContainerComponent";

    /// <summary>Script path of <see cref="QuestScriptClass"/>.</summary>
    public const string QuestClassPath = "/Script/Angelscript.InteractQuestComponent";

    /// <summary>Bytes closing a script component template's block after its properties.</summary>
    public const int ScriptComponentTrailer = 8;

    /// <summary>Interaction member: the interaction type (<see cref="InteractionTypeEnum"/>).</summary>
    public const string InteractionType = "InteractionType";

    /// <summary>Interaction member: hold time of a first search, in seconds (float).</summary>
    public const string HoldDuration = "HoldDuration";

    /// <summary>Interaction member: whether a first search draws the raider tool.</summary>
    public const string EquipRaiderTool = "bEquipRaiderToolDuringInitialization";

    /// <summary>Interaction member: the character skill a raider needs to use the container (a skill data asset).</summary>
    public const string RequiredSkill = "RequiredSkill";

    /// <summary>Interaction member: the items a breach draws from (a <see cref="BreachItemListMembers.ClassPath"/>).</summary>
    public const string BreachItems = "BreachItemSelectionDataAsset";

    /// <summary>Interaction member: time to line up with the container before the hold, in seconds (float).</summary>
    public const string AlignmentTime = "AlignmentTime";

    /// <summary>Interaction member: whether the character cannot move while interacting.</summary>
    public const string ForceImmobilize = "bForceImmobilizeDuringInteraction";

    /// <summary>Interaction member: the prompt distance preset (<see cref="PromptDistancePresetEnum"/>).</summary>
    public const string PromptDistancePreset = "PromptDistancePreset";

    /// <summary>Interaction member: the animation set of the search.</summary>
    public const string AnimationContainer = "AnimationContainer";

    /// <summary>Enum of <see cref="InteractionType"/>.</summary>
    public const string InteractionTypeEnum = "EStandardInteractionType";

    /// <summary>The <see cref="InteractionTypeEnum"/> entry that keeps the character still like a hold.</summary>
    public const string ContinuousInteraction = "Continuous";

    /// <summary>Enum of <see cref="PromptDistancePreset"/>.</summary>
    public const string PromptDistancePresetEnum = "EInteractionPromptDistancePreset";

    /// <summary>
    /// The preset whose distance config is <see cref="StandardPreset"/>, or <see cref="StationaryPreset"/> while the
    /// character is immobilized (forced, a hold, or a continuous interaction).
    /// </summary>
    public const string StandardPreset = "Standard";

    /// <summary>
    /// The preset whose distances are the interaction's own (<see cref="CustomPromptDistances"/>), whether the character
    /// is immobilized or not.
    /// </summary>
    public const string CustomPreset = "Custom";

    /// <summary>Interaction member: the distances of <see cref="CustomPreset"/>; those of the standard preset where they are not set.</summary>
    public const string CustomPromptDistances = "CustomPromptDistanceConfig";

    /// <summary>Member of <see cref="CustomPromptDistances"/>: the distance the prompt can be used from.</summary>
    public const string PromptDistance = "PromptDistance";

    /// <summary>The distance config of the standard preset while the character is immobilized.</summary>
    public const string StationaryPreset = "StandardStationary";

    /// <summary>
    /// Step of a search location as the interactor reports it: each coordinate floored to a multiple of the interactor
    /// field step, <see cref="PawnBlackboard.InteractionTimeRange"/> over 2^23.
    /// </summary>
    public const double SearchLocationStep = PawnBlackboard.InteractionTimeRange / (1 << 23);
}
