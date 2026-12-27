using System.Collections.Immutable;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A power station in one raid as clients see it.</summary>
/// <param name="Drops">Number of carried objects inserted so far.</param>
/// <param name="ChangedAt">Server world time of the last drop; 0 before any.</param>
/// <param name="Hold">The player inserting a carried object now, or null.</param>
/// <param name="Hatch">Its hatch: shut once every slot is filled.</param>
public readonly record struct PowerStationState(int Drops = 0, double ChangedAt = 0, BunkerHold? Hold = null, SupplyHatchState Hatch = SupplyHatchState.Start)
{
    /// <summary>Whether every slot of the station is filled.</summary>
    /// <param name="slots">Total slots on the station.</param>
    public bool Full(int slots) => Drops >= slots;

    /// <summary>State of the drop interaction: usable until every slot is filled.</summary>
    /// <param name="slots">Total slots on the station.</param>
    public CurrentInteractionState Interaction(int slots) =>
        Full(slots) ? CurrentInteractionState.SuccessDisabled
        : Hold is not null ? CurrentInteractionState.Ongoing
        : CurrentInteractionState.Idle;
}

/// <summary>
/// The power stations of one raid, shared by its connections. A player who carries an accepted object (fuel cell or field
/// crate) puts it into a station's drop box, taking it out of their hands. Once every slot of the station is filled, it
/// gives power to its doors. Whether the official game does that at the last drop or only when the hatch has shut isn't
/// known; here it is at the drop.
/// </summary>
public sealed class PowerStationStates
{
    private readonly ImmutableArray<PowerStation> _stations;
    private readonly DoorStates _doors;
    private readonly Func<long, int, bool> _take;
    private readonly (int Door, bool Opens)[][] _powered;
    private readonly bool[] _present;
    private readonly PowerStationState[] _states;

    private PowerStationStates(ImmutableArray<PowerStation> stations, bool[] present, (int Door, bool Opens)[][] powered, DoorStates doors, Func<long, int, bool> take)
    {
        _stations = stations;
        _present = present;
        _powered = powered;
        _doors = doors;
        _take = take;
        _states = new PowerStationState[stations.Length];
    }

    /// <summary>The power stations of a raid.</summary>
    /// <param name="stations">The map's power stations.</param>
    /// <param name="placements">The map's doors, by index.</param>
    /// <param name="doors">The raid's doors.</param>
    /// <param name="activeDataLayers">Names of the raid's active data layers.</param>
    /// <param name="take">Takes the carried object a station asks for out of a player's hands; false when they no longer carry it.</param>
    /// <returns>The stations, or null when the raid has none.</returns>
    public static PowerStationStates? Of(ImmutableArray<PowerStation> stations, ImmutableArray<DoorPlacement> placements, DoorStates doors,
        IReadOnlyCollection<string> activeDataLayers, Func<long, int, bool> take)
    {
        ArgumentNullException.ThrowIfNull(doors);
        ArgumentNullException.ThrowIfNull(activeDataLayers);
        ArgumentNullException.ThrowIfNull(take);
        bool[] present = [.. stations.Select(station => station.DataLayer is not { } layer || activeDataLayers.Contains(layer))];
        return present.Contains(true)
            ? new PowerStationStates(stations, present, [.. stations.Select(station => PoweredDoors.Of(station.Actor, station.Doors, placements))], doors, take)
            : null;
    }

    /// <summary>Number of power stations the map has.</summary>
    public int Count => _states.Length;

    /// <summary>Number of stations whose slots are all filled.</summary>
    public int Powered => Enumerable.Range(0, _states.Length).Count(index => _states[index].Full(_stations[index].Slots));

    /// <summary>A station's state.</summary>
    public PowerStationState Get(int station) => _states[station];

    /// <summary>What the map says about a station.</summary>
    public PowerStation Design(int station) => _stations[station];

    /// <summary>Whether a station is in this raid.</summary>
    public bool Present(int station) => _present[station];

    /// <summary>A player starts inserting a carried object into a station.</summary>
    public bool Hold(int station, long player, double at)
    {
        if (!Present(station) || _states[station].Hold is not null || _states[station].Interaction(_stations[station].Slots) != CurrentInteractionState.Idle)
        {
            return false;
        }

        _states[station] = _states[station] with { Hold = new BunkerHold(player, at) };
        return true;
    }

    /// <summary>A player lets go of a station before the insert succeeded.</summary>
    public bool Release(long player)
    {
        int station = Array.FindIndex(_states, state => state.Hold?.Player == player);
        if (station < 0)
        {
            return false;
        }

        _states[station] = _states[station] with { Hold = null };
        return true;
    }

    /// <summary>Completes inserts whose interaction finished and powers doors once a station is full.</summary>
    public void Advance(double world)
    {
        for (int station = 0; station < _states.Length; station++)
        {
            PowerStationState state = _states[station];
            if (state.Hatch == SupplyHatchState.MovingToEnd && world >= state.ChangedAt + _stations[station].HatchSeconds)
            {
                _states[station] = state with { Hatch = SupplyHatchState.End };
                continue;
            }

            if (state.Hold is not { } hold || world < _stations[station].Box.Interaction.EndsAt(hold.PressedAt))
            {
                continue;
            }

            if (!_take(hold.Player, station))
            {
                _states[station] = state with { Hold = null };
                continue;
            }

            int drops = state.Drops + 1;
            if (drops < _stations[station].Slots)
            {
                _states[station] = new PowerStationState(drops, world);
                continue;
            }

            _states[station] = new PowerStationState(drops, world, Hatch: SupplyHatchState.MovingToEnd);

            foreach ((int door, bool opens) in _powered[station])
            {
                _doors.PowerFromRelay(door, opens);
            }
        }
    }
}
