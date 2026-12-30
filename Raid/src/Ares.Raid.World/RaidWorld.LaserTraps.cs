using Ares.Raid.World.Actors;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <content>The laser tripwire traps raiders put down.</content>
public sealed partial class RaidWorld
{
    private readonly List<RaidLaserTrap> _spentLaserTraps = [];

    /// <summary>The laser tripwire traps raiders put down. Used on the game loop only.</summary>
    public WorldLaserTraps LaserTraps { get; }

    /// <summary>Laser traps that finished and spawned their <c>Leaves</c> payload, in order.</summary>
    public IReadOnlyList<RaidLaserTrap> SpentLaserTraps => _spentLaserTraps;

    /// <summary>Places a laser trap in the raid on behalf of a raider.</summary>
    /// <param name="player">The raider placing it.</param>
    /// <param name="definition">The extracted trap definition.</param>
    /// <param name="location">World location in centimetres.</param>
    /// <param name="rotation">World rotation.</param>
    /// <param name="now">Current raid clock time.</param>
    /// <returns>The placed trap.</returns>
    public RaidLaserTrap PutDownLaserTrap(RaidPlayer player, DeployableTrapDefinition definition, Vector3D location, Rotator rotation, double now)
    {
        ArgumentNullException.ThrowIfNull(player);
        return LaserTraps.Place(definition, PlacedBy(player.Id, location), location, rotation, WorldSeconds(now));
    }

    // Handles a laser trap completing its OnDestroy_Server delay: records it and spreads a matching gas cloud if one exists.
    private void SpawnLaserTrapPayload(RaidLaserTrap trap)
    {
        _spentLaserTraps.Add(trap);
        if (GasClouds.Of(trap.Trap.Leaves) is { } cloud)
        {
            Gas.Spread(cloud, trap.Location, trap.Since);
        }
    }
}
