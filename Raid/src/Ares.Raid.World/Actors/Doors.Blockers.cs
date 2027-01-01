using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <content>
/// Doors raiders barred with a Door Blocker. Such a door stays shut for everybody, with a key or a sensor too, until somebody breaches
/// it. Whatever opens doors without a raider at them, such as power that reaches one, takes the blocker off.
/// </content>
public sealed partial class DoorStates
{
    // The doors whose last barricade or blocker was breached, for the breach to end well on clients.
    private readonly HashSet<int> _breached = [];

    // The doors that were barred again after somebody had breached them.
    private readonly HashSet<int> _barredAgain = [];

    /// <summary>Whether nobody had breached a door before its latest breach.</summary>
    /// <param name="index">Door index.</param>
    /// <returns>False for one that got a Door Blocker after a breach.</returns>
    public bool FirstBreach(int index) => !_barredAgain.Contains(index);

    /// <summary>Whether a Door Blocker hangs on a door.</summary>
    /// <param name="index">Door index.</param>
    /// <returns>True until it is breached, or the door opens by itself.</returns>
    public bool Barred(int index) => Present(index) && _states[index].State.Seal == DoorSealState.SealedWithDoorBlocker;

    /// <summary>Where a Door Blocker can hang on a door now.</summary>
    /// <param name="index">Door index.</param>
    /// <returns>Its two places; null for a door that is open, sealed already, or that no blocker fits.</returns>
    public DoorBlockerPlaces? BlockerPlaces(int index) => Present(index) && !_raised.Contains(index) && Held(index) is null
        && _states[index].State is { Seal: DoorSealState.Unsealed, Open: DoorOpenState.Closed or DoorOpenState.Closing }
            ? _placements[index].BlockerPlaces
            : null;

    /// <summary>Hangs a Door Blocker on a door. One that is still closing closes.</summary>
    /// <param name="index">Door index.</param>
    /// <returns>Whether it holds.</returns>
    public bool Bar(int index)
    {
        if (BlockerPlaces(index) is null)
        {
            return false;
        }

        _watched.Remove(index);
        if (_breached.Remove(index))
        {
            _barredAgain.Add(index);
        }

        (DoorState state, int revision, double? until) = Get(index);
        _states[index] = (state with { Seal = DoorSealState.SealedWithDoorBlocker }, revision + 1, until);
        return true;
    }
}
