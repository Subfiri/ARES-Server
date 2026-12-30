using Ares.Raid.World.Actors;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World;

/// <content>The remote flare traps raiders put down.</content>
public sealed partial class RaidWorld
{
    /// <summary>The remote flare traps raiders put down. Used on the game loop only.</summary>
    public WorldRemoteFlareTraps RemoteFlareTraps { get; }

    /// <summary>Places a remote flare trap in the raid on behalf of a raider.</summary>
    /// <param name="player">The raider placing it.</param>
    /// <param name="definition">The extracted trap definition.</param>
    /// <param name="location">World location in centimetres.</param>
    /// <param name="rotation">World rotation.</param>
    /// <param name="now">Current raid clock time.</param>
    /// <returns>The placed trap.</returns>
    public RaidRemoteFlareTrap PlaceRemoteFlareTrap(
        RaidPlayer player,
        DeployableTrapDefinition definition,
        Vector3D location,
        Rotator rotation,
        double now)
    {
        ArgumentNullException.ThrowIfNull(player);
        return RemoteFlareTraps.Place(definition, PlacedBy(player.Id, location), location, rotation, WorldSeconds(now));
    }

    /// <summary>Triggers a standing remote flare trap on behalf of its owner.</summary>
    /// <param name="player">The raider triggering it.</param>
    /// <param name="index">Index of the trap.</param>
    /// <param name="now">Current raid clock time.</param>
    /// <returns>Whether the trap began detonating.</returns>
    public bool TriggerRemoteFlareTrap(RaidPlayer player, int index, double now)
    {
        ArgumentNullException.ThrowIfNull(player);
        return RemoteFlareTraps.RemoteTrigger(index, player.Id, WorldSeconds(now));
    }

    /// <summary>Disarms a standing remote flare trap.</summary>
    /// <param name="index">Index of the trap.</param>
    /// <param name="now">Current raid clock time.</param>
    /// <returns>Whether the trap was disarmed.</returns>
    public bool DisarmRemoteFlareTrap(int index, double now) =>
        RemoteFlareTraps.Disarm(index, WorldSeconds(now));

    /// <summary>Applies damage to a standing or disarmed remote flare trap.</summary>
    /// <param name="index">Index of the trap.</param>
    /// <param name="damage">Damage amount.</param>
    /// <param name="by">User id of the attacker.</param>
    /// <param name="now">Current raid clock time.</param>
    /// <returns>Whether the trap took the damage.</returns>
    public bool HitRemoteFlareTrap(int index, double damage, long by, double now) =>
        RemoteFlareTraps.Hit(index, damage, by, WorldSeconds(now));

    // Fires a flare from the trap's location once its OnDetonationStart delay finishes.
    private void DetonateRemoteFlareTrap(RaidRemoteFlareTrap trap) =>
        _ = Flares.Fire(trap.Owner.Id, trap.Owner.Pawn, trap.Location, Clock());
}
