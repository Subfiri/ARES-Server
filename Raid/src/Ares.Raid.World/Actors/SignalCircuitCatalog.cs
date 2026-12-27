using Ares.Common.GameData;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The devices of the map's signal drop zone circuits as clients get them. Both drop zones and relays replicate state
/// through their <c>USignalComponent</c>; drop zones also carry <c>DropzoneComponent</c> and <c>InteractionComponent</c>.
/// </summary>
public sealed class SignalCircuitCatalog : IPlacedDevices<SignalDevice>
{
    private const ulong FirstExportGuid = 0x3DA801;

    private readonly ReplicationContext _replication;
    private readonly SignalCircuitDevices _devices;
    private readonly ObjectExports _placed;
    private readonly ObjectExports _meshExports;
    private readonly ulong[] _actors;
    private readonly ulong[] _signals;
    private readonly ulong[] _boxes;
    private readonly ulong[] _meshes;
    private readonly ulong[] _interactions;
    private readonly Dictionary<ulong, int> _byInteraction;

    private SignalCircuitCatalog(ReplicationContext replication, MapPaths paths, SignalCircuitDevices devices)
    {
        _replication = replication;
        _devices = devices;
        _actors = [.. Enumerable.Range(0, devices.Count).Select(devices.Placed).Select(placed => paths.MapObject(paths.Level(placed.Cell), placed.Actor))];
        _signals = [.. _actors.Select(actor => paths.MapObject(actor, SignalCircuitClasses.SignalComponent))];
        _boxes = [.. _actors.Take(devices.Dropzones).Select(actor => paths.MapObject(actor, SignalCircuitClasses.BoxComponent))];
        _interactions = [.. _actors.Take(devices.Dropzones).Select(actor => paths.MapObject(actor, SignalCircuitClasses.InteractionComponent))];
        _byInteraction = _interactions.Select((interaction, device) => (interaction, device)).ToDictionary(entry => entry.interaction, entry => entry.device);
        _placed = paths.Exports();

        NamedExports meshes = new(FirstExportGuid);
        _meshes = [.. Enumerable.Range(0, devices.Dropzones).Select(devices.Dropzone).Select(dropzone => meshes.Add(dropzone.Box.Mesh))];
        _meshExports = meshes.Build();
    }

    /// <summary>The devices of a map, or null on a map without signal circuits.</summary>
    public static SignalCircuitCatalog? Of(ReplicationContext replication, MapPaths paths, MapData map)
    {
        ArgumentNullException.ThrowIfNull(replication);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(map);
        return map.SignalCircuits.IsEmpty ? null : new SignalCircuitCatalog(replication, paths, new SignalCircuitDevices(map.SignalCircuits));
    }

    /// <summary>Level that places a device.</summary>
    public string Cell(int device) => _devices.Placed(device).Cell;

    /// <summary>The drop zone an interaction id belongs to, or null.</summary>
    public int? Find(ulong interaction) => _byInteraction.TryGetValue(interaction, out int device) ? device : null;

    /// <inheritdoc />
    public IReadOnlyList<ChannelBunch> ExportBunches(int device) => device < _devices.Dropzones
        ? [Bunches.Exports(_placed, [_signals[device], _boxes[device], _interactions[device]]), Bunches.Exports(_meshExports, [_meshes[device]])]
        : [Bunches.Exports(_placed, [_signals[device]])];

    /// <inheritdoc />
    public ChannelBunch OpenBunch(int device, int channel, int sequence, SignalDevice state)
    {
        Dictionary<string, object?> actor = new()
        {
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
        };
        return new StaticActorInitialization(new StaticActorReference(_actors[device]), [_replication.Encode(_devices.Placed(device).Blueprint, actor)])
        {
            Components = [.. Components(device, null, state)],
        }.ToBunch(channel, sequence);
    }

    /// <inheritdoc />
    public ChannelBunch UpdateBunch(int device, int channel, SignalDevice previous, SignalDevice state)
    {
        StaticSubobjectContent[] components = [.. Components(device, previous, state)];
        return Bunches.Actor(channel, writer => Array.ForEach(components, component => component.Write(writer)));
    }

    private IEnumerable<StaticSubobjectContent> Components(int device, SignalDevice? previous, SignalDevice state)
    {
        yield return new StaticSubobjectContent(_signals[device], _replication.Encode(SignalCircuitClasses.SignalComponentClass, new Dictionary<string, object?>
        {
            [PropertyNames.Progress] = new Dictionary<string, object?>
            {
                [PropertyNames.Current] = state.Progress,
                [PropertyNames.Required] = state.Required,
                [PropertyNames.Satisfied] = state.Satisfied,
            },
            [PropertyNames.State] = (ulong)state.State,
            [PropertyNames.LastStateChangeTime] = state.ChangedAt,
        }));

        if (device >= _devices.Dropzones)
        {
            yield break;
        }

        if (state.Progress > 0 && previous?.Progress != state.Progress)
        {
            yield return new StaticSubobjectContent(_boxes[device], _replication.Encode(DropBoxClasses.ComponentClass,
                new Dictionary<string, object?> { [PropertyNames.CurrentSlotIndex] = state.Progress - 1 }));
        }

        BunkerInteraction shared = _devices.Dropzone(device).Box.Interaction;
        Dictionary<string, object?> values = new() { [PropertyNames.CurrentInteractionState] = (ulong)state.Interaction };
        if (state.Hold is { } hold && shared.HoldSeconds > 0)
        {
            values[PropertyNames.InteractionServerHoldStartedTime] = shared.HoldStartsAt(hold.PressedAt);
        }

        yield return new StaticSubobjectContent(_interactions[device], _replication.Encode(MultiProbeClasses.InteractionClass, values));
    }
}
