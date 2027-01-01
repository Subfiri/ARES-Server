using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.Replication;

/// <summary>Network role of an actor (<c>ENetRole</c>).</summary>
public enum NetRole : byte
{
    None = 0,
    SimulatedProxy = 1,
    AutonomousProxy = 2,
    Authority = 3,
}

/// <summary>Raid game phase (<c>EGamePhase</c>).</summary>
public enum GamePhase : byte
{
    /// <summary>The raid's first phase, when players arrive.</summary>
    PreGame = 0,

    EarlyGame = 1,
    MidGame = 2,
    LateGame = 3,

    /// <summary>The raid has not been initialized yet.</summary>
    NotInitialized = 4,
}

/// <summary>Match states of the engine's game state (<c>MatchState</c> names).</summary>
public static class MatchStates
{
    /// <summary>The match is being played.</summary>
    public const string InProgress = "InProgress";
}

/// <summary>Character movement mode (<c>EMovementMode</c>).</summary>
public enum MovementMode : byte
{
    None = 0,
    Walking = 1,
    NavWalking = 2,
    Falling = 3,
    Swimming = 4,
    Flying = 5,
    Custom = 6,
}

/// <summary>How a camera blends to a new view target (<c>EViewTargetBlendFunction</c>).</summary>
public enum ViewTargetBlendFunction : byte
{
    Linear = 0,
    Cubic = 1,
    EaseIn = 2,
    EaseOut = 3,
    PreBlended = 4,
}

/// <summary>What a reward based on a round's experience is given for (<c>EXPBasedRewardSource</c>).</summary>
public enum ExperienceRewardSource : byte
{
    /// <summary>Extra experience for extracting.</summary>
    ExtractionBoost = 0,

    /// <summary>Extra experience from an expedition.</summary>
    ExpeditionBoost = 1,

    /// <summary>Points for a live event.</summary>
    LiveEventPoints = 2,

    /// <summary>Extra experience for playing in a Korean PC cafe.</summary>
    KoreaPcCafeBoost = 3,
}

/// <summary>Replicated enums whose wire width is not given by the replication schema alone.</summary>
public static class KnownEnums
{
    /// <summary>Network roles; the engine's maximum is <c>ROLE_MAX</c> (4).</summary>
    public static EnumDefinition NetRole { get; } =
        new(EnumPaths.ENetRole, 4, ["ROLE_None", "ROLE_SimulatedProxy", "ROLE_AutonomousProxy", "ROLE_Authority"]);

    /// <summary>
    /// Game phases. The script enum's largest value is NOT_INITIALIZED (4); it and an appended
    /// native maximum (5) both need three bits.
    /// </summary>
    public static EnumDefinition GamePhase { get; } =
        new(EnumPaths.EGamePhase, 4, ["PreGame", "EarlyGame", "MidGame", "LateGame", "NOT_INITIALIZED"]);

    /// <summary>View target blend functions; the engine's maximum is <c>VTBlend_MAX</c> (5).</summary>
    public static EnumDefinition ViewTargetBlendFunction { get; } =
        new(EnumPaths.EViewTargetBlendFunction, 5, ["VTBlend_Linear", "VTBlend_Cubic", "VTBlend_EaseIn", "VTBlend_EaseOut", "VTBlend_PreBlended"]);

    /// <summary>
    /// Item sources (<see cref="Inventory.ItemSource"/>). The script enum's largest value is
    /// Pickup_Environment_Initial (22); the appended native maximum (23) sets the wire width of five bits.
    /// </summary>
    public static EnumDefinition ItemSources { get; } = new(EnumPaths.EItemSources, 23,
    [
        "Unknown", "Pickup", "Assigned", "Debug", "SplitStack", "Crafted", "StartingEquipment", "CraftedField",
        "CraftedBench", "Pickup_LootBox", "Pickup_Enemy", "Pickup_Environment", "Pickup_OtherPlayer", "Pickup_Self",
        "Assigned_Enemy", "Assigned_Environment", "BroughtToSession", "Unload", "Salvaged", "TemporaryStackDeposit",
        "Pickup_Environment_Buried", "Pickup_Environment_BreachGift", "Pickup_Environment_Initial",
    ]);

    /// <summary>
    /// Item container sound states (<see cref="Inventory.ItemContainerSoundState"/>). The script enum's largest value is
    /// OpenedSearching (3); the appended native maximum (4) sets the wire width of three bits.
    /// </summary>
    public static EnumDefinition ItemContainerSoundState { get; } =
        new(EnumPaths.EItemContainerSoundState, 4, ["None", "Opening", "Opened", "OpenedSearching"]);

    /// <summary>
    /// Announcement priorities (<see cref="World.AnnouncementPriority"/>). The script enum's largest value is Secondary (2);
    /// the appended native maximum (3) sets the wire width of two bits.
    /// </summary>
    public static EnumDefinition AnnouncementPriority { get; } = new(EnumPaths.EAnnouncementPriority, 3, ["Critical", "Normal", "Secondary"]);

