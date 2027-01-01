using Ares.Raid.World.Replication;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>What tells clients on which parts of an ARC a stun shows (<see cref="ArcHealthService"/>).</summary>
internal static class ArcStunCalls
{
    /// <summary>The name of the component inside its ARC.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The export record.</returns>
    public static StableSubobjectExport Export(WorldArc arc) => new(arc.HealthService, arc.Guid, ArcHealthService.ComponentName, ArcHealthService.ExportChecksum);

    /// <summary>The calls that tell clients which parts a stun shows on, or no longer does.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="arc">The ARC.</param>
    /// <param name="message">The parts.</param>
    /// <returns>The component's content, one call per part.</returns>
    public static IEnumerable<StableSubobjectContent> Contents(ReplicationContext replication, WorldArc arc, ArcPartStunMessage message)
    {
        RpcCodec calls = replication.Calls();
        return message.Parts.Select(part => new StableSubobjectContent(arc.HealthService,
            calls.Call(ArcHealthService.ComponentClass, ArcHealthService.PartStunChanged, ArcHealthService.PartStun(part, message.Stunned), RpcDirection.Multicast)));
    }
}
