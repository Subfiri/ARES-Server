using Ares.Raid.World.Actors;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <content>The timed explosive mines raiders put down.</content>
public sealed partial class RaidWorld
{
    private const double TimedMineClearance = 5;

    /// <summary>The timed explosive mines raiders put down. Used on the game loop only.</summary>
    public WorldTimedMines TimedMines { get; }

    // Places a timed explosive mine on behalf of a raider.
    internal RaidTimedMine PutDownTimedMine(RaidPlayer player, DeployableTrapDefinition trap, DeployPlacement place, double now) =>
        TimedMines.Place(trap, PlacedBy(player.Id, place.Location), place.Location, place.Rotation, WorldSeconds(now));

    // What a timed mine does to those around it when its fuse expires or it is detonated.
    private void BurstTimedMine(RaidTimedMine mine)
    {
        Vector3D up = mine.Rotation.Rotate(new Vector3D(0, 0, 1));
        Vector3D origin = new(
            mine.Location.X + (up.X * TimedMineClearance),
            mine.Location.Y + (up.Y * TimedMineClearance),
            mine.Location.Z + (up.Z * TimedMineClearance));
        JumpMineBurst burst = mine.BurstEffect;
        if (burst.Blast is { Damage: { } damage } blast)
        {
            Hurt(mine.Owner, mine.Trap.TechnicalName, origin, blast.Area, damage, blast.HurtsOwner, itemUseId: mine.ItemUseId);
        }

        if (burst.Blast is { Effects.Count: > 0 } shock)
        {
            Stun(mine.Owner.Id, origin, shock);
        }

        if (burst.Push is { } push)
        {
            Shove(mine.Owner.Id, origin, push, GameData.Mines.PushesThroughWalls);
        }

        if (GasClouds.Of(burst.Leaves) is { } cloud)
        {
            Gas.Spread(cloud, origin, mine.Since);
        }
    }
}
