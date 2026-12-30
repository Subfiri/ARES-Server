using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>A hole in the clouds as clients see it.</summary>
/// <param name="OpenedAt">World time it opened, in seconds.</param>
internal readonly record struct OpenCloudHole(double OpenedAt);

/// <summary>
/// What clients are sent about the hole the Frigate leaves in the clouds (<see cref="CloudHole"/>): one actor. From the time
/// it opened each client works out how far it is open, and plays its sound and shake only when that was just now.
/// </summary>
internal sealed class CloudHoleBunches : ISpawnedActors<OpenCloudHole>
{
    private const ulong FirstExportGuid = 0x3E3001;
    private const ulong Guid = 0x39000000;

    private readonly ReplicationContext _replication;
    private readonly CloudHole _hole;
    private readonly ObjectExports _exports;
    private readonly ulong _archetype;

    /// <summary>Names the actor's class default.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="hole">The hole.</param>
    public CloudHoleBunches(ReplicationContext replication, CloudHole hole)
    {
        _replication = replication;
        _hole = hole;
        NamedExports exports = new(FirstExportGuid);
        _archetype = exports.AddClassDefault(hole.Actor);
        _exports = exports.Build();
    }

    /// <inheritdoc />
    public IReadOnlyList<ChannelBunch> ExportBunches() => [Bunches.Exports(_exports, [_archetype])];

    /// <inheritdoc />
    public ChannelBunch OpenBunch(int actor, int channel, int sequence, OpenCloudHole state) => Actor(channel, state).Open(sequence);

    /// <summary>The actor of a hole.</summary>
    /// <param name="channel">Channel index.</param>
    /// <param name="state">The hole.</param>
    /// <returns>The world actor.</returns>
    internal SpawnedWorldActor Actor(int channel, OpenCloudHole state) =>
        new(channel, Guid, _archetype, [],
        [
            _replication.Encode(ClassPaths.ReplicatedCloudDispersionActor, new Dictionary<string, object?>
            {
                [PropertyNames.Role] = (ulong)NetRole.Authority,
                [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
                [PropertyNames.StartTimestamp] = (float)state.OpenedAt,
                [PropertyNames.GrowthFrame] = new Rotator(0, _hole.Yaw, 0),
            }),
        ])
        {
            Location = _hole.Location,
        };

    /// <inheritdoc />
    public ChannelBunch? UpdateBunch(int actor, int channel, OpenCloudHole shown, OpenCloudHole state) => null;
}
