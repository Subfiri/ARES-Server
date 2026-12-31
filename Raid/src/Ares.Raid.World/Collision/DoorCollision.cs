using System.Collections;
using System.Collections.Frozen;
using Ares.Common.Maps;
using Ares.Raid.World.Actors;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Collision;

/// <summary>
/// Which parts of the map's doors are there right now: the boards and bars of a barricade only while its door is barricaded,
/// and each leaf either where it is closed or where it is open (<see cref="DoorStates.IsOpen"/>). The door's state is asked for
/// when a query of the <see cref="CollisionWorld"/> gets to such a part, so a change counts at once and no other query pays
/// for it. The bridges that move are such parts too: one is where it lies flat or where it stands upright, and nowhere on its
/// way (<see cref="BridgeStates"/>). A lift is the same, down or up (<see cref="LiftStates"/>). So are the walls of ice, which are in the way whole, with their upper part or not at all
/// (<see cref="IceBlockerStates"/>). The door new players are robbed at goes with all its parts, and what blocks the way behind
/// it goes with it: the game moves that out of the way instead, up to where nobody gets.
/// </summary>
public sealed class DoorCollision
{
    // The door of a part that the raid has no state of, a puzzle's: never barricaded, and always closed. A bridge without a
    // state stays as the map places it: flat. So does a lift: down. A wall of ice without one stays whole.
    private const int Unknown = -1;

    private readonly FrozenDictionary<int, (int Door, DoorPartKind Kind)> _parts;
    private readonly ILookup<(int Door, DoorPartKind Kind), int> _placements;
    private readonly DoorStates _states;
    private readonly BridgeStates? _bridges;
    private readonly IceBlockerStates? _walls;
    private readonly LiftStates? _lifts;

    // Which placements are parts of doors: asked for every body near a moving shape, where a dictionary would be slow.
    private readonly BitArray _isPart;

    /// <summary>Finds the doors of the map's door parts, its bridges that move, its walls of ice and its lifts.</summary>
    /// <param name="map">The map's collision.</param>
    /// <param name="doors">The map's doors, by index.</param>
    /// <param name="states">Their states in the raid.</param>
    /// <param name="bridges">The raid's bridges that move, or null when it has none. The door of a bridge's part is then the group it moves with.</param>
    /// <param name="walls">The raid's walls of ice, or null when it has none. The door of a wall's part is then the wall.</param>
    /// <param name="lifts">The raid's lifts, or null when it has none. The door of a lift's part is then the lift.</param>
    /// <param name="ambush">The door new players are robbed at, or null in every other raid. What blocks the way behind it is then part of it.</param>
    public DoorCollision(MapCollision map, IReadOnlyList<DoorPlacement> doors, DoorStates states, BridgeStates? bridges = null, IceBlockerStates? walls = null,
        LiftStates? lifts = null, AmbushDoor? ambush = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(doors);
        _states = states ?? throw new ArgumentNullException(nameof(states));
        _bridges = bridges;
        _walls = walls;
        _lifts = lifts;
        Dictionary<(string Cell, string Actor), int> indexes = doors.Index().ToDictionary(door => (door.Item.Cell, door.Item.Actor), door => door.Index);
        if (ambush is not null && indexes.TryGetValue((ambush.Cell, ambush.Actor), out int ambushDoor))
        {
            indexes[(ambush.Cell, ambush.Blocker)] = ambushDoor;
        }

        Dictionary<(string Cell, string Actor), int> ice = Enumerable.Range(0, walls?.Count ?? 0).ToDictionary(wall => (walls!.Design(wall).Cell, walls.Design(wall).Actor));
        _parts = map.DoorParts.ToFrozenDictionary(part => part.Placement, part =>
        {
            (string Cell, string Actor) actor = (map.Cells[map.Placements[part.Placement].CellIndex].PackageName, part.Door);
            return (part.Kind switch
            {
                DoorPartKind.FlatBridge or DoorPartKind.RaisedBridge => Group(actor.Cell, actor.Actor),
                DoorPartKind.WholeIceWall or DoorPartKind.HalfIceWall => ice.GetValueOrDefault(actor, Unknown),
                DoorPartKind.LoweredLift or DoorPartKind.RaisedLift => lifts?.Find(actor.Cell, actor.Actor) ?? Unknown,
                _ => indexes.GetValueOrDefault(actor, Unknown),
            }, part.Kind);
        });
        _placements = _parts.ToLookup(part => part.Value, part => part.Key);
        _isPart = new BitArray(map.Placements.Length);
        foreach (DoorPart part in map.DoorParts)
        {
            _isPart[part.Placement] = true;
        }

        return;

        int Group(string cell, string actor) => bridges?.Devices.Find(cell, actor) is { } bridge ? bridges.Devices.Bridges[bridge].Group : Unknown;
    }

