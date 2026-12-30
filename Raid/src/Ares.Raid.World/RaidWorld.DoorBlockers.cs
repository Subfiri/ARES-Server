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
        double? maxHealth = null)
    {
        RaidDoorBlocker? placed = DoorBlockers.Place(definition, owner, door, location, rotation, WorldSeconds(Clock()), maxHealth);
        if (placed is not null && door >= 0 && door < Doors.Doors.Count)
        {
            _ = DoorStates.SetDoorBlocker(door, sealedWithBlocker: true);
        }

        return placed;
    }

    /// <summary>Deals damage to the specified door blocker if it has bounded health.</summary>
    public bool HitDoorBlocker(int index, double damage)
    {
        bool applied = DoorBlockers.Hit(index, damage, WorldSeconds(Clock()));
        if (!applied || index < 0 || index >= DoorBlockers.All.Count)
        {
            return applied;
        }

        int door = DoorBlockers.All[index].Door;
        if (!DoorBlockers.IsBlocked(door) && door >= 0 && door < Doors.Doors.Count)
        {
            _ = DoorStates.SetDoorBlocker(door, sealedWithBlocker: false);
        }

        return applied;
    }

    /// <summary>Removes the active door blocker on the specified door, if any.</summary>
    public bool RemoveDoorBlockerAtDoor(int door)
    {
        bool removed = DoorBlockers.RemoveAtDoor(door, WorldSeconds(Clock()));
        if (removed && door >= 0 && door < Doors.Doors.Count)
        {
            _ = DoorStates.SetDoorBlocker(door, sealedWithBlocker: false);
        }

        return removed;
    }
}
