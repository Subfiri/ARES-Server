using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Movement;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.World;

/// <summary>
/// The regular doors the map tables list (the doors, windows, gates and hatches whose Blueprint is made directly of
/// <see cref="ActorClass"/>, with two open/close buttons; the Harvester, metro and bunker doors have script classes
/// of their own and are listed too; a puzzle's door is listed when a device the tables hold powers it) and the parts of a door the server drives.
/// </summary>
public static class DoorClasses
{
    /// <summary>Script class of the regular doors, whose replication layout their Blueprints use.</summary>
    public const string ActorClass = "/Script/Angelscript.BreachableDoorActor";

    /// <summary>Script class of the metro stations' shutdown barriers, doors that replicate like the regular ones.</summary>
    public const string MetroBarrierClass = "/Script/Angelscript.MetroShutdownDoor";

    /// <summary>Script class of the doors of the Hidden Bunker's entrances, which replicate like the regular ones.</summary>
    public const string BunkerDoorClass = "/Script/Angelscript.DoorEventBunker";

    /// <summary>
    /// Script class of the doors of a Harvester, which replicate like the regular ones. Raiders hold a button to open one, and
    /// it closes by itself (<see cref="HeldDoor"/>).
    /// </summary>
    public const string HarvesterDoorClass = "/Script/Angelscript.HarvesterDoor";

    /// <summary>Seconds from the moment the bunker's main entrance gets power until its announcement, as its Blueprint's graph has it.</summary>
    public const double BunkerAnnouncementSeconds = 5;

    /// <summary>Name of the native class the door scripts derive from.</summary>
    public const string NativeBase = "APreloadableEmbarkActor";

    /// <summary>Number of members <see cref="NativeBase"/> declares over <c>AActor</c>.</summary>
    public const int NativeBaseMembers = 9;

    /// <summary>Blueprints of <see cref="ActorClass"/> that only a puzzle opens.</summary>
    public static IReadOnlyList<string> PuzzleBlueprints { get; } =
    [
        "/Game/Pioneer/Interactables/Puzzles/BP_InteractiveDoor_RandomizedSequencePuzzleDoor.BP_InteractiveDoor_RandomizedSequencePuzzleDoor_C",
        "/Game/Pioneer/Interactables/Doors/BP_InteractiveDoor_RootCellar_Carry_01.BP_InteractiveDoor_RootCellar_Carry_01_C",
    ];

    /// <summary>Start of the actor names of the doors only a puzzle opens that use a regular door's Blueprint.</summary>
    public const string PuzzleActorPrefix = "BP_InteractiveDoor_FloodedPowerhousePuzzle_";

    /// <summary>Class of the door buttons.</summary>
    public const string InteractionClass = "/Script/Angelscript.StandardInteractionComponent";

    /// <summary>Name of the button component outside that opens and closes the door.</summary>
    public const string ExteriorInteractionComponent = "OpenCloseInteraction_Exterior";

    /// <summary>Name of the button component inside that opens and closes the door.</summary>
    public const string InteriorInteractionComponent = "OpenCloseInteraction_Interior";

    /// <summary>Names of the button components that open and close the door.</summary>
    public static IReadOnlyList<string> InteractionComponents { get; } = [ExteriorInteractionComponent, InteriorInteractionComponent];

    /// <summary>Name of the unlock button component of a locked door (a press interaction).</summary>
    public const string UnlockInteractionComponent = "UnlockingInteraction_Exterior";

    /// <summary>Name of the door breach button component (a hold interaction).</summary>
    public const string BreachInteractionComponent = "BreachInteraction";

    /// <summary>
    /// Component tag of a door's barricade: the static meshes with it are there only on a barricaded door. A door that does
    /// not start barricaded hides them and takes their collision away as soon as it is there.
    /// </summary>
    public const string BarricadeTag = "DoorSeal";

    /// <summary>Collision profile a door gives its barricade while it is up, whatever the meshes' own is.</summary>
    public const string BarricadeProfile = "PhysicsActor";

    /// <summary>Seconds the breach button is held, after its alignment.</summary>
    public const double BreachHoldSeconds = 10.0;

    /// <summary>Seconds the character aligns with the breach button before the hold starts.</summary>
    public const double BreachAlignmentSeconds = 1.0;

    /// <summary>Name of the box component that keeps a door from closing on someone, on the doors that have one.</summary>
    public const string StopClosingComponent = "StopClosingDoorTrigger";

    /// <summary>Collision profile of such a box that players and ARCs touch.</summary>
    public const string PlayersAndArcsProfile = "Trigger_PawnAndMinion";

