using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>A regular map door with its exported ids.</summary>
/// <param name="Index">Index in the map's doors (<see cref="MapData.Doors"/>).</param>
/// <param name="Cell">World Partition cell package holding the door.</param>
/// <param name="Guid">The door actor.</param>
/// <param name="Buttons">Its open/close button components.</param>
/// <param name="Breach">Its breach button component; 0 for a door without one.</param>
/// <param name="Unlock">Its unlock button component when the door starts locked with unlock items, else null.</param>
/// <param name="Keys">The items its unlock button asks for.</param>
/// <param name="Area">Its locked room's exploit prevention area actor, or null.</param>
public sealed record Door(int Index, string Cell, ulong Guid, IReadOnlyList<ulong> Buttons, ulong Breach, ulong? Unlock, IReadOnlyList<DoorKey> Keys, ulong? Area)
{
    /// <summary>Blueprint class path of the door actor, or null when game data did not list one.</summary>
    public string? Class { get; init; }

    /// <summary>The open/close button that never works, the one outside of a door that only opens from inside, or null.</summary>
    public ulong? Off { get; init; }
}

/// <summary>A locked room's exploit prevention area, replicated with its own cell, which need not be its doors'.</summary>
/// <param name="Index">Index in <see cref="DoorCatalog.Areas"/>.</param>
/// <param name="Doors">The doors that name it: a room may have several.</param>
/// <param name="Guid">The area actor.</param>
/// <param name="Placement">Where the map places it, with its trigger boxes.</param>
public sealed record ExploitArea(int Index, IReadOnlyList<Door> Doors, ulong Guid, ExploitPreventionAreaPlacement Placement)
{
    /// <summary>The capsule of a standing player, whose overlap with a trigger box counts; without one only the feet do.</summary>
    public PlayerStartCapsule Body { get; init; }

    /// <summary>
    /// Whether a player at a location touches one of the area's trigger boxes with any part of their body: a room's floor
    /// can lie a little below its boxes.
    /// </summary>
    /// <param name="feet">World location of the feet, in centimetres.</param>
    /// <returns>Whether they do.</returns>
    public bool Contains(Vector3D feet) => Placement.Triggers.Any(box => box.Touches(feet, Body));
}

/// <summary>An item the unlock button of a locked door or a raider hatch asks for.</summary>
/// <param name="AssetIndexes">Asset indexes of the catalogue items of the required item class.</param>
/// <param name="Amount">How many of them the player must carry.</param>
/// <param name="Consume">Unlocking takes them from the player.</param>
public sealed record DoorKey(IReadOnlySet<ushort> AssetIndexes, int Amount, bool Consume);

/// <summary>
/// The map's regular doors. The client loads them with their World Partition cells; their buttons stay
/// disabled until the server replicates their state, so the server references each door by its map path
/// (cell package, world, persistent level, actor and its named buttons). Doors that start locked with unlock items
/// also have their unlock button replicated.
/// </summary>
public sealed class DoorCatalog
{
    private readonly ReplicationContext _replication;
    private readonly Dictionary<ulong, Door> _actors = [];
    private readonly Dictionary<ulong, Door> _buttons = [];
    private readonly Dictionary<ulong, Door> _breaches = [];
    private readonly Dictionary<ulong, Door> _unlocks = [];
    private readonly Dictionary<ulong, Vector3D> _places = [];

    /// <summary>Names the doors.</summary>
    /// <param name="replication">Replication context (knows the interaction-state enum).</param>
    /// <param name="paths">Map path ids.</param>
    /// <param name="map">The map's data: its doors.</param>
    /// <param name="keys">Resolves the doors' unlock items.</param>
    /// <exception cref="WorldPreparationException">An unlock item's class is not in the catalogue, or a door names an unknown exploit prevention area.</exception>
    public DoorCatalog(ReplicationContext replication, MapPaths paths, MapData map, UnlockKeys keys)
    {
        _replication = replication ?? throw new ArgumentNullException(nameof(replication));
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(keys);
        List<Door> doors = [];
        foreach (Door door in map.Doors.Select((placement, index) => Create(index, placement)))
        {
            doors.Add(door);
            _actors[door.Guid] = door;
            if (door.Breach != 0)
            {
                _breaches[door.Breach] = door;
            }

            if (door.Unlock is { } unlock)
            {
                _unlocks[unlock] = door;
            }

            foreach (ulong button in door.Buttons)
            {
                _buttons[button] = door;
            }

            if (map.Doors[door.Index].ButtonPlaces is not { } places)
            {
                continue;
            }

            (_places[door.Buttons[0]], _places[door.Buttons[1]]) = (places.Exterior, places.Interior);
            if (places.Breach is { } breach)
            {
                _places[door.Breach] = breach;
            }

            if (door.Unlock is { } key && places.Unlock is { } keyed)
            {
                _places[key] = keyed;
            }
        }

        Exports = paths.Exports();
        Doors = doors;
        Dictionary<(string Cell, string Actor), ExploitPreventionAreaPlacement> areas = map.ExploitPreventionAreas.ToDictionary(area => (area.Cell, area.Actor));
        Areas = [.. doors.Where(door => door.Area is not null).GroupBy(door => door.Area!.Value).Select((room, index) => new ExploitArea(index, [.. room], room.Key, Placement(map.Doors[room.First().Index]))
        {
            Body = PlayerStartCapsule.Group,
        })];

        return;

        ExploitPreventionAreaPlacement Placement(DoorPlacement door) =>
            areas.GetValueOrDefault((door.ExploitPreventionAreaCell ?? door.Cell, door.ExploitPreventionArea!))
                ?? throw new WorldPreparationException($"Door {door.Actor} names the unknown exploit prevention area {door.ExploitPreventionArea}");

        Door Create(int index, DoorPlacement placement)
        {
            ulong actor = paths.MapObject(paths.Level(placement.Cell), placement.Actor);
            bool lockedWithKeys = placement is { StartAsLocked: true, UnlockItems.Length: > 0 };
            ulong[] buttons = [.. DoorClasses.InteractionComponents.Select(name => paths.MapObject(actor, name))];
            return new Door(index, placement.Cell, actor, buttons,
                placement.Held is null ? paths.MapObject(actor, DoorClasses.BreachInteractionComponent) : 0,
                lockedWithKeys ? paths.MapObject(actor, DoorClasses.UnlockInteractionComponent) : null, keys.Of(placement.UnlockItems, $"Door {placement.Actor}"),
                placement.ExploitPreventionArea is { } area ? paths.MapObject(paths.Level(placement.ExploitPreventionAreaCell ?? placement.Cell), area) : null)
            {
                Class = placement.Class,
                Off = placement.OnlyFromInside ? buttons[0] : null,
            };
        }
    }

