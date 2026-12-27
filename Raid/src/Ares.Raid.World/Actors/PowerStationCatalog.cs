using System.Collections.Immutable;
using Ares.Common.GameData;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The map's power stations as clients get them. Single-slot stations replicate <c>APowerStation</c> (<c>HatchState</c>,
/// <c>Activations</c>); multi-slot stations replicate <c>AMultiPowerStation</c> (<c>Drops</c>, <c>StateChangeTimeStamp</c>).
/// </summary>
public sealed class PowerStationCatalog : IPlacedDevices<PowerStationState>
{
    private const ulong FirstExportGuid = 0x3DA001;

    private readonly ReplicationContext _replication;
    private readonly ImmutableArray<PowerStation> _stations;
    private readonly ObjectExports _placed;
    private readonly ObjectExports _meshExports;
    private readonly ulong[] _actors;
    private readonly ulong[][] _boxes;
    private readonly ulong[] _meshes;
    private readonly ulong[] _interactions;
    private readonly Dictionary<ulong, int> _byInteraction = [];

    private PowerStationCatalog(ReplicationContext replication, MapPaths paths, ImmutableArray<PowerStation> stations)
    {
        _replication = replication;
        _stations = stations;
        _actors = [.. stations.Select(station => paths.MapObject(paths.Level(station.Cell), station.Actor))];
        _boxes =
        [
            .. stations.Select((station, index) =>
                Enumerable.Range(0, station.Slots).Select(slot => paths.MapObject(_actors[index], PowerStationClasses.BoxName(station, slot))).ToArray()),
        ];
        _interactions = [.. _actors.Select(actor => paths.MapObject(actor, PowerStationClasses.BoxInteraction))];
        for (int index = 0; index < _interactions.Length; index++)
        {
            _byInteraction[_interactions[index]] = index;
        }

        _placed = paths.Exports();
        NamedExports meshes = new(FirstExportGuid);
        _meshes = [.. stations.Select(station => meshes.Add(station.Box.Mesh))];
        _meshExports = meshes.Build();
    }

    /// <summary>The power stations of a map, or null on a map without any.</summary>
    public static PowerStationCatalog? Of(ReplicationContext replication, MapPaths paths, MapData map)
    {
        ArgumentNullException.ThrowIfNull(replication);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(map);
        return map.PowerStations.IsEmpty ? null : new PowerStationCatalog(replication, paths, map.PowerStations);
    }

    /// <summary>Level that places a station.</summary>
    public string Cell(int station) => _stations[station].Cell;

    /// <summary>The station an interaction id belongs to, or null.</summary>
    public int? Find(ulong interaction) => _byInteraction.TryGetValue(interaction, out int station) ? station : null;

    /// <inheritdoc />
    public IReadOnlyList<ChannelBunch> ExportBunches(int device) =>
        [Bunches.Exports(_placed, [.. _boxes[device], _interactions[device]]), Bunches.Exports(_meshExports, [_meshes[device]])];

    /// <inheritdoc />
    public ChannelBunch OpenBunch(int device, int channel, int sequence, PowerStationState state)
    {
        PowerStation station = _stations[device];
        Dictionary<string, object?> values = Values(station, state);
        values[PropertyNames.Role] = (ulong)NetRole.Authority;
        values[PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy;
        return new StaticActorInitialization(new StaticActorReference(_actors[device]), [_replication.Encode(station.Blueprint, values)])
        {
            Components = [.. Components(device, null, state)],
        }.ToBunch(channel, sequence);
    }

    /// <inheritdoc />
    public ChannelBunch UpdateBunch(int device, int channel, PowerStationState previous, PowerStationState state)
    {
        PowerStation station = _stations[device];
        ActorContentBlock? actor = previous.Drops == state.Drops && previous.Hatch == state.Hatch ? null : _replication.Encode(station.Blueprint, Values(station, state));
        StaticSubobjectContent[] components = [.. Components(device, previous, state)];
        return Bunches.Actor(channel, writer =>
        {
            actor?.Write(writer);
            Array.ForEach(components, component => component.Write(writer));
        });
    }

    private static Dictionary<string, object?> Values(PowerStation station, PowerStationState state) => station.IsMulti
        ? new Dictionary<string, object?>
        {
            [PropertyNames.Drops] = state.Drops,
            [PropertyNames.StateChangeTimeStamp] = state.ChangedAt,
        }
        : new Dictionary<string, object?>
        {
            [PropertyNames.HatchState] = (ulong)state.Hatch,
            [PropertyNames.Activations] = state.Drops,
        };

    private IEnumerable<StaticSubobjectContent> Components(int device, PowerStationState? previous, PowerStationState state)
    {
        int already = previous?.Drops ?? 0;
        for (int slot = already; slot < Math.Min(state.Drops, _boxes[device].Length); slot++)
        {
            ulong mesh = _meshes[device];
            yield return new StaticSubobjectContent(_boxes[device][slot], _replication.Encode(DropBoxClasses.ComponentClass,
                new Dictionary<string, object?> { [PropertyNames.DroppedMesh] = mesh },
                new Dictionary<ulong, string> { [mesh] = CollisionObjectClasses.StaticMesh }));
        }

        BunkerInteraction shared = _stations[device].Box.Interaction;
        Dictionary<string, object?> values = new() { [PropertyNames.CurrentInteractionState] = (ulong)state.Interaction(_stations[device].Slots) };
        if (state.Hold is { } hold && shared.HoldSeconds > 0)
        {
            values[PropertyNames.InteractionServerHoldStartedTime] = shared.HoldStartsAt(hold.PressedAt);
        }

        yield return new StaticSubobjectContent(_interactions[device], _replication.Encode(MultiProbeClasses.InteractionClass, values));
    }
}