    /// <summary>
    /// The placed bodies that went away since the last call, by index in <see cref="MapCollision.Placements"/>: barricades
    /// that came off, leaves, bridges and lifts that moved, and walls of ice that broke. What rested on them has to fall.
    /// </summary>
    /// <returns>The placements; empty when nothing changed.</returns>
    public IReadOnlyList<int> TakeGone()
    {
        IReadOnlyList<(int Door, DoorPartKind Kind)> parts = _states.TakeGone();
        IReadOnlyList<(int Group, DoorPartKind Place)> bridges = _bridges?.TakeGone() ?? [];
        IReadOnlyList<(int Wall, DoorPartKind Part)> walls = _walls?.TakeGone() ?? [];
        IReadOnlyList<(int Lift, DoorPartKind Place)> lifts = _lifts?.TakeGone() ?? [];
        return parts.Count + bridges.Count + walls.Count + lifts.Count == 0
            ? []
            : [.. parts.Concat(bridges).Concat(walls).Concat(lifts).SelectMany(part => _placements[part])];
    }

    /// <summary>The placed bodies a wall of ice blocks with while it has some state, whether or not it has that now.</summary>
    /// <param name="wall">Index of the wall.</param>
    /// <param name="collision">What of it is in the way in that state.</param>
    /// <returns>The placements, by index in <see cref="MapCollision.Placements"/>.</returns>
    public IReadOnlyList<int> Wall(int wall, IceBlockerCollision collision) => collision switch
    {
        IceBlockerCollision.Full => [.. _placements[(wall, DoorPartKind.WholeIceWall)]],
        IceBlockerCollision.Half => [.. _placements[(wall, DoorPartKind.HalfIceWall)]],
        _ => [],
    };

    /// <summary>Whether a placed body is there: true for everything but the parts of doors.</summary>
    /// <param name="placement">Index in <see cref="MapCollision.Placements"/>.</param>
    /// <returns>
    /// False for the barricade of a door that is not barricaded, for a leaf, a bridge or a lift that is not at that place of its
    /// two, for a part of a wall of ice that does not block with it, and for all of a door that was taken out of the raid.
    /// </returns>
    public bool Stands(int placement)
    {
        if (!_isPart[placement])
        {
            return true;
        }

        (int Door, DoorPartKind Kind) part = _parts[placement];
        bool known = part.Door != Unknown;
        return part.Kind switch
        {
            DoorPartKind.Barricade => known && _states.Barricaded(part.Door),
            DoorPartKind.OpenLeaf => known && _states.IsOpen(part.Door) && !_states.Removed(part.Door),
            DoorPartKind.Breakable => !known || !_states.Removed(part.Door),
            DoorPartKind.FlatBridge => !known || _bridges!.IsFlat(part.Door),
            DoorPartKind.RaisedBridge => known && _bridges!.IsRaised(part.Door),
            DoorPartKind.WholeIceWall => !known || _walls!.View(part.Door).Collision == IceBlockerCollision.Full,
            DoorPartKind.HalfIceWall => known && _walls!.View(part.Door).Collision == IceBlockerCollision.Half,
            DoorPartKind.LoweredLift => !known || _lifts!.IsLowered(part.Door),
            DoorPartKind.RaisedLift => known && _lifts!.IsRaised(part.Door),
            _ => !known || !(_states.IsOpen(part.Door) || _states.Removed(part.Door)),
        };
    }

    /// <summary>Whether a placed body is part of a lift.</summary>
    /// <param name="placement">Index in <see cref="MapCollision.Placements"/>.</param>
    /// <returns>True when the placement is a lowered or raised lift part.</returns>
    public bool IsLift(int placement) =>
        placement >= 0 && placement < _isPart.Length && _isPart[placement]
        && _parts[placement].Kind is DoorPartKind.LoweredLift or DoorPartKind.RaisedLift;
}