    /// <summary>The door exports.</summary>
    private ObjectExports Exports { get; }

    /// <summary>All doors.</summary>
    public IReadOnlyList<Door> Doors { get; }

    /// <summary>The exploit prevention areas of the locked rooms, each once, in the order of their first doors.</summary>
    public IReadOnlyList<ExploitArea> Areas { get; }

    /// <summary>A door by its actor.</summary>
    /// <param name="actor">Network id of the actor.</param>
    /// <returns>The door, or null.</returns>
    public Door? ByActor(ulong actor) => _actors.GetValueOrDefault(actor);

    /// <summary>The door a button belongs to.</summary>
    /// <param name="button">Button id.</param>
    /// <returns>The door, or null.</returns>
    public Door? ByButton(ulong button) => _buttons.GetValueOrDefault(button);

    /// <summary>The door a breach button belongs to.</summary>
    /// <param name="button">Breach button id.</param>
    /// <returns>The door, or null.</returns>
    public Door? ByBreach(ulong button) => _breaches.GetValueOrDefault(button);

    /// <summary>The door an unlock button belongs to.</summary>
    /// <param name="button">Unlock button id.</param>
    /// <returns>The door, or null.</returns>
    public Door? ByUnlock(ulong button) => _unlocks.GetValueOrDefault(button);

    /// <summary>Where a door's button is while the door is closed.</summary>
    /// <param name="button">Open/close, breach or unlock button id.</param>
    /// <returns>The place in world centimetres, or null when it is no door's or the game data lacks its place.</returns>
    public Vector3D? PlaceOf(ulong button) => _places.TryGetValue(button, out Vector3D place) ? place : null;

    /// <summary>
    /// Exports a door's buttons (with the door and its cell): the open/close and breach buttons in one bunch, the unlock
    /// button in another (every export repeats the whole path, and all four do not fit in one packet). The client's own name
    /// of a placed level is longer still: there each button has its bunch.
    /// </summary>
    /// <param name="door">The door.</param>
    /// <param name="levels">The placed levels the client has, with its own names for them.</param>
    /// <returns>The bunches.</returns>
    public IReadOnlyList<ChannelBunch> ExportBunches(Door door, IReadOnlyDictionary<string, string> levels)
    {
        ArgumentNullException.ThrowIfNull(door);
        ArgumentNullException.ThrowIfNull(levels);
        if (levels.ContainsKey(door.Cell))
        {
            return [.. ((ulong[])[.. door.Buttons, door.Breach, door.Unlock ?? 0]).Where(button => button != 0).Select(button => Bunches.Exports(Exports, [button], levels))];
        }

        ChannelBunch buttons = Bunches.Exports(Exports, door.Breach == 0 ? [.. door.Buttons] : [.. door.Buttons, door.Breach]);
        return door.Unlock is { } unlock ? [buttons, Bunches.Exports(Exports, [unlock])] : [buttons];
    }

    /// <summary>Exports an exploit prevention area (with its cell).</summary>
    /// <param name="area">The area.</param>
    /// <param name="levels">The placed levels the client has, with its own names for them.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch AreaExportBunch(ExploitArea area, IReadOnlyDictionary<string, string> levels)
    {
        ArgumentNullException.ThrowIfNull(area);
        return Bunches.Exports(Exports, [area.Guid], levels);
    }

