using Ares.Common.Maps;
using Ares.Raid.World.Collision;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The doors aboard the Frigate that open by themselves for raiders near them. One that waits for weak points stays shut until
/// all of those are destroyed (<see cref="DestroyWeakPoint"/>). Most show that they have no power, which nothing aboard gives
/// them, and open all the same. Some stay open for good; the others close once nobody is near them or in their way any more.
/// The gate to the cargo hold opens for good once it has power, whoever is near it. Advance them once the ship has come down.
/// </summary>
public sealed class FrigateDoors : IArrivalParts
{
    private readonly FrigateDoor[] _doors;
    private readonly HashSet<string>[] _weakPoints;
    private readonly Dictionary<string, int> _byActor;
    private readonly DoorStates _states;

    // The revision of each door that was shown last.
    private readonly int[] _shown;
    private readonly Predicate<TriggerBox> _raiderIn;
    private readonly Predicate<DoorStop> _inTheWay;

    /// <summary>The doors of a raid's ship, all as its level has them.</summary>
    /// <param name="doors">The doors, with their places in the world.</param>
    /// <param name="raiderIn">Whether a living raider touches a box.</param>
    /// <param name="inTheWay">Whether anyone keeps a door from closing.</param>
    public FrigateDoors(IEnumerable<FrigateDoor> doors, Predicate<TriggerBox> raiderIn, Predicate<DoorStop> inTheWay)
    {
        _doors = [.. doors];
        _raiderIn = raiderIn ?? throw new ArgumentNullException(nameof(raiderIn));
        _inTheWay = inTheWay ?? throw new ArgumentNullException(nameof(inTheWay));
        _weakPoints = [.. _doors.Select(door => door.WeakPoints.ToHashSet(StringComparer.Ordinal))];
        _byActor = _doors.Index().ToDictionary(door => door.Item.Door.Actor, door => door.Index, StringComparer.Ordinal);
        _states = new DoorStates([.. _doors.Select(door => door.Door)], []) { InTheWay = inTheWay };
        _shown = [.. _doors.Select((_, index) => _states.Get(index).Revision)];
    }

    /// <summary>Called with the actor's name and the new state of each door that changed.</summary>
    public Action<string, DoorState> Show { get; init; } = (_, _) => { };

    /// <summary>Whether the actor of that name has power, asked for the doors that open with it.</summary>
    public Predicate<string> HasPower { get; init; } = _ => false;

    /// <summary>Finds a door.</summary>
    /// <param name="actor">Its actor's name.</param>
    /// <returns>Its index, or null for another actor.</returns>
    public int? Find(string actor) => _byActor.TryGetValue(actor, out int index) ? index : null;

    /// <summary>What a door shows, and a number that changes with it.</summary>
    /// <param name="index">Its index.</param>
    /// <returns>The state and the number.</returns>
    public (DoorState State, int Revision) Get(int index)
    {
        (DoorState state, int revision, _) = _states.Get(index);
        return (state, revision);
    }

    /// <summary>Whether a part of a door is there now.</summary>
    /// <param name="index">The door's index.</param>
    /// <param name="kind">The part.</param>
    /// <returns>Whether it is: its leaves are where the shut or the open door has them.</returns>
    public bool Stands(int index, DoorPartKind kind) => kind switch
    {
        DoorPartKind.Barricade => _states.Barricaded(index),
        DoorPartKind.OpenLeaf => _states.IsOpen(index),
        _ => !_states.IsOpen(index),
    };

    /// <summary>The parts of doors that went away since the last call.</summary>
    /// <returns>The parts; empty when nothing changed.</returns>
    public IReadOnlyList<(int Index, DoorPartKind Kind)> TakeGone() => _states.TakeGone();

    /// <summary>A weak point is destroyed: a door that waited for it alone reacts from now on.</summary>
    /// <param name="actor">Its actor's name; one that no door waits for is ignored.</param>
    public void DestroyWeakPoint(string actor)
    {
        foreach (HashSet<string> left in _weakPoints)
        {
            left.Remove(actor);
        }
    }

    /// <summary>Opens the doors with a raider near them, closes the others and moves on those on their way.</summary>
    /// <param name="now">Current time in seconds.</param>
    public void Advance(double now)
    {
        if (!double.IsFinite(now))
        {
            return;
        }

        for (int index = 0; index < _doors.Length; index++)
        {
            (DoorState state, _, double? until) = _states.Get(index);
            if (_doors[index].OpensWithPower)
            {
                if (state.Power != DoorPowerState.Powered && HasPower(_doors[index].Door.Actor))
                {
                    _states.PowerFromRelay(index, opens: true);
                }

                continue;
            }

            if (until is null && Wanted(index, state.Open == DoorOpenState.Open) != (state.Open == DoorOpenState.Open))
            {
                _states.Turn(index, now);
            }
        }

        _states.Advance(now);
        for (int index = 0; index < _doors.Length; index++)
        {
            (DoorState state, int revision, _) = _states.Get(index);
            if (revision == _shown[index])
            {
                continue;
            }

            _shown[index] = revision;
            Show(_doors[index].Door.Actor, state);
        }
    }

    // Whether a door should be open. One that closed on someone in its way would open again at once, over and over.
    private bool Wanted(int index, bool open) =>
        (open && _doors[index].StaysOpen) || (_weakPoints[index].Count == 0 && _doors[index].Sensors.Any(box => _raiderIn(box)))
        || (open && _doors[index].Door.StopsClosing is { } stop && _inTheWay(stop));
}
