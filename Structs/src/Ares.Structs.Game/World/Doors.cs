using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Ares.Structs.Core.Geometry;

namespace Ares.Structs.Game.World;

/// <summary>A regular door (or window, gate or hatch, see <see cref="DoorClasses"/>) placed in a level of a map.</summary>
/// <param name="Cell">Package of the level: a generated cell, or the map package for its persistent level.</param>
/// <param name="Actor">Door actor name in the level.</param>
public readonly record struct DoorPlacement(string Cell, string Actor)
{
    /// <summary>Starts open (<c>bStartAsOpened</c>).</summary>
    public bool StartAsOpened { get; init; }

    /// <summary>Starts locked; opening needs the unlock interaction (<c>bStartAsLocked</c>).</summary>
    public bool StartAsLocked { get; init; }

    /// <summary>Starts barricaded; opening needs a breach (<c>bStartAsSealed</c>).</summary>
    public bool StartAsSealed { get; init; }

    /// <summary>Starts powered (<c>bStartAsPowered</c>); the door class default is true.</summary>
    public bool StartAsPowered { get; init; } = true;

    /// <summary>Opens once breached (<c>bBreachOpensDoor</c>); otherwise it stays closed without its barricade.</summary>
    public bool BreachOpensDoor { get; init; }

    /// <summary>
    /// Items the unlock button asks for (<c>UnlockRequiredItems</c>); a locked door without any has no usable unlock
    /// button.
    /// </summary>
    public ImmutableArray<DoorUnlockItem> UnlockItems { get; init; } = [];

    /// <summary>
    /// Actor name of the locked room's exploit prevention area (<c>LockedRoomExploitPreventionArea</c>), or
    /// <see langword="null"/>; unlocking the door disables it. Several doors of a room may name the same area.
    /// </summary>
    public string? ExploitPreventionArea { get; init; }

    /// <summary>The generated cell package that places the area; <see langword="null"/> (left out of the table) when it is the door's own.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ExploitPreventionAreaCell { get; init; }

    /// <summary>
    /// The metro station whose shutdown barrier the door is, as its <see cref="ExtractionPointPlacement.MetroTag"/>;
    /// <see langword="null"/> (left out of the table) for any other door. Clients lower the barrier when the station shuts
    /// down; only then can players open the door.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? MetroTag { get; init; }

    /// <summary>
    /// How the main entrance of the Hidden Bunker opens; <see langword="null"/> (left out of the table) for any other door.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BunkerEntrance? Bunker { get; init; }

    /// <summary>Data layer that streams the door, or <see langword="null"/> (left out of the table) when it is always present.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DataLayer { get; init; }

    /// <summary>Where its buttons are; <see langword="null"/> in game data older than them.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DoorButtonPlaces? ButtonPlaces { get; init; }

    /// <summary>
    /// Seconds it takes to open, and to close: the length of its opening animation (<see cref="DoorAnimationMembers"/>). That
    /// of a metro station's barrier opens and shuts it. <see langword="null"/> in game data older than this.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? OpeningSeconds { get; init; }

    /// <summary>
    /// What keeps it from closing on someone; <see langword="null"/> (left out of the table) for a door that closes on anyone,
    /// and in game data older than this.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DoorStop? StopsClosing { get; init; }

    /// <summary>How players hold the door open; <see langword="null"/> (left out of the table) for a door they press.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HeldDoor? Held { get; init; }

    /// <summary>
    /// Whether the door opens by itself once it is unlocked and stays open, its open/close buttons off for good
    /// (<see cref="DoorUnlockEvent"/>); left out of the table for any other door.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OpensForGood { get; init; }

    /// <summary>Blueprint class path of the door actor; <see langword="null"/> (left out of the table) in game data older than it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Class { get; init; }

    /// <summary>
    /// Where a Door Blocker hangs on the door; <see langword="null"/> (left out of the table) for a door none can bar
    /// (<c>bIsSealableWithDoorBlocker</c>), and in game data older than this.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DoorBlockerPlaces? BlockerPlaces { get; init; }

    /// <summary>
    /// Whether only the button inside opens and closes the door: its Blueprint turns the one outside off as soon as the door is
    /// there (<see cref="DoorStartEvent"/>). Left out of the table for any other door.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OnlyFromInside { get; init; }

    /// <summary>
    /// What belongs to the locked door of a Storm Hut, which opens by itself once it is unlocked; <see langword="null"/> (left
    /// out of the table) for any other door, and in game data older than this.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StormHut? Hut { get; init; }
}