    /// <summary>Opens an exploit prevention area's channel with its state.</summary>
    /// <param name="area">The area.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <param name="state">Area state.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch AreaOpenBunch(ExploitArea area, int channel, int sequence, ExploitPreventionAreaState state)
    {
        ArgumentNullException.ThrowIfNull(area);
        ActorContentBlock actor = _replication.Encode(DoorClasses.ExploitPreventionAreaClass, new Dictionary<string, object?>
        {
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            [PropertyNames.SystemState] = (ulong)state,
        });
        return new StaticActorInitialization(new StaticActorReference(area.Guid), [actor]).ToBunch(channel, sequence);
    }

    /// <summary>Updates an open exploit prevention area channel.</summary>
    /// <param name="channel">Channel index.</param>
    /// <param name="state">Area state.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch AreaUpdateBunch(int channel, ExploitPreventionAreaState state)
    {
        ActorContentBlock actor = _replication.Encode(DoorClasses.ExploitPreventionAreaClass, new Dictionary<string, object?> { [PropertyNames.SystemState] = (ulong)state });
        return Bunches.Actor(channel, actor.Write);
    }

    /// <summary>Opens the door's channel with its state and button state.</summary>
    /// <param name="door">The door.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <param name="buttons">Open/close, breach and unlock button states.</param>
    /// <param name="doorState">Door state.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch OpenBunch(Door door, int channel, int sequence, DoorButtons buttons, DoorState doorState)
    {
        ArgumentNullException.ThrowIfNull(door);
        ActorContentBlock actor = _replication.Encode(DoorClasses.ActorClass, new Dictionary<string, object?>
        {
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            [PropertyNames.DoorState] = doorState.Pack(),
        });
        return new StaticActorInitialization(new StaticActorReference(door.Guid), [actor]) { Components = ButtonContent(door, buttons) }.ToBunch(channel, sequence);
    }

    /// <summary>Updates an open door channel.</summary>
    /// <param name="door">The door.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="doorState">Door state.</param>
    /// <param name="buttons">Open/close, breach and unlock button states.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch UpdateBunch(Door door, int channel, DoorState doorState, DoorButtons buttons)
    {
        ArgumentNullException.ThrowIfNull(door);
        ActorContentBlock actor = _replication.Encode(DoorClasses.ActorClass, new Dictionary<string, object?> { [PropertyNames.DoorState] = doorState.Pack() });
        IReadOnlyList<StaticSubobjectContent> components = ButtonContent(door, buttons);
        return Bunches.Actor(channel, writer =>
        {
            actor.Write(writer);
            foreach (StaticSubobjectContent component in components)
            {
                component.Write(writer);
            }
        });
    }

    private StaticSubobjectContent[] ButtonContent(Door door, DoorButtons buttons)
    {
        StaticSubobjectContent[] content =
        [
            .. door.Buttons.Select(guid => new StaticSubobjectContent(guid, Button(guid == door.Off ? CurrentInteractionState.Disabled : buttons.OpenClose))),
        ];
        if (door.Breach != 0)
        {
            content = [.. content, new StaticSubobjectContent(door.Breach, Button(buttons.Breach))];
        }

        return door.Unlock is { } unlock ? [.. content, new StaticSubobjectContent(unlock, Button(buttons.Unlock))] : content;
    }

    private ActorContentBlock Button(CurrentInteractionState state) =>
        _replication.Encode(DoorClasses.InteractionClass, new Dictionary<string, object?> { [PropertyNames.CurrentInteractionState] = (ulong)state });
}

/// <summary>States of a door's buttons.</summary>
/// <param name="OpenClose">Both open/close buttons, but for one that never works (<see cref="Door.Off"/>).</param>
/// <param name="Breach">The breach button.</param>
/// <param name="Unlock">The unlock button (replicated only on doors that have one).</param>
public readonly record struct DoorButtons(CurrentInteractionState OpenClose, CurrentInteractionState Breach, CurrentInteractionState Unlock);

/// <summary>
/// Door state of one raid, shared by its connections. Each door starts as the map places it (open, locked,
/// barricaded, powered). A press on a usable door starts the opening or closing animation, which completes
/// after the door's own time (<see cref="DoorPlacement.OpeningSeconds"/>): a client told that a door is open shows it wide
/// open at once. Holding a barricaded door's breach button removes the barricade once the alignment and
/// hold time have passed; doors whose map flag says so then open. A cancelled breach starts over. A locked door with
/// unlock items stays unlocked once a player unlocks it; it cannot be unlocked while its room's exploit prevention area
/// fires. A door that is held open (<see cref="HeldDoor"/>) opens at the end of the hold and closes by itself. Changes carry
/// a revision so each connection sends them once.
/// </summary>
public sealed partial class DoorStates
{
    // How long a door moves with game data that does not say.
    private const double UnknownOpeningSeconds = 2.0;

    // The opening animation of a metro station's barrier takes a second to open it, and its last one to shut it again.
    private const double BarrierAnimationSeconds = 4.0;
    private const double BarrierMoveSeconds = 1.0;

    private readonly IReadOnlyList<DoorPlacement> _placements;
    private readonly Dictionary<int, (DoorState State, int Revision, double? Until)> _states = [];
    private readonly Dictionary<int, double> _breaches = [];

