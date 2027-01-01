using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <content>The Door Blockers raiders bar doors with.</content>
public sealed partial class RaidWorld
{
    /// <summary>The Door Blockers raiders put up. Used on the game loop only.</summary>
    public WorldDoorBlockers DoorBlockers { get; }

    /// <summary>What clients are sent about the Door Blockers.</summary>
    public DoorBlockerBunches DoorBlockerBunches { get; }

    // Hangs up a Door Blocker a raider put on a door. Of two raiders who finish on the same tick the first one's holds.
    internal void PutDown(RaidPlayer player, PlacedDoorBlocker placed)
    {
        if (Doors.ByActor(placed.Door) is { } door)
        {
            _ = DoorBlockers.Place(PlacedBy(player.Id, placed.Place.Location), placed.Blocker, door.Index, placed.Place);
        }
    }

    // Where a Door Blocker can hang on a door the client names; null for another object or a door that takes none now.
    private DoorBlockerPlaces? BlockerPlacesOn(ulong actor) => Doors.ByActor(actor) is { Breach: not 0 } door ? DoorStates.BlockerPlaces(door.Index) : null;
}