/// <summary>The two places a Door Blocker can hang on a door: the one nearer to who puts it up is taken.</summary>
/// <param name="First">On one side (<c>DoorBlockerSpot1Transform</c>).</param>
/// <param name="Second">On the other side (<c>DoorBlockerSpot2Transform</c>).</param>
public sealed record DoorBlockerPlaces(DoorBlockerPlace First, DoorBlockerPlace Second);

/// <summary>A place a Door Blocker can hang, in the world.</summary>
/// <param name="Location">Where.</param>
/// <param name="Rotation">How it is turned.</param>
public sealed record DoorBlockerPlace(Vector3D Location, Rotator Rotation);

/// <summary>The box in a doorway that makes a closing door open again when someone touches it.</summary>
/// <param name="Box">The box.</param>
/// <param name="Arcs">Whether ARCs do that too, or only players.</param>
public sealed record DoorStop(TriggerBox Box, bool Arcs);

/// <summary>
/// A door that opens after a hold of either open/close button and closes by itself (<c>AHarvesterDoor</c>). It has no breach
/// and no unlock button.
/// </summary>
/// <param name="Exterior">How the button outside is held.</param>
/// <param name="Interior">How the button inside is held.</param>
/// <param name="OpenSeconds">Seconds the door stays open.</param>
public sealed record HeldDoor(DoorHold Exterior, DoorHold Interior, double OpenSeconds);

/// <summary>How a button of a door is held.</summary>
/// <param name="AlignmentSeconds">Seconds the character lines up with the button before the hold starts.</param>
/// <param name="HoldSeconds">Seconds the button is held after that.</param>
public sealed record DoorHold(double AlignmentSeconds, double HoldSeconds)
{
    /// <summary>When the hold starts.</summary>
    /// <param name="pressedAt">Time of the press.</param>
    /// <returns>The time.</returns>
    public double HoldStartsAt(double pressedAt) => pressedAt + AlignmentSeconds;

    /// <summary>When the hold is through.</summary>
    /// <param name="pressedAt">Time of the press.</param>
    /// <returns>The time.</returns>
    public double EndsAt(double pressedAt) => HoldStartsAt(pressedAt) + HoldSeconds;
}

/// <summary>Where the buttons of a door are, which is where the client shows their prompts, in world centimetres.</summary>
/// <param name="Exterior">The open/close button outside.</param>
/// <param name="Interior">The open/close button inside.</param>
/// <param name="Breach">The breach button; null for a door without one.</param>
/// <param name="Unlock">The unlock button; null for a door without one.</param>
public sealed record DoorButtonPlaces(
    Vector3D Exterior,
    Vector3D Interior,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Vector3D? Breach = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Vector3D? Unlock = null);

/// <summary>
/// How the main entrance of the Hidden Bunker opens (<c>ADoorEventBunker</c>): once it gets power, every player is told so
/// after <see cref="DoorClasses.BunkerAnnouncementSeconds"/>; it then
/// unlocks and opens by itself, without a key. With power from the start, a key opens it.
/// </summary>
/// <param name="OpenDelaySeconds">Seconds from the announcement until it opens; the announcement's own text says 90, which its logic does not wait.</param>
/// <param name="SecondaryDoors">Actor names of the doors of the same level that open with it.</param>
public sealed record BunkerEntrance(double OpenDelaySeconds, ImmutableArray<string> SecondaryDoors);

/// <summary>An item a locked door's unlock button asks for (<c>FRequiredItemInfo</c>).</summary>
/// <param name="ItemClass">Item class path (<c>RequiredItem</c>), as items list it.</param>
/// <param name="Amount">How many of the item the player must carry (<c>RequiredAmount</c>).</param>
/// <param name="Consume">Unlocking takes the items from the player (<c>bConsumeItemOnInteract</c>).</param>
public readonly record struct DoorUnlockItem(string ItemClass, int Amount, bool Consume);

/// <summary>Replicated open state of a door (<c>EDoorOpenState</c>).</summary>
public enum DoorOpenState : byte
{
    /// <summary>Closed, animation finished.</summary>
    Closed = 0,

    /// <summary>Open, animation finished.</summary>
    Open = 1,

    /// <summary>Plays the opening animation.</summary>
    Opening = 2,

    /// <summary>Plays the closing animation.</summary>
    Closing = 3,
}