    // Who holds the button of a door that is held open, and when their hold ends.
    private readonly Dictionary<int, (long Player, double EndsAt)> _holds = [];

    // The doors of a Harvester whose core vents.
    private readonly HashSet<int> _vented = [];
    private readonly HashSet<int> _guarded = [];
    private readonly HashSet<int> _raised = [];

    // The doors whose leaves are where the open door has them, those that are to swap places and when, and the parts of
    // doors that went away lately.
    private readonly HashSet<int> _open = [];
    private readonly List<(double At, int Door, bool Open)> _swings = [];
    private readonly List<(int Door, DoorPartKind Part)> _gone = [];

    // The closing doors that do not close on anyone: since when they close, and when they open again because of someone.
    private readonly Dictionary<int, (double Since, double? Reopens)> _watched = [];

    // The doors of a data layer the raid does not use: no client has them.
    private readonly HashSet<int> _absent = [];

    // The doors that were taken out of the raid.
    private readonly HashSet<int> _removed = [];

    // The entrances of the Hidden Bunker by their main door.
    private readonly Dictionary<int, BunkerDoors> _entrances;

    // The main doors that open by themselves: nobody unlocks them.
    private readonly HashSet<int> _automatic = [];

    // Doors of an entrance that was unlocked, to open at the next advance.
    private readonly Queue<int> _opening = [];

    /// <summary>Sets each door to its start state; the barriers of metro stations start raised.</summary>
    /// <param name="placements">The doors, by index.</param>
    /// <param name="activeDataLayers">Names of the raid's active data layers; the buttons of a door of another layer never work.</param>
    public DoorStates(IReadOnlyList<DoorPlacement> placements, IReadOnlyCollection<string> activeDataLayers)
    {
        _placements = placements ?? throw new ArgumentNullException(nameof(placements));
        ArgumentNullException.ThrowIfNull(activeDataLayers);
        for (int index = 0; index < placements.Count; index++)
        {
            _states[index] = (StartState(placements[index]), 0, null);
            if (placements[index].DataLayer is { } layer && !activeDataLayers.Contains(layer))
            {
                _absent.Add(index);
            }

            if (IsBarrier(index))
            {
                _raised.Add(index);
            }

            if (IsBarrier(index) || placements[index].StartAsOpened)
            {
                _open.Add(index);
            }
        }

        _entrances = BunkerDoors.All(placements).ToDictionary(entrance => entrance.Main);
    }

    /// <summary>Whether anyone is in the way of a closing door (<see cref="DoorPlacement.StopsClosing"/>); without it nobody is.</summary>
    public Predicate<DoorStop> InTheWay { get; init; } = _ => false;

    /// <summary>Whether a door is in this raid: the map always has it, or its data layer is active, and nothing took it out.</summary>
    /// <param name="index">Door index.</param>
    /// <returns>True when it is.</returns>
    public bool Present(int index) => !_absent.Contains(index) && !_removed.Contains(index);

    /// <summary>Whether a door was taken out of the raid (<see cref="Remove"/>).</summary>
    /// <param name="index">Door index.</param>
    /// <returns>True once it was.</returns>
    public bool Removed(int index) => _removed.Contains(index);

    /// <summary>Takes a door out of the raid for good, with its leaves, its frame and its barricade.</summary>
    /// <param name="index">Door index.</param>
    public void Remove(int index)
    {
        if (!_removed.Add(index))
        {
            return;
        }

        CancelBreach(index);
        CancelHold(index);
        _swings.RemoveAll(swing => swing.Door == index);
        _gone.AddRange([(index, DoorPartKind.Barricade), (index, DoorPartKind.ClosedLeaf), (index, DoorPartKind.OpenLeaf), (index, DoorPartKind.Breakable)]);
    }

    /// <summary>A door's state, its revision and when its animation, or its time open when it closes by itself, ends (null when idle).</summary>
    /// <param name="index">Door index.</param>
    /// <returns>The state.</returns>
    public (DoorState State, int Revision, double? Until) Get(int index) => _states[index];

    /// <summary>
    /// Whether a door's open/close buttons work: not barricaded, locked, without power or a raised barrier. Those of a door
    /// that opens for good when it is unlocked never do.
    /// </summary>
    /// <param name="index">Door index.</param>
    /// <returns>True when a press can open or close it.</returns>
    public bool Usable(int index) =>
        Present(index) && !_raised.Contains(index) && _placements[index] is not { StartAsLocked: true, OpensForGood: true }
        && _states[index].State is { Seal: not (DoorSealState.Sealed or DoorSealState.SealedWithDoorBlocker), Lock: not DoorLockState.Locked, Power: not DoorPowerState.Unpowered };

    /// <summary>
    /// Whether the way through a door is open: a door that opens or closes changes that halfway, while clients see its leaves
    /// on their way. A metro station's barrier is open while it is raised; lowered it opens for every press, whether the
    /// door's state then says opening or closing, and shuts again by itself.
    /// </summary>
    /// <param name="index">Door index.</param>
    /// <returns>False while its leaves are in the way.</returns>
    public bool IsOpen(int index) => _open.Contains(index);

