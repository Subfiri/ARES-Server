using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A Door Blocker that hangs on a door. Nobody takes it back: whoever wants through breaches the door.</summary>
/// <param name="Index">Its index among the raid's Door Blockers.</param>
/// <param name="Door">Index of the door.</param>
/// <param name="Blocker">What it is.</param>
/// <param name="Owner">Who put it up, as they were then.</param>
/// <param name="Location">Where it hangs, in world centimetres.</param>
/// <param name="Rotation">How it hangs.</param>
public sealed record RaidDoorBlocker(int Index, int Door, DoorBlockerDefinition Blocker, RoundShooter Owner, Vector3D Location, Rotator Rotation) : IPutDown
{
    /// <inheritdoc />
    public bool Gone { get; init; }

    /// <inheritdoc />
    public BunkerInteraction? TakingBack => null;

    /// <inheritdoc />
    public Vector3D Prompt => default;

    /// <inheritdoc />
    public CurrentInteractionState Interaction => CurrentInteractionState.Disabled;

    /// <inheritdoc />
    public TakeBackHold? Hold => null;
}

/// <summary>
/// The Door Blockers raiders put up in a raid. Each hangs for as long as its door is barred (<see cref="DoorStates.Barred"/>). Used on
/// the game loop only.
/// </summary>
/// <param name="doors">The raid's doors.</param>
public sealed class WorldDoorBlockers(DoorStates doors)
{
    private readonly List<RaidDoorBlocker> _blockers = [];
    private readonly List<int> _live = [];

    /// <summary>Every Door Blocker of the raid by index, also those that are gone.</summary>
    public IReadOnlyList<RaidDoorBlocker> All => _blockers;

    /// <summary>Indices of those that hang, oldest first.</summary>
    public IReadOnlyList<int> Live => _live;

    /// <summary>A raider puts a Door Blocker up.</summary>
    /// <param name="owner">The raider.</param>
    /// <param name="blocker">What it is.</param>
    /// <param name="door">Index of the door.</param>
    /// <param name="place">Where it hangs.</param>
    /// <returns>The blocker; null when the door takes none any more.</returns>
    public RaidDoorBlocker? Place(RoundShooter owner, DoorBlockerDefinition blocker, int door, DeployPlacement place)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(blocker);

        // One whose door was breached a moment ago may still wait for its end.
        Advance();
        if (!doors.Bar(door))
        {
            return null;
        }

        RaidDoorBlocker placed = new(_blockers.Count, door, blocker, owner, place.Location, place.Rotation);
        _blockers.Add(placed);
        _live.Add(placed.Index);
        return placed;
    }

    /// <summary>Takes the blockers away whose doors are not barred any more.</summary>
    public void Advance()
    {
        if (_live.Count == 0)
        {
            return;
        }

        foreach (int index in _live.Where(index => !doors.Barred(_blockers[index].Door)))
        {
            _blockers[index] = _blockers[index] with { Gone = true };
        }

        _live.RemoveAll(index => _blockers[index].Gone);
    }
}