    /// <summary>Collision profile of such a box that only players touch.</summary>
    public const string PlayersProfile = "Trigger_Pawn";

    /// <summary>
    /// Seconds from the moment someone stops a closing door until it opens again: the door script's default
    /// (<c>DelayedOpeningFromClosingTime</c>), which no Blueprint changes.
    /// </summary>
    public const double ReopeningDelaySeconds = 0.2;

    /// <summary>Class whose replication layout the locked rooms' exploit prevention areas use.</summary>
    public const string ExploitPreventionAreaClass = "/Script/Angelscript.LockedRoomExploitPreventionArea";

    /// <summary>
    /// The exploit prevention area state enum (<c>ELockedRoomExploitPreventionAreaState</c>) as replication needs it:
    /// Disabled turns off the area's trigger volumes on the client.
    /// </summary>
    public static EnumDefinition ExploitPreventionAreaState { get; } = new("/Script/Angelscript.ELockedRoomExploitPreventionAreaState", 4,
        ["Uninitialized", "Idle", "Active", "Disabled"]);

    /// <summary>The interaction-state enum (<c>ECurrentInteractionState</c>) as replication needs it.</summary>
    public static EnumDefinition InteractionState { get; } = new("/Script/Angelscript.ECurrentInteractionState", 8,
        ["Uninitialized", "Disabled", "Idle", "Ongoing", "Succeeding", "Cancelling", "SuccessIdle", "SuccessDisabled"]);
}

/// <summary>
/// The start flags of a door (members of the door script class <c>ADoorBase</c>), by script member name. Each is a bool
/// member of the door's property chain: a placed door or a Blueprint default that lists it sets it; otherwise the class
/// default (<see cref="Defaults"/>) applies.
/// </summary>
public static class DoorStartFlagMembers
{
    /// <summary>Starts open (<see cref="DoorPlacement.StartAsOpened"/>).</summary>
    public const string StartAsOpened = "bStartAsOpened";

    /// <summary>Starts locked (<see cref="DoorPlacement.StartAsLocked"/>).</summary>
    public const string StartAsLocked = "bStartAsLocked";

    /// <summary>Starts barricaded (<see cref="DoorPlacement.StartAsSealed"/>).</summary>
    public const string StartAsSealed = "bStartAsSealed";

    /// <summary>Starts powered (<see cref="DoorPlacement.StartAsPowered"/>).</summary>
    public const string StartAsPowered = "bStartAsPowered";

    /// <summary>Opens once breached (<see cref="DoorPlacement.BreachOpensDoor"/>).</summary>
    public const string BreachOpensDoor = "bBreachOpensDoor";

    /// <summary>A Door Blocker can bar it (<see cref="DoorPlacement.BlockerPlaces"/>).</summary>
    public const string SealableWithDoorBlocker = "bIsSealableWithDoorBlocker";

    /// <summary>Where a Door Blocker hangs on one side, relative to the door (<see cref="DoorBlockerPlaces.First"/>).</summary>
    public const string FirstBlockerPlace = "DoorBlockerSpot1Transform";

    /// <summary>Where a Door Blocker hangs on the other side, relative to the door (<see cref="DoorBlockerPlaces.Second"/>).</summary>
    public const string SecondBlockerPlace = "DoorBlockerSpot2Transform";

    /// <summary>The start flags with the value a door whose header and Blueprint defaults list none of them takes.</summary>
    public static IReadOnlyList<(string Member, bool Default)> Defaults { get; } =
    [
        (StartAsOpened, false),
        (StartAsLocked, false),
        (StartAsSealed, false),
        (StartAsPowered, true),
        (BreachOpensDoor, false),
        (SealableWithDoorBlocker, false),
    ];
}

/// <summary>
/// The members a door that is held open is read from (<c>AHarvesterDoor</c>), with the values its script class sets. Its buttons
/// line up like those of any door (<see cref="InteractionMovementParameters.DoorButtonAlignmentSeconds"/>).
/// </summary>
public static class HeldDoorMembers
{
    /// <summary>Seconds the door stays open.</summary>
    public const string OpenDuration = "OpenDuration";

    /// <summary><see cref="OpenDuration"/> of a door that sets none.</summary>
    public const double DefaultOpenSeconds = 3;

    /// <summary><c>HoldDuration</c> of its buttons when their Blueprint sets none.</summary>
    public const double DefaultHoldSeconds = 3;
}