    /// <summary>The parts of doors that went away since the last call: barricades that came off, and leaves from the place they left.</summary>
    /// <returns>The parts; empty when no door changed.</returns>
    public IReadOnlyList<(int Door, DoorPartKind Part)> TakeGone()
    {
        if (_gone.Count == 0)
        {
            return [];
        }

        (int Door, DoorPartKind Part)[] gone = [.. _gone];
        _gone.Clear();
        return gone;
    }

    /// <summary>Whether a door's barricade is up, which nobody gets through, with or without power.</summary>
    /// <param name="index">Door index.</param>
    /// <returns>True until a breach, or power that opens the door, takes it off.</returns>
    public bool Barricaded(int index) => Present(index) && _states[index].State.Seal == DoorSealState.Sealed;

    /// <summary>
    /// Whether a door's breach button works: the door is barricaded by the map and has power. The game files do not say that
    /// it takes power. Only the doors of the launch towers start barricaded without any. They open by themselves once a
    /// generator powers them, and a breach would make the generators pointless. A Door Blocker comes off without power too.
    /// </summary>
    /// <param name="index">Door index.</param>
    /// <returns>True while the barricade is up and the door has power, or while a Door Blocker hangs on it.</returns>
    public bool Breachable(int index) => Barred(index) || (Barricaded(index) && _states[index].State.Power != DoorPowerState.Unpowered);

    /// <summary>Whether a breach of the door is under way.</summary>
    /// <param name="index">Door index.</param>
    /// <returns>True from the breach start until the barricade comes off.</returns>
    public bool Breaching(int index) => _breaches.ContainsKey(index);

    /// <summary>How players hold a door open.</summary>
    /// <param name="index">Door index.</param>
    /// <returns>The hold, or null for a door they press.</returns>
    public HeldDoor? Held(int index) => _placements[index].Held;

    /// <summary>Whether a player holds a door's button to open it.</summary>
    /// <param name="index">Door index.</param>
    /// <returns>True from the press until the door opens.</returns>
    public bool Holding(int index) => _holds.ContainsKey(index);

    /// <summary>Whether it is this player who holds a door's button to open it.</summary>
    /// <param name="index">Door index.</param>
    /// <param name="player">User id of the player.</param>
    /// <returns>True from their press until the door opens.</returns>
    public bool HeldBy(int index, long player) => _holds.TryGetValue(index, out (long Player, double EndsAt) hold) && hold.Player == player;

    /// <summary>
    /// Whether a door's unlock button works: the door is locked, has unlock items and power, no Door Blocker hangs on it, and its room's area does not fire.
    /// Nobody unlocks an entrance of the Hidden Bunker once that opens by itself. Otherwise a key would be taken for a door that
    /// stays shut, or that opens without one.
    /// </summary>
    /// <param name="index">Door index.</param>
    /// <returns>True while the door waits for its unlock items.</returns>
    public bool Unlockable(int index) => Present(index) && _states[index].State.Lock == DoorLockState.Locked && HasUnlock(index) && !_guarded.Contains(index)
        && !_automatic.Contains(index) && !Barred(index) && _states[index].State.Power != DoorPowerState.Unpowered;

    /// <summary>Marks whether a door's room fires its exploit prevention area, which keeps the door from being unlocked.</summary>
    /// <param name="index">Door index.</param>
    /// <param name="firing">Whether the area fires.</param>
    public void SetRoomFiring(int index, bool firing) => Mark(_guarded, index, firing);

    /// <summary>Marks a door as sealed or unsealed by a player-placed door blocker (<see cref="DoorSealState.SealedWithDoorBlocker"/>).</summary>
    /// <param name="index">Door index.</param>
    /// <param name="sealedWithBlocker">True when a blocker is placed on the door; false when it is removed.</param>
    /// <returns>True if the door's seal state changed.</returns>
    public bool SetDoorBlocker(int index, bool sealedWithBlocker)
    {
        if (!Present(index))
        {
            return false;
        }

        (DoorState state, int revision, double? until) = _states[index];
        if (sealedWithBlocker)
        {
            if (state.Seal is DoorSealState.Sealed or DoorSealState.SealedWithDoorBlocker)
            {
                return false;
            }

            _states[index] = (state with { Seal = DoorSealState.SealedWithDoorBlocker }, revision + 1, until);
            return true;
        }

        if (state.Seal != DoorSealState.SealedWithDoorBlocker)
        {
            return false;
        }

        _states[index] = (state with { Seal = DoorSealState.Unsealed }, revision + 1, until);
        return true;
    }

    /// <summary>
    /// Raises or lowers a metro station's barrier. Clients move it themselves with the station's state; it is a door only
    /// while it is down.
    /// </summary>
    /// <param name="index">Door index.</param>
    /// <param name="raised">Whether the barrier is up.</param>
    public void SetRaised(int index, bool raised)
    {
        if (raised == _raised.Contains(index))
        {
            return;
        }

        Mark(_raised, index, raised);
        _swings.RemoveAll(swing => swing.Door == index);
        Place(index, raised);
    }

