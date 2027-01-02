using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// What clients are sent about a shell of an ARC's mortar (see <see cref="ArcShells"/>), and about a missile that finds its target
/// by itself (<see cref="ArcHomingMissiles"/>), which is a world item too but has another component.
/// </summary>
public static class ArcShellBunches
{
    // How far before and behind the point it hit a shell's last stretch is told to go, in centimetres.
    private const double LastStretch = 50;

    /// <summary>Names a shell's projectile component. Send it just before the open, whose content already refers to it.</summary>
    /// <param name="shell">The shell.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch ComponentExportBunch(WorldMissile shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        ObjectExports exports = new([
            new DynamicActorExport(shell.Guid),
            shell.Kind == MissileKind.Homing
                ? new StableSubobjectExport(shell.Prediction, shell.Guid, ArcHomingMissiles.MovementComponent, ArcHomingMissiles.MovementExportChecksum)
                : new StableSubobjectExport(shell.Prediction, shell.Guid, ArcShells.ProjectileComponent, ArcShells.ProjectileExportChecksum),
        ]);
        return Bunches.Exports(exports, [shell.Prediction]);
    }

    /// <summary>Opens a shell's channel: spawns it where it is and gives its projectile component what the client flies it by.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="shell">The shell.</param>
    /// <param name="archetype">Static id of its class default.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <param name="named">Whether the client has the ARC that fired it, so the shell can name it.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch OpenBunch(ReplicationContext replication, WorldMissile shell, ulong archetype, int channel, int sequence, bool named)
    {
        ArgumentNullException.ThrowIfNull(replication);
        ArgumentNullException.ThrowIfNull(shell);
        Dictionary<string, object?> values = new()
        {
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            [PropertyNames.ReplicatedMovement] = Movement(shell),
            [PropertyNames.Role] = (ulong)NetRole.Authority,
        };
        if (shell.Kind != MissileKind.Homing)
        {
            values[PropertyNames.MyRepCollisionEnabled] = ArcShells.CollisionEnabled;
        }

        if (named)
        {
            values[PropertyNames.Instigator] = shell.Arc.Guid;
        }

        ActorContentBlock actor = replication.Encode(ArcShells.ActorClass, values, new Dictionary<ulong, string> { [shell.Arc.Guid] = Arcs.ActorClass });
        ActorSpawn spawn = new(shell.Guid, archetype, 0, shell.Location, Heading(shell.Velocity))
        {
            Velocity = shell.Velocity == default ? null : shell.Velocity,
        };

        // A client that gets it in flight flies it on from here, so the component has the velocity it has now.
        return new ActorInitialization(spawn, null, [actor])
        {
            Components = [new StableSubobjectContent(shell.Prediction, shell.Kind == MissileKind.Homing ? Homing(shell) : ArcShells.Launch(shell.Velocity))],
        }.ToBunch(channel, sequence, []);
    }

    /// <summary>A shell's movement now.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="shell">The shell.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch MovementBunch(ReplicationContext replication, WorldMissile shell, int channel)
    {
        ArgumentNullException.ThrowIfNull(replication);
        ArgumentNullException.ThrowIfNull(shell);
        ActorContentBlock actor = replication.Encode(ArcShells.ActorClass, new Dictionary<string, object?> { [PropertyNames.ReplicatedMovement] = Movement(shell) });
        return shell.Kind != MissileKind.Homing ? Bunches.Actor(channel, actor) : Bunches.Actor(channel, writer =>
        {
            actor.Write(writer);
            new StableSubobjectContent(shell.Prediction, Homing(shell)).Write(writer);
        });
    }

    /// <summary>Tells a client what a shell hit, for it to show the explosion there.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="shell">The shell, exploded.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch HitBunch(ReplicationContext replication, WorldMissile shell, int channel)
    {
        ArgumentNullException.ThrowIfNull(shell);
        return HitBunch(replication, shell.Location, shell.HitNormal, channel);
    }

    /// <summary>Tells a client where a world item that flew hit something, for it to show what comes of that.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="at">Where, in world centimetres.</param>
    /// <param name="normal">The normal of what it hit (unit).</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch HitBunch(ReplicationContext replication, Vector3D at, Vector3D normal, int channel)
    {
        ArgumentNullException.ThrowIfNull(replication);
        HitResult hit = new()
        {
            BlockingHit = true,
            Time = 0.5f,
            Location = at,
            ImpactPoint = at,
            Normal = normal,
            ImpactNormal = normal,
            TraceStart = new Vector3D(at.X + (normal.X * LastStretch), at.Y + (normal.Y * LastStretch), at.Z + (normal.Z * LastStretch)),
            TraceEnd = new Vector3D(at.X - (normal.X * LastStretch), at.Y - (normal.Y * LastStretch), at.Z - (normal.Z * LastStretch)),
        };
        return Bunches.Actor(channel, replication.Calls().Call(ArcShells.ActorClass, ArcShells.Hit, new Dictionary<string, object?> { [PropertyNames.Impact] = hit }, RpcDirection.Multicast));
    }

    private static ActorContentBlock Homing(WorldMissile missile) => ArcHomingMissiles.Movement(missile.MaxSpeed, missile.MovedAt);

    private static RepMovement Movement(WorldMissile shell) => new(shell.Location, Heading(shell.Velocity)) { LinearVelocity = shell.Velocity };

    // A shell points the way it flies.
    private static Rotator Heading(Vector3D velocity) => new(
        Math.Atan2(velocity.Z, Math.Sqrt((velocity.X * velocity.X) + (velocity.Y * velocity.Y))) * 180 / Math.PI,
        Math.Atan2(velocity.Y, velocity.X) * 180 / Math.PI,
        0);
}