/// <summary>Barricade state of a door (<c>EDoorSealState</c>).</summary>
public enum DoorSealState : byte
{
    /// <summary>Not set yet.</summary>
    Uninitialized = 0,

    /// <summary>Barricaded by the map.</summary>
    Sealed = 1,

    /// <summary>Not barricaded, or breached.</summary>
    Unsealed = 2,

    /// <summary>Blocked by a player's door blocker.</summary>
    SealedWithDoorBlocker = 3,
}

/// <summary>Lock state of a door (<c>EDoorLockState</c>).</summary>
public enum DoorLockState : byte
{
    /// <summary>Not set yet.</summary>
    Uninitialized = 0,

    /// <summary>Locked (red panel).</summary>
    Locked = 1,

    /// <summary>Unlocked (green panel).</summary>
    Unlocked = 2,
}

/// <summary>State of a locked room's exploit prevention area (<c>ELockedRoomExploitPreventionAreaState</c>).</summary>
public enum ExploitPreventionAreaState : byte
{
    /// <summary>Not set yet.</summary>
    Uninitialized = 0,

    /// <summary>Armed, its jets off.</summary>
    Idle = 1,

    /// <summary>Its jets fire.</summary>
    Active = 2,

    /// <summary>Off: its trigger volumes no longer collide.</summary>
    Disabled = 3,
}

/// <summary>Power state of a door (<c>EDoorPowerState</c>).</summary>
public enum DoorPowerState : byte
{
    /// <summary>Not set yet.</summary>
    Uninitialized = 0,

    /// <summary>Without power (yellow panel).</summary>
    Unpowered = 1,

    /// <summary>Powered.</summary>
    Powered = 2,
}

/// <summary>Which way a door swings open (<c>EDoorSwingDirection</c>).</summary>
public enum DoorSwingDirection : byte
{
    /// <summary>The animation's own direction.</summary>
    Forward = 0,

    /// <summary>The mirrored direction.</summary>
    Reverse = 1,
}

/// <summary>
/// A door's replicated <c>DoorState</c> (uint16), packed as the door script does: open state in bits 0..2,
/// seal 3..5, lock 6..8, power 9..11 and swing direction 12..13.
/// </summary>
/// <param name="Open">Open state.</param>
/// <param name="Seal">Barricade state.</param>
/// <param name="Lock">Lock state.</param>
/// <param name="Power">Power state.</param>
/// <param name="Swing">Swing direction.</param>
public readonly record struct DoorState(DoorOpenState Open, DoorSealState Seal, DoorLockState Lock, DoorPowerState Power, DoorSwingDirection Swing)
{
    private const int SealShift = 3;
    private const int LockShift = 6;
    private const int PowerShift = 9;
    private const int SwingShift = 12;
    private const int StateMask = 7;
    private const int SwingMask = 3;

    /// <summary>The state the door script gives a placed door by its start flags (<see cref="DoorStartFlagMembers"/>).</summary>
    /// <param name="opened">Whether it starts open.</param>
    /// <param name="barricaded">Whether it starts barricaded.</param>
    /// <param name="locked">Whether it starts locked.</param>
    /// <param name="powered">Whether it starts powered.</param>
    /// <returns>The state.</returns>
    public static DoorState Start(bool opened, bool barricaded, bool locked, bool powered) => new(
        opened ? DoorOpenState.Open : DoorOpenState.Closed,
        barricaded ? DoorSealState.Sealed : DoorSealState.Unsealed,
        locked ? DoorLockState.Locked : DoorLockState.Unlocked,
        powered ? DoorPowerState.Powered : DoorPowerState.Unpowered,
        DoorSwingDirection.Forward);

    /// <summary>Packs the state into its replicated value.</summary>
    /// <returns>The <c>DoorState</c> value.</returns>
    public ushort Pack() =>
        (ushort)((int)Open | ((int)Seal << SealShift) | ((int)Lock << LockShift) | ((int)Power << PowerShift) | ((int)Swing << SwingShift));

    /// <summary>Unpacks a replicated value.</summary>
    /// <param name="value">The <c>DoorState</c> value.</param>
    /// <returns>The state.</returns>
    public static DoorState Unpack(ushort value) => new(
        (DoorOpenState)(value & StateMask),
        (DoorSealState)((value >> SealShift) & StateMask),
        (DoorLockState)((value >> LockShift) & StateMask),
        (DoorPowerState)((value >> PowerShift) & StateMask),
        (DoorSwingDirection)((value >> SwingShift) & SwingMask));
}
