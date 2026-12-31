using Ares.Common.GameData;
using Ares.Raid.World.Actors;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Onboarding;

/// <summary>
/// The ambush at the barricaded door of a new player's first raid. The client plays it as a film once the player has breached the
/// door, and the film itself tells the server when a blow lands and when the player is robbed. What it tells counts only after
/// the breach, for the blows of the game's film, and once. A while after the breach the door is gone and the way on is free.
/// </summary>
public sealed class OnboardingAmbush
{
    // Two shares this close are the same.
    private const double ShareTolerance = 0.0001;

    private readonly int _door;
    private readonly DoorStates _doors;
    private readonly List<double> _blows = [.. OnboardingClasses.AmbushBlows];
    private double? _breachedAt;
    private bool _asked;
    private bool _robbed;

    private OnboardingAmbush(AmbushDoor design, int door, DoorStates doors)
    {
        Design = design;
        _door = door;
        _doors = doors;
    }

    /// <summary>The door as the map places it.</summary>
    public AmbushDoor Design { get; }

    /// <summary>Whether the door was breached.</summary>
    public bool Breached => _breachedAt is not null;

    /// <summary>The ambush of a raid.</summary>
    /// <param name="map">The raid's map.</param>
    /// <param name="doors">The states of its doors.</param>
    /// <returns>The ambush, or null on a map without one.</returns>
    public static OnboardingAmbush? Of(MapData map, DoorStates doors)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(doors);
        if (map.Onboarding?.Ambush is not { } design)
        {
            return null;
        }

        int door = map.Doors.ToList().FindIndex(placed => placed.Cell == design.Cell && placed.Actor == design.Actor);
        return door < 0 ? null : new OnboardingAmbush(design, door, doors);
    }

    /// <summary>Notes the breach, and opens the way once the film is over. Called after the doors have advanced.</summary>
    /// <param name="now">Current time in seconds.</param>
    public void Advance(double now)
    {
        if (_doors.Removed(_door))
        {
            return;
        }

        if (!Breached && !_doors.Barricaded(_door))
        {
            _breachedAt = now;
        }

        _asked &= Breached || _doors.Breaching(_door);
        if (now >= _breachedAt + Design.Seconds)
        {
            _doors.Remove(_door);
        }
    }

    /// <summary>Takes a blow the client's film tells of.</summary>
    /// <param name="share">The share of the player's health it takes.</param>
    /// <returns>Whether it counts: the door was breached, and the film has a blow of that share that did not land yet.</returns>
    public bool TakeBlow(double share)
    {
        int blow = Breached ? _blows.FindIndex(left => Math.Abs(left - share) < ShareTolerance) : -1;
        if (blow < 0)
        {
            return false;
        }

        _blows.RemoveAt(blow);
        return true;
    }

    /// <summary>
    /// Takes the client's word that the player is being robbed. Its breach can end a moment before the server's, so the word also
    /// counts during the breach, but then nothing is taken unless and until the breach succeeds.
    /// </summary>
    /// <returns>Whether it counts: once, and never before the breach has started.</returns>
    public bool AskRobbery()
    {
        if (_asked || _robbed || !(Breached || _doors.Breaching(_door)))
        {
            return false;
        }

        _asked = true;
        return true;
    }

    /// <summary>Whether the player loses what they carry now.</summary>
    /// <returns>True once, after the breach and the client's word.</returns>
    public bool TakeRobbery()
    {
        if (!_asked || _robbed || !Breached)
        {
            return false;
        }

        _robbed = true;
        return true;
    }
}