    private void Mark(HashSet<int> marked, int index, bool mark)
    {
        if (mark ? !marked.Add(index) : !marked.Remove(index))
        {
            return;
        }

        Revise(index);
    }

    // What clients see of a door changed, other than its state.
    private void Revise(int index)
    {
        (DoorState state, int revision, double? until) = Get(index);
        _states[index] = (state, revision + 1, until);
    }

    /// <summary>States of a door's buttons.</summary>
    /// <param name="index">Door index.</param>
    /// <returns>
    /// Open/close: Disabled on unusable doors, Ongoing while a player holds one that is held open, SuccessIdle while the door
    /// moves or stands open until it closes by itself, Idle otherwise. Breach: Idle on
    /// a barricaded door, Ongoing while it is breached, SuccessDisabled once breached (the client plays the
    /// interaction's success ending on that state; Idle or Disabled would end it as failed), Disabled on doors
    /// that never had a barricade or wait for power behind it. Unlock: Idle on a locked door with unlock items, Disabled while its room's area fires,
    /// SuccessDisabled once unlocked (as for the breach), Disabled otherwise.
    /// </returns>
    public DoorButtons Buttons(int index)
    {
        CurrentInteractionState openClose = !Usable(index) ? CurrentInteractionState.Disabled
            : Holding(index) ? CurrentInteractionState.Ongoing
            : _states[index].Until is null ? CurrentInteractionState.Idle
            : CurrentInteractionState.SuccessIdle;
        CurrentInteractionState breach = Breaching(index) ? CurrentInteractionState.Ongoing
            : Breachable(index) ? CurrentInteractionState.Idle
            : _breached.Contains(index) || (_placements[index].StartAsSealed && _states[index].State.Seal != DoorSealState.Sealed) ? CurrentInteractionState.SuccessDisabled
            : CurrentInteractionState.Disabled;
        CurrentInteractionState unlock = Unlockable(index) ? CurrentInteractionState.Idle
            : HasUnlock(index) && _placements[index].StartAsLocked && _states[index].State.Lock == DoorLockState.Unlocked ? CurrentInteractionState.SuccessDisabled
            : CurrentInteractionState.Disabled;

        return new DoorButtons(openClose, breach, unlock);
    }

    /// <summary>Starts opening a closed door, or closing an open one; ignored while it moves, when unusable, and on a door that is held open.</summary>
    /// <param name="index">Door index.</param>
    /// <param name="now">Current time in seconds.</param>
    /// <returns>Whether the press was applied.</returns>
    public bool Press(int index, double now)
    {
        if (Get(index).Until is not null || !Usable(index) || Held(index) is not null)
        {
            return false;
        }

        Move(index, now);
        return true;
    }

    /// <summary>
    /// Starts opening a closed door, or closing an open one, by its own sensor, which works without power as well; ignored while it
    /// moves, and while a Door Blocker hangs on it.
    /// </summary>
    /// <param name="index">Door index.</param>
    /// <param name="now">Current time in seconds.</param>
    public void Turn(int index, double now)
    {
        if (Get(index).Until is null && !Barred(index))
        {
            Move(index, now);
        }
    }

    /// <summary>A player starts to hold a button of a door that is held open; ignored unless the door is closed and nobody else holds it.</summary>
    /// <param name="index">Door index.</param>
    /// <param name="player">User id of the player.</param>
    /// <param name="outside">Whether it is the button outside.</param>
    /// <param name="now">Current time in seconds.</param>
    /// <returns>The hold that started, or null.</returns>
    public DoorHold? StartHold(int index, long player, bool outside, double now)
    {
        if (Held(index) is not { } held || !Usable(index) || Holding(index) || _states[index].State.Open != DoorOpenState.Closed)
        {
            return null;
        }

        DoorHold hold = outside ? held.Exterior : held.Interior;
        _holds[index] = (player, hold.EndsAt(now));
        Revise(index);
        return hold;
    }

    /// <summary>Stops a hold under way; the door stays closed and its buttons are usable again.</summary>
    /// <param name="index">Door index.</param>
    public void CancelHold(int index)
    {
        if (_holds.Remove(index))
        {
            Revise(index);
        }
    }

    /// <summary>
    /// The core of a Harvester starts or stops venting: a door of its shell opens by itself and stays open until the venting is
    /// over. Someone who holds it at the start has done enough.
    /// </summary>
    /// <param name="index">Door index.</param>
    /// <param name="venting">Whether the core vents now.</param>
    public void Vent(int index, bool venting)
    {
        if (venting ? !_vented.Add(index) : !_vented.Remove(index))
        {
            return;
        }

        if (venting)
        {
            _holds.Remove(index);
        }
        else if (Get(index) is { State.Open: DoorOpenState.Open } open)
        {
            // Its time open is over at the next Advance.
            _states[index] = open with { Until = 0 };
        }
    }

    /// <summary>
    /// Whether a door's room is still locked: false once a door that started locked is unlocked (the unlock cleans up
    /// the room's exploit prevention).
    /// </summary>
    /// <param name="index">Door index.</param>
    /// <returns>True until the door is unlocked.</returns>
    public bool RoomLocked(int index) => !(_placements[index].StartAsLocked && _states[index].State.Lock == DoorLockState.Unlocked);

