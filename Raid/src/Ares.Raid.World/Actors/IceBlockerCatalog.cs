using System.Collections.Immutable;
using Ares.Common.GameData;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The map's walls of ice as clients get them, by wall index. The map places them: a wall is named by its map path, and its
/// channel opens with how it looks and what of it is in the way, without which clients let everybody through.
/// </summary>
public sealed class IceBlockerCatalog : IPlacedDevices<IceBlockerView>
{
    private readonly ReplicationContext _replication;
    private readonly ObjectExports _exports;
    private readonly ImmutableArray<IceBlocker> _walls;
    private readonly ulong[] _actors;

    private IceBlockerCatalog(ReplicationContext replication, MapPaths paths, ImmutableArray<IceBlocker> walls)
    {
        _replication = replication;
        _walls = walls;
        _actors = [.. walls.Select(wall => paths.MapObject(paths.Level(wall.Cell), wall.Actor))];
        _exports = paths.Exports();
    }

    /// <summary>The walls of a map.</summary>
    /// <param name="replication">Replication context (knows the walls' enums).</param>
    /// <param name="paths">Map path ids.</param>
    /// <param name="map">The map's data.</param>
    /// <returns>The walls, or null on a map without any.</returns>
    public static IceBlockerCatalog? Of(ReplicationContext replication, MapPaths paths, MapData map)
    {
        ArgumentNullException.ThrowIfNull(replication);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(map);
        return map.IceBlockers.IsEmpty ? null : new IceBlockerCatalog(replication, paths, map.IceBlockers);
    }

    /// <summary>Level that places a wall.</summary>
    /// <param name="wall">Its index.</param>
    /// <returns>The level.</returns>
    public string Cell(int wall) => _walls[wall].Cell;

    /// <summary>Network id of a wall.</summary>
    /// <param name="wall">Its index.</param>
    /// <returns>The id.</returns>
    public ulong Actor(int wall) => _actors[wall];

    /// <summary>The wall a network id belongs to.</summary>
    /// <param name="actor">The id.</param>
    /// <returns>Its index, or null when it is none.</returns>
    public int? Find(ulong actor) => Array.IndexOf(_actors, actor) is >= 0 and var wall ? wall : null;

    /// <inheritdoc />
    public IReadOnlyList<ChannelBunch> ExportBunches(int device) => [Bunches.Exports(_exports, [_actors[device]])];

    /// <inheritdoc />
    public ChannelBunch OpenBunch(int device, int channel, int sequence, IceBlockerView state)
    {
        Dictionary<string, object?> values = Values(state);
        values[PropertyNames.Role] = (ulong)NetRole.Authority;
        values[PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy;
        return new StaticActorInitialization(new StaticActorReference(_actors[device]), [_replication.Encode(IceBlockerClasses.ActorClass, values)]).ToBunch(channel, sequence);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Clients play the fire, the melting and the healing when they are told of a change of its health, and the breaking only
    /// when the last change they know of broke it: that goes before the state.
    /// </remarks>
    public ChannelBunch UpdateBunch(int device, int channel, IceBlockerView previous, IceBlockerView state)
    {
        ActorContentBlock values = _replication.Encode(IceBlockerClasses.ActorClass, Values(state));
        return previous.Health.Equals(state.Health)
            ? Bunches.Actor(channel, values)
            : Bunches.Actor(channel, _replication.Calls().Call(IceBlockerClasses.ActorClass, FunctionNames.MulticastOnHealthChanged, new Dictionary<string, object?>
            {
                [PropertyNames.CurrentHealth] = state.Health,
                [PropertyNames.PreviousHealth] = previous.Health,
                [PropertyNames.HealthChangeType] = (ulong)state.Change,
            }, RpcDirection.Multicast), values);
    }

    private static Dictionary<string, object?> Values(IceBlockerView state) => new()
    {
        [PropertyNames.CurrentIceBlockerState] = (ulong)state.State,
        [PropertyNames.CurrentCollisionBlockerType] = (ulong)state.Collision,
        [PropertyNames.CurrentIceCracksProgress] = state.Cracks,
        [PropertyNames.CurrentIceMeltingProgress] = state.Melting,
    };
}
