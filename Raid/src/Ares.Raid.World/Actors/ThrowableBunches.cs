using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>A throwable as clients see it.</summary>
/// <param name="Phase">What it does now.</param>
/// <param name="Location">Where it is, in world centimetres.</param>
/// <param name="Velocity">Its velocity, in centimetres per second.</param>
internal readonly record struct ThrowableState(ThrowablePhase Phase, Vector3D Location, Vector3D Velocity);

/// <summary>What clients are sent about the throwables raiders throw (<see cref="WorldThrowables"/>).</summary>
/// <param name="replication">Replication context.</param>
/// <param name="state">The raid's actors.</param>
internal sealed class ThrowableBunches(ReplicationContext replication, WorldState state) : ISpawnedActors<ThrowableState>
{
    // Static ids of the class default: past those of the mines (0x3DF801).
    private const ulong PackageGuid = 0x3E0801;
    private const ulong ArchetypeGuid = 0x3E0803;

    // Dynamic ids: past those of the mines (0x3F000000) and gas clouds (0x3F800000).
    private const ulong FirstGuid = 0x3FC00000;
    private const ulong GuidStride = 8;

    private static readonly ObjectExports s_exports = BuildExports();

    /// <summary>The actor id of a throwable.</summary>
    /// <param name="index">Index of the throwable.</param>
    /// <returns>Its dynamic id.</returns>
    public static ulong Guid(int index) => FirstGuid + (GuidStride * (ulong)index);

    /// <inheritdoc />
    public IReadOnlyList<ChannelBunch> ExportBunches() => [Bunches.Exports(s_exports, [ArchetypeGuid])];

    /// <inheritdoc />
    public ChannelBunch OpenBunch(int actor, int channel, int sequence, ThrowableState current)
    {
        _ = state;
        ActorContentBlock content = replication.Encode(JumpMines.ActorClass, new Dictionary<string, object?>
        {
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            [PropertyNames.ReplicatedMovement] = Movement(current),
            [PropertyNames.Role] = (ulong)NetRole.Authority,
        });
        return new ActorInitialization(new ActorSpawn(Guid(actor), ArchetypeGuid, 0, current.Location, default), null, [content]).ToBunch(channel, sequence, []);
    }

    /// <inheritdoc />
    public ChannelBunch? UpdateBunch(int actor, int channel, ThrowableState shown, ThrowableState current)
    {
        _ = actor;
        if (current.Phase == ThrowablePhase.Detonated)
        {
            return Bunches.Actor(channel, replication.Calls().Call(
                JumpMines.ActorClass,
                JumpMines.Destroy,
                new Dictionary<string, object?> { [PropertyNames.DestructionTriggerType] = JumpMines.Burst },
                RpcDirection.Multicast));
        }

        if (current.Phase != shown.Phase)
        {
            return Bunches.Actor(channel, replication.Encode(JumpMines.ActorClass, new Dictionary<string, object?>
            {
                [PropertyNames.ReplicatedMovement] = Movement(current),
            }));
        }

        return null;
    }

    private static RepMovement Movement(ThrowableState current) =>
        new(current.Location, default) { LinearVelocity = current.Velocity, RepPhysics = true };

    private static ObjectExports BuildExports()
    {
        string path = JumpMines.ActorClass;
        int dot = path.LastIndexOf('.');
        return new ObjectExports([
            new StaticObjectExport(PackageGuid, 0, path[..dot], 0, false),
            new StaticObjectExport(ArchetypeGuid, PackageGuid, $"Default__{path[(dot + 1)..]}", 0, false),
        ]);
    }
}