    /// <summary>
    /// Unlocks a locked door with unlock items; its open/close buttons then work (unless it is barricaded or without power). One
    /// that opens for good (<see cref="DoorPlacement.OpensForGood"/>) opens at the next <see cref="Advance"/> instead, and a Storm
    /// Hut's opens then too.
    /// </summary>
    /// <param name="index">Door index.</param>
    /// <returns>Whether the door was unlocked.</returns>
    public bool Unlock(int index)
    {
        if (!Unlockable(index))
        {
            return false;
        }

        if (_entrances.ContainsKey(index))
        {
            UnlockEntrance(index);
        }
        else
        {
            Unlocked(index);
        }

        return true;
    }

    /// <summary>Gives the main door of an entrance of the Hidden Bunker power, which opens the entrance by itself some time later.</summary>
    /// <param name="main">Index of the main door.</param>
    public void PowerEntrance(int main)
    {
        _automatic.Add(main);
        Power(main);
    }

    private void Power(int index)
    {
        (DoorState state, int revision, double? until) = Get(index);
        if (state.Power != DoorPowerState.Powered)
        {
            _states[index] = (state with { Power = DoorPowerState.Powered }, revision + 1, until);
        }
    }

    /// <summary>
    /// Unlocks an entrance of the Hidden Bunker with its secondary doors, which get power too; they all open at the next
    /// <see cref="Advance"/>. The game files do not say how the secondary doors open: they follow the main one here. An
    /// entrance that is unlocked already stays as players left it.
    /// </summary>
    /// <param name="main">Index of its main door.</param>
    public void UnlockEntrance(int main)
    {
        if (_states[main].State.Lock != DoorLockState.Locked)
        {
            return;
        }

        foreach (int index in _entrances[main].Secondary.Prepend(main))
        {
            PowerOpen(index);
        }
    }

    /// <summary>
    /// Gives a door power from a relay or a generator. One that opens with it is unlocked and loses its barricade too, and
    /// opens at the next <see cref="Advance"/>; one that does not keeps both.
    /// </summary>
    /// <param name="index">Door index.</param>
    /// <param name="opens">Whether the door opens by itself when it gets power.</param>
    public void PowerFromRelay(int index, bool opens)
    {
        if (opens)
        {
            PowerOpen(index);
        }
        else
        {
            Power(index);
        }
    }

    private void PowerOpen(int index)
    {
        Power(index);
        Unlocked(index);
        (DoorState state, int revision, double? until) = Get(index);
        if (state.Seal == DoorSealState.Sealed && !Breaching(index))
        {
            _states[index] = (state with { Seal = DoorSealState.Unsealed }, revision + 1, until);
            _gone.Add((index, DoorPartKind.Barricade));
        }

        _opening.Enqueue(index);
    }

    // A door stays unlocked; it keeps its other states, unless its Blueprint opens it now.
    private void Unlocked(int index)
    {
        (DoorState state, int revision, double? until) = Get(index);
        if (state.Lock != DoorLockState.Locked)
        {
            return;
        }

        _states[index] = (state with { Lock = DoorLockState.Unlocked }, revision + 1, until);
        if (_placements[index] is { OpensForGood: true } or { Hut: not null })
        {
            _opening.Enqueue(index);
        }
    }

    /// <summary>Starts breaching a barricaded door; ignored when it is not barricaded or already being breached.</summary>
    /// <param name="index">Door index.</param>
    /// <param name="now">Current time in seconds.</param>
    /// <param name="holdSeconds">How long the player holds the button once the character is lined up.</param>
    /// <returns>Whether the breach started.</returns>
    public bool StartBreach(int index, double now, double holdSeconds = DoorClasses.BreachHoldSeconds)
    {
        if (!Breachable(index) || Breaching(index))
        {
            return false;
        }

        _breaches[index] = now + DoorClasses.BreachAlignmentSeconds + holdSeconds;
        Revise(index);
        return true;
    }

    /// <summary>Stops a breach under way; the barricade stays and the breach button is usable again.</summary>
    /// <param name="index">Door index.</param>
    public void CancelBreach(int index)
    {
        if (_breaches.Remove(index))
        {
            Revise(index);
        }
    }

    // Stops the closing doors that someone is in the way of: each opens again a moment later.
    private void Stop(double now)
    {
        foreach ((int index, (double since, double? reopens)) in _watched.ToArray())
        {
            if (reopens is null && _placements[index].StopsClosing is { } stop && InTheWay(stop))
            {
                _watched[index] = (since, now + DoorClasses.ReopeningDelaySeconds);
            }
        }
    }

