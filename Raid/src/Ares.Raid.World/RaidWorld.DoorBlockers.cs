using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World;

/// <content>Player-placed door blockers in the raid.</content>
public sealed partial class RaidWorld
{
    /// <summary>The raid's placed door blockers. Used on the game loop only.</summary>
    public WorldDoorBlockers DoorBlockers { get; }

    /// <summary>Whether the specified door currently has an active door blocker.</summary>
    public bool IsDoorBlocked(int door) => DoorBlockers.IsBlocked(door);

    /// <summary>Places a door blocker on the specified door, returning null if that door is already blocked.</summary>
    public RaidDoorBlocker? PlaceDoorBlocker(
        DoorBlockerDefinition definition,
        RoundShooter owner,
        int door,
        Vector3D location,
        Rotator rotation,
        double? maxHealth = null) =>
        DoorBlockers.Place(definition, owner, door, location, rotation, WorldSeconds(Clock()), maxHealth);

    /// <summary>Deals damage to the specified door blocker if it has bounded health.</summary>
    public bool HitDoorBlocker(int index, double damage) =>
        DoorBlockers.Hit(index, damage, WorldSeconds(Clock()));

    /// <summary>Removes a door blocker by index, unblocking its door.</summary>
    public bool RemoveDoorBlocker(int index) =>
        DoorBlockers.Remove(index, WorldSeconds(Clock()));

    /// <summary>Removes the active door blocker on the specified door, if any.</summary>
    public bool RemoveDoorBlockerAtDoor(int door) =>
        DoorBlockers.RemoveAtDoor(door, WorldSeconds(Clock()));
}