    /// <summary>
    /// What is announced of a Trial. The script enum's largest value is Highscore (1); the appended native maximum (2) sets the wire
    /// width of two bits.
    /// </summary>
    public static EnumDefinition TrialAnnouncementType { get; } = new(EnumPaths.EMasteryObjectiveAnnouncementType, 2, ["Milestone", "Highscore"]);

    /// <summary>
    /// Reasons an item's use ended (<see cref="Inventory.ItemEndUseReason"/>). The script enum's largest value is
    /// Cancelled (1); the appended native maximum (2) sets the wire width of two bits.
    /// </summary>
    public static EnumDefinition ItemEndUseReason { get; } = new(EnumPaths.EItemEndUseReason, 2, ["Finished", "Cancelled"]);

    /// <summary>
    /// Where an item's effect plays (<see cref="Inventory.ItemUseEffectPositionSource"/>). The script enum's largest value
    /// is Item (5); the appended native maximum (6) sets the wire width of three bits.
    /// </summary>
    public static EnumDefinition ItemUseEffectPositionSource { get; } = new(EnumPaths.EItemUseEffectPositionSource, 6,
        ["Character", "CharacterRightFoot", "CharacterLeftFoot", "CharacterRightHand", "CharacterLeftHand", "Item"]);

    /// <summary>
    /// The fastest locomotion an emote allows (<see cref="Characters.EmoteLocoMode"/>). The script enum's largest value is
    /// Sprinting (3); the appended native maximum (4) sets the wire width of three bits.
    /// </summary>
    public static EnumDefinition EmoteLocoMode { get; } =
        new(EnumPaths.EEmoteHighestAllowedLocoMode, 4, ["Still", "Walking", "Running", "Sprinting"]);

    /// <summary>
    /// Who an emote's quick reply is for (<see cref="Characters.EmoteQuickReplyState"/>). The script enum's largest value is
    /// Global (2); the appended native maximum (3) sets the wire width of two bits.
    /// </summary>
    public static EnumDefinition EmoteQuickReplyState { get; } = new(EnumPaths.EEmoteQuickReplyDialogueState, 3, ["None", "Squad", "Global"]);

    /// <summary>
    /// Whether a character crafts (<see cref="Characters.FieldCraftingState"/>). The script enum's largest value is
    /// InProgress (1); the appended native maximum (2) sets the wire width of two bits.
    /// </summary>
    public static EnumDefinition FieldCraftingState { get; } = new(EnumPaths.EFieldCraftingState, 2, ["Idle", "InProgress"]);

    /// <summary>
    /// What a character just did (<see cref="Characters.SimpleAction"/>). The script enum's largest value is Salvaged (1); the
    /// appended native maximum (2) sets the wire width of two bits.
    /// </summary>
    public static EnumDefinition SimpleAction { get; } = new(EnumPaths.ESimpleAction, 2, ["Repaired", "Salvaged"]);

    /// <summary>
    /// The moments a character's animation graph reacts to (<see cref="Characters.PlayerAnimationEvent"/>). The script enum's
    /// largest value is ThrewItemFromInventory (11); the appended native maximum (12) sets the wire width of four bits.
    /// </summary>
    public static EnumDefinition PlayerAnimationEvent { get; } = new(EnumPaths.EPlayerAnimEvents, 12,
        ["HoldInteractionSuccessfull", "HoldInteractionAborted", "FieldCraftingSuccessful", "Emoted", "Interacted", "RocketPackAirDash", "PickedUpItem",
            "ItemCouldNotBeUsed", "BulletFlyby", "ReceivedNewRootMotionData", "Ping", "ThrewItemFromInventory"]);

    /// <summary>
    /// What sets off a thrown or fired item. The script enum's largest value is NUM_TYPES (5), which stands for nothing; it and
    /// the appended native maximum (6) both need three bits.
    /// </summary>
    public static EnumDefinition WorldItemTrigger { get; } =
        new(EnumPaths.EWorldItemTriggerTypes, 5, ["Start", "Impact", "Manual", "GameplayTag", "End", "NUM_TYPES"]);

    /// <summary>
    /// Who a ping or quick reply goes to (<see cref="Characters.PingBroadcastType"/>). The script enum's largest value is
    /// Global (1); the appended native maximum (2) sets the wire width of two bits.
    /// </summary>
    public static EnumDefinition PingBroadcastType { get; } = new(EnumPaths.EPioneerPingBroadcastType, 2, ["Squad", "Global"]);

    /// <summary>
    /// What a reward based on a round's experience is given for (<see cref="Replication.ExperienceRewardSource"/>). The script
    /// enum's largest value is KoreaPCCafeXPBoost (3); the appended native maximum (4) sets the wire width of three bits.
    /// </summary>
    public static EnumDefinition ExperienceRewardSource { get; } =
        new(EnumPaths.ExpBasedRewardSource, 4, ["ExtractionXPBoost", "ExpeditionXPBoost", "LiveEventPoints", "KoreaPCCafeXPBoost"]);
}