    /// <summary>
    /// Completes the animations, breaches and holds that ended, closes the doors that close by themselves and opens those again
    /// that would close on someone.
    /// </summary>
    /// <param name="now">Current time in seconds.</param>
    public void Advance(double now)
    {
        if (_watched.Count > 0)
        {
            Stop(now);
        }

        foreach ((int index, double end) in _breaches.ToArray())
        {
            if (now < end)
            {
                continue;
            }

            _breaches.Remove(index);
            bool barricaded = Barricaded(index);
            (DoorState state, int revision, double? until) = Get(index);
            state = state with { Seal = DoorSealState.Unsealed };
            _states[index] = (state, revision + 1, until);
            _breached.Add(index);
            if (barricaded)
            {
                _gone.Add((index, DoorPartKind.Barricade));
            }

            // A door that was locked or had no power behind a Door Blocker still is and has none.
            if (_placements[index].BreachOpensDoor && state.Open == DoorOpenState.Closed && (barricaded || Usable(index)))
            {
                Move(index, now);
            }
        }

        foreach ((int index, (_, double end)) in _holds.ToArray())
        {
            if (now < end)
            {
                continue;
            }

            _holds.Remove(index);
            _opening.Enqueue(index);
        }

        foreach (int index in _vented)
        {
            _opening.Enqueue(index);
        }

        while (_opening.TryDequeue(out int index))
        {
            if (_states[index].State.Open == DoorOpenState.Closed)
            {
                Move(index, now);
            }
        }

        foreach ((int index, (DoorState state, int revision, double? until)) in _states.ToArray())
        {
            if (until is not { } end || now < end)
            {
                continue;
            }

            if (state.Open == DoorOpenState.Open)
            {
                // Its time open is over.
                if (!_vented.Contains(index))
                {
                    Move(index, now);
                }

                continue;
            }

            bool opened = state.Open == DoorOpenState.Opening;
            _states[index] = (state with { Open = opened ? DoorOpenState.Open : DoorOpenState.Closed }, revision + 1, opened && Held(index) is { } held ? now + held.OpenSeconds : null);
        }

        if (_watched.Count > 0)
        {
            Reopen(now);
        }

        if (_swings.Count > 0)
        {
            Swing(now);
        }
    }

    // Opens the doors again that someone kept from closing, and forgets those that closed.
    private void Reopen(double now)
    {
        foreach ((int index, (double since, double? reopens)) in _watched.ToArray())
        {
            DoorOpenState open = _states[index].State.Open;
            if (reopens is { } at ? now < at : open == DoorOpenState.Closing)
            {
                continue;
            }

            _watched.Remove(index);
            if (reopens is null)
            {
                continue;
            }

            switch (open)
            {
                case DoorOpenState.Closing:
                    TurnBack(index, since, now);
                    break;
                case DoorOpenState.Closed:
                    Move(index, now);
                    break;
            }
        }
    }

    // Lets a closing door open again from where it is, which takes as long as it has been closing.
    private void TurnBack(int index, double since, double now)
    {
        (DoorState state, int revision, double? until) = Get(index);
        double end = now + (now - since);
        _states[index] = (state with { Open = DoorOpenState.Opening }, revision + 1, end);
        _swings.RemoveAll(swing => swing.Door == index);
        if (!IsOpen(index) && until is { } closed)
        {
            _swings.Add((end - ((closed - since) / 2), index, true));
        }
    }

    // Puts the leaves of moving doors at their other place once they are halfway.
    private void Swing(double now)
    {
        foreach ((_, int index, bool open) in _swings.Where(swing => now >= swing.At))
        {
            Place(index, open);
        }

        _swings.RemoveAll(swing => now >= swing.At);
    }

    // Puts a door's leaves where the open or the closed door has them.
    private void Place(int index, bool open)
    {
        if (open ? _open.Add(index) : _open.Remove(index))
        {
            _gone.Add((index, open ? DoorPartKind.ClosedLeaf : DoorPartKind.OpenLeaf));
        }
    }

    private bool HasUnlock(int index) => _placements[index].UnlockItems.Length > 0;

    // Starts a door's opening or closing animation.
    private void Move(int index, double now)
    {
        (DoorState state, int revision, _) = Get(index);
        DoorOpenState next = state.Open == DoorOpenState.Closed ? DoorOpenState.Opening : DoorOpenState.Closing;
        double end = now + (_placements[index].OpeningSeconds ?? (IsBarrier(index) ? BarrierAnimationSeconds : UnknownOpeningSeconds));

        // No door opens with a Door Blocker on it.
        DoorSealState seal = state.Seal == DoorSealState.SealedWithDoorBlocker ? DoorSealState.Unsealed : state.Seal;
        _states[index] = (state with { Open = next, Seal = seal }, revision + 1, end);
        if (IsBarrier(index))
        {
            _swings.Add((now + (BarrierMoveSeconds / 2), index, true));
            _swings.Add((end - (BarrierMoveSeconds / 2), index, false));
            return;
        }

        _swings.Add(((now + end) / 2, index, next == DoorOpenState.Opening));
        if (next == DoorOpenState.Closing && _placements[index].StopsClosing is not null)
        {
            _watched[index] = (now, null);
        }
    }

    private bool IsBarrier(int index) => _placements[index].MetroTag is not null;

    // What the door script applies at BeginPlay from the placed door's start flags.
    private static DoorState StartState(DoorPlacement placement) =>
        DoorState.Start(placement.StartAsOpened, placement.StartAsSealed, placement.StartAsLocked, placement.StartAsPowered);
}
