using Ares.Raid.World.Replication;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>What clients are sent about ground an ARC set on fire (see <see cref="ArcFirePatches"/> and <see cref="ArcScorches"/>).</summary>
public static class ArcFirePatchBunches
{
    /// <summary>Names the class default a fire spawns from.</summary>
    /// <param name="look">What the fire is to clients.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch ExportBunch(ArcFireLook look)
    {
        ArgumentNullException.ThrowIfNull(look);
        int split = look.ArchetypePath.LastIndexOf('.');
        return Bunches.Exports(new ObjectExports(
        [
            new StaticObjectExport(look.PackageGuid, 0, look.ArchetypePath[..split], 0, false),
            new StaticObjectExport(look.Archetype, look.PackageGuid, look.ArchetypePath[(split + 1)..], 0, false),
        ]), [look.Archetype]);
    }

    /// <summary>Opens a fire's channel where it is.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="fire">The fire.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <param name="named">Whether the client has the ARC that left it, so a patch can name it.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch OpenBunch(ReplicationContext replication, WorldArcFire fire, int channel, int sequence, bool named)
    {
        ArgumentNullException.ThrowIfNull(replication);
        ArgumentNullException.ThrowIfNull(fire);
        Dictionary<string, object?> values = new()
        {
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            [PropertyNames.Role] = (ulong)NetRole.Authority,
        };
        if (fire.Look.IsWorldItem)
        {
            values[PropertyNames.ReplicatedMovement] = new RepMovement(fire.Location, fire.Rotation);
            values[PropertyNames.MyRepCollisionEnabled] = ArcFirePatches.CollisionEnabled;
            if (named)
            {
                values[PropertyNames.Instigator] = fire.Arc.Guid;
            }
        }

        ActorContentBlock actor = replication.Encode(fire.Look.ActorClass, values, new Dictionary<ulong, string> { [fire.Arc.Guid] = Arcs.ActorClass });
        return new ActorInitialization(new ActorSpawn(fire.Guid, fire.Look.Archetype, 0, fire.Location, fire.Rotation), null, [actor]).ToBunch(channel, sequence, []);
    }

    /// <summary>Tells a client of one flame.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="fire">The fire.</param>
    /// <param name="flame">Index of the flame.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch FlameBunch(ReplicationContext replication, WorldArcFire fire, int flame, int channel)
    {
        ArgumentNullException.ThrowIfNull(replication);
        ArgumentNullException.ThrowIfNull(fire);
        return Bunches.Actor(channel, replication.Calls().Call(fire.Look.ActorClass, fire.Look.AddFlame, fire.Parameters(flame), RpcDirection.Multicast));
    }

    /// <summary>Tells a client that a patch burned out, right before its channel closes.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch EndBunch(ReplicationContext replication, int channel)
    {
        ArgumentNullException.ThrowIfNull(replication);
        return Bunches.Actor(channel, replication.Calls().Call(ArcFirePatches.ActorClass, FunctionNames.MulticastDestroyReason,
            new Dictionary<string, object?> { [PropertyNames.DestructionTriggerType] = ArcFirePatches.BurnedOut }, RpcDirection.Multicast));
    }
}
