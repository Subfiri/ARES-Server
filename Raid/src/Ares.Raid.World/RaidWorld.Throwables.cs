using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <content>The throwables raiders throw in a raid.</content>
public sealed partial class RaidWorld
{
    private const double ThrowSpeed = 1800;
    private const double ThrowUpwardBoost = 180;
    private const double ThrowForwardOffset = 50;

    /// <summary>The throwables thrown in the raid. Used on the game loop only.</summary>
    internal WorldThrowables Throwables { get; }

    /// <summary>What clients are sent about the throwables.</summary>
    internal ThrowableBunches ThrowableBunches { get; }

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

    internal void ThrowFromPlayer(RaidPlayer player, ThrowableSpec spec, CameraView? view, double now)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(spec);
        Vector3D baseOrigin = view?.From ?? (player.Motion?.Motion.Position is { } pos ? pos with { Z = pos.Z + EyeHeight } : player.Spawn.Location);
        Vector3D aimDir = view is { } looks
            ? looks.Aim.Rotate(new Vector3D(1, 0, 0))
            : new Vector3D(1, 0, 0);
        double len = Math.Sqrt((aimDir.X * aimDir.X) + (aimDir.Y * aimDir.Y) + (aimDir.Z * aimDir.Z));
        Vector3D dir = len > 1e-6 ? new Vector3D(aimDir.X / len, aimDir.Y / len, aimDir.Z / len) : new Vector3D(1, 0, 0);
        Vector3D origin = new(baseOrigin.X + (dir.X * ThrowForwardOffset), baseOrigin.Y + (dir.Y * ThrowForwardOffset), baseOrigin.Z + (dir.Z * ThrowForwardOffset));
        Vector3D velocity = new(dir.X * ThrowSpeed, dir.Y * ThrowSpeed, (dir.Z * ThrowSpeed) + ThrowUpwardBoost);
        _ = ThrowItem(player, spec, origin, velocity, now);
    }

    private void Detonate(RaidThrowable throwable)
    {
        if (throwable.Spec.Damage > 0 && throwable.Spec.BlastRadius > 0)
        {
            Hurt(
                throwable.Owner,
                throwable.Spec.TechnicalName,
                throwable.Location,
                new BlastArea(string.Empty, throwable.Spec.BlastRadius, [], Occluded: true),
                new ArcAttackDamage(ArcDamageType.Explosive, throwable.Spec.Damage),
                hurtsOwner: true);
        }

        ThrowableDetonated?.Invoke(throwable);
    }
}