/// <summary>The members a locked door's unlock items are read from (<c>ADoorBase.UnlockRequiredItems</c>, <c>FRequiredItemInfo</c>).</summary>
public static class DoorUnlockMembers
{
    /// <summary>The door's unlock items (an array of <c>FRequiredItemInfo</c>).</summary>
    public const string UnlockRequiredItems = "UnlockRequiredItems";

    /// <summary>The item class.</summary>
    public const string RequiredItem = "RequiredItem";

    /// <summary>How many of the item are needed.</summary>
    public const string RequiredAmount = "RequiredAmount";

    /// <summary>Whether unlocking takes the items.</summary>
    public const string ConsumeItemOnInteract = "bConsumeItemOnInteract";

    /// <summary>The locked room's exploit prevention area (a soft reference to an actor of the door's level or of another level of the map).</summary>
    public const string LockedRoomExploitPreventionArea = "LockedRoomExploitPreventionArea";
}

/// <summary>What a door Blueprint may do itself when its door is unlocked, and the script functions it calls for that.</summary>
public static class DoorUnlockEvent
{
    /// <summary>The event a Blueprint overrides (<c>ADoorBase.LockStateChanged_Server</c>).</summary>
    public const string LockStateChanged = "LockStateChanged_Server";

    /// <summary>
    /// The event of the unlock button (<see cref="DoorClasses.UnlockInteractionComponent"/>) a Blueprint binds one of its
    /// functions to (<see cref="ComponentDelegateBindings"/>): someone unlocked the door with it.
    /// </summary>
    public const string Unlocked = "OnInteractionEndedSuccessfully_Server";

    /// <summary><c>ADoorBase.Open</c>.</summary>
    public const string Open = "Open";

    /// <summary>Turns a button on or off (<c>UInteractionComponent.SetEnabled_Server</c>); its first argument says which.</summary>
    public const string SetEnabled = "SetEnabled_Server";

    /// <summary>Object path of the engine's wait: what follows it in a Blueprint runs some seconds later.</summary>
    public const string Delay = "/Script/Engine.KismetSystemLibrary:Delay";
}

/// <summary>What a door Blueprint may do itself as soon as its door is there: turn a button off (<see cref="DoorUnlockEvent.SetEnabled"/>).</summary>
public static class DoorStartEvent
{
    /// <summary>The event a Blueprint overrides (<c>AActor.BeginPlay</c>).</summary>
    public const string Started = "ReceiveBeginPlay";
}

/// <summary>The functions a Blueprint binds to events of its components (<c>UComponentDelegateBinding</c>, an object of the Blueprint's class).</summary>
public static class ComponentDelegateBindings
{
    /// <summary>Script path of the class.</summary>
    public const string ClassPath = "/Script/Engine.ComponentDelegateBinding";

    /// <summary>The bindings (an array of <c>FBlueprintComponentDelegateBinding</c>).</summary>
    public const string Bindings = "ComponentDelegateBindings";

    /// <summary>Name of the component.</summary>
    public const string Component = "ComponentPropertyName";

    /// <summary>Name of the component's event.</summary>
    public const string Event = "DelegatePropertyName";

    /// <summary>Name of the Blueprint's function.</summary>
    public const string Function = "FunctionNameToBind";

    /// <summary>The class's members.</summary>
    public static StructSchema Schema { get; } = new("ComponentDelegateBinding",
    [
        new PropertyField(Bindings, PropertyType.ArrayOf(PropertyType.StructOf(new StructSchema("BlueprintComponentDelegateBinding",
        [
            new PropertyField(Component, PropertyType.Name),
            new PropertyField(Event, PropertyType.Name),
            new PropertyField(Function, PropertyType.Name),
        ])))),
    ]);
}

/// <summary>The members the entrance of the Hidden Bunker is read from (<c>ADoorEventBunker</c> and its Blueprint).</summary>
public static class BunkerEntranceMembers
{
    /// <summary>Whether the door is the main entrance; the others open with it.</summary>
    public const string MainEntrance = "bMainEntrance";

    /// <summary>The doors that open with the main entrance.</summary>
    public const string SecondaryDoors = "SecondaryDoors";

    /// <summary>The Blueprint's wait between the announcement and the opening, in seconds.</summary>
    public const string OpenDelay = "DoorOpenDelay";

    /// <summary>Script type name of the sound around a door, which a Blueprint stores before the door's unlock items.</summary>
    public const string AudioGrainName = "FEmbarkAudioGrain";

    /// <summary>The sound around a door, as far as the Blueprints set it.</summary>
    public static StructSchema AudioGrain { get; } = new("EmbarkAudioGrain", [new PropertyField("Sound", PropertyType.SoftObject)]);
}
