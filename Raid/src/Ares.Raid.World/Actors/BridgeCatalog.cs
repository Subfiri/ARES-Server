using Ares.Common.GameData;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The map's bridges that move as clients get them, by bridge index (<see cref="BridgeDevices.Bridges"/>). The map places them:
/// a bridge is named by its map path, and its channel opens with where it is. Its levers are <see cref="Levers"/>.
/// </summary>
public sealed class BridgeCatalog : IPlacedDevices<PlatformState>
{
    private readonly ReplicationContext _replication;
    private readonly BridgeDevices _devices;
    private readonly ObjectExports _exports;
    private readonly ulong[] _actors;

    private BridgeCatalog(ReplicationContext replication, MapPaths paths, BridgeDevices devices)
    {
        _replication = replication;
        _devices = devices;
        _actors = [.. devices.Bridges.Select(entry => paths.MapObject(paths.Level(entry.Bridge.Cell), entry.Bridge.Actor))];
        Levers = new BridgeLeverCatalog(replication, paths, devices);
        _exports = paths.Exports();
    }

    /// <summary>The bridges of a map.</summary>
    /// <param name="replication">Replication context (knows the bridges' state enum).</param>
    /// <param name="paths">Map path ids.</param>
    /// <param name="map">The map's data.</param>
    /// <returns>The bridges, or null on a map without any that move.</returns>
    public static BridgeCatalog? Of(ReplicationContext replication, MapPaths paths, MapData map)
    {
        ArgumentNullException.ThrowIfNull(replication);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(map);
        return map.Bridges.IsEmpty ? null : new BridgeCatalog(replication, paths, new BridgeDevices(map.Bridges));
    }

    /// <summary>The levers that move them.</summary>
    public BridgeLeverCatalog Levers { get; }

    /// <summary>Level that places a bridge.</summary>
    /// <param name="bridge">Bridge index.</param>
    /// <returns>The level.</returns>
    public string Cell(int bridge) => _devices.Bridges[bridge].Bridge.Cell;

    /// <inheritdoc />
    public IReadOnlyList<ChannelBunch> ExportBunches(int device) => [Bunches.Exports(_exports, [_actors[device]])];

    /// <inheritdoc />
    public ChannelBunch OpenBunch(int device, int channel, int sequence, PlatformState state)
    {
        Dictionary<string, object?> values = state.Values();
        values[PropertyNames.Role] = (ulong)NetRole.Authority;
        values[PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy;
        return new StaticActorInitialization(new StaticActorReference(_actors[device]), [_replication.Encode(MovableBridgeClasses.BridgeClass, values)]).ToBunch(channel, sequence);
    }

    /// <inheritdoc />
    public ChannelBunch UpdateBunch(int device, int channel, PlatformState previous, PlatformState state) =>
        Bunches.Actor(channel, _replication.Encode(MovableBridgeClasses.BridgeClass, state.Values()).Write);
}

/// <summary>
/// The levers of the map's bridges as clients get them, by lever index (<see cref="BridgeDevices.Levers"/>). A lever and its
/// interaction are named by their map paths, and its channel opens with its state.
/// </summary>
public sealed class BridgeLeverCatalog : IPlacedDevices<BridgeLeverState>
{
    private readonly ReplicationContext _replication;
    private readonly BridgeDevices _devices;
    private readonly ObjectExports _exports;
    private readonly ulong[] _actors;
    private readonly ulong[] _interactions;
    private readonly Dictionary<ulong, int> _byInteraction;

    internal BridgeLeverCatalog(ReplicationContext replication, MapPaths paths, BridgeDevices devices)
    {
        _replication = replication;
        _devices = devices;
        _actors = [.. devices.Levers.Select(entry => paths.MapObject(paths.Level(entry.Lever.Cell), entry.Lever.Actor))];
        _interactions = [.. _actors.Select(actor => paths.MapObject(actor, PowerCircuitClasses.InteractionComponent))];
        _byInteraction = _interactions.Index().ToDictionary(entry => entry.Item, entry => entry.Index);
        _exports = paths.Exports();
    }

    /// <summary>Level that places a lever.</summary>
    /// <param name="lever">Lever index.</param>
    /// <returns>The level.</returns>
    public string Cell(int lever) => _devices.Levers[lever].Lever.Cell;

    /// <summary>Id of a lever's interaction.</summary>
    /// <param name="lever">Lever index.</param>
    /// <returns>The id.</returns>
    public ulong Interaction(int lever) => _interactions[lever];

    /// <summary>The lever an interaction id belongs to.</summary>
    /// <param name="interaction">Interaction id.</param>
    /// <returns>The lever, or null when it is none of a lever.</returns>
    public int? Find(ulong interaction) => _byInteraction.TryGetValue(interaction, out int lever) ? lever : null;

    /// <inheritdoc />
    public IReadOnlyList<ChannelBunch> ExportBunches(int device) => [Bunches.Exports(_exports, [_interactions[device]])];

    /// <inheritdoc />
    public ChannelBunch OpenBunch(int device, int channel, int sequence, BridgeLeverState state)
    {
        Dictionary<string, object?> values = Values(state);
        values[PropertyNames.Role] = (ulong)NetRole.Authority;
        values[PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy;
        return new StaticActorInitialization(new StaticActorReference(_actors[device]), [_replication.Encode(MovableBridgeClasses.LeverClass, values)])
        {
            Components = [InteractionContent(device, state)],
        }.ToBunch(channel, sequence);
    }

    /// <inheritdoc />
    public ChannelBunch UpdateBunch(int device, int channel, BridgeLeverState previous, BridgeLeverState state) => Bunches.Actor(channel, writer =>
    {
        if (previous.Engaged != state.Engaged)
        {
            _replication.Encode(MovableBridgeClasses.LeverClass, Values(state)).Write(writer);
        }

        InteractionContent(device, state).Write(writer);
    });

    private static Dictionary<string, object?> Values(BridgeLeverState state) => new() { [PropertyNames.SwitchEngaged] = state.Engaged };

    // The state of the interaction, and the start of a hold while it runs.
    private StaticSubobjectContent InteractionContent(int device, BridgeLeverState state)
    {
        BunkerInteraction shared = _devices.Levers[device].Lever.Interaction;
        Dictionary<string, object?> values = new() { [PropertyNames.CurrentInteractionState] = (ulong)state.Interaction };
        if (state.Hold is { } hold && shared.HoldSeconds > 0)
        {
            values[PropertyNames.InteractionServerHoldStartedTime] = shared.HoldStartsAt(hold.PressedAt);
        }

        return new StaticSubobjectContent(_interactions[device], _replication.Encode(ClassPaths.StandardInteractionComponent, values));
    }
}
