using Ares.Raid.World.Actors;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World;

/// <content>The throwables raiders throw in a raid.</content>
public sealed partial class RaidWorld
{
    /// <summary>The throwables thrown in the raid. Used on the game loop only.</summary>
    private WorldThrowables Throwables { get; }

    /// <summary>Raised when a throwable detonates in the raid.</summary>
    public event Action<RaidThrowable>? ThrowableDetonated;

    /// <summary>Throws an item on behalf of a raider.</summary>
    /// <param name="player">The raider throwing it.</param>
    /// <param name="spec">The throwable's flight and fuse parameters.</param>
    /// <param name="origin">Where it leaves the raider, in world centimetres.</param>
    /// <param name="velocity">Initial velocity, in centimetres per second.</param>
    /// <param name="now">Raid clock time.</param>
    /// <returns>The thrown item.</returns>
    public RaidThrowable ThrowItem(RaidPlayer player, ThrowableSpec spec, Vector3D origin, Vector3D velocity, double now)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(spec);
        return Throwables.Throw(PlacedBy(player.Id, origin), spec, origin, velocity, WorldSeconds(now));
    }

    private void Detonate(RaidThrowable throwable) => ThrowableDetonated?.Invoke(throwable);
}
