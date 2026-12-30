using Ares.Common.GameData;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The devices of the map's signal circuits as clients get them. All of them replicate state through their
/// <c>USignalComponent</c>; drop zones also carry <c>DropzoneComponent</c> and <c>InteractionComponent</c>, buttons the latter.
/// The map places the drop zones and relays, which are named by their map path. A button is spawned: its class default and the
/// animation set of its interaction are exported by path, the actor is spawned at its place, its two components are named, and
/// they get their state.
/// </summary>
public sealed class SignalCircuitCatalog : IPlacedDevices<SignalDevice>
{
    // Static ids of the exports, after the power stations', and dynamic ids of the buttons, after the areas' loot values. A
    // button's components take the ids after its own.
    private const ulong FirstExportGuid = 0x3DA801;
    private const ulong FirstButtonGuid = 0x373800;
    private const ulong ButtonGuidStride = 8;
    private const ulong ButtonSignal = 2;
    private const ulong ButtonInteraction = 4;

    private readonly ReplicationContext _replication;
    private readonly SignalCircuitDevices _devices;
    private readonly ObjectExports _placed;
    private readonly ObjectExports _exports;
    private readonly ulong[] _archetypes;
    private readonly ulong?[] _animations;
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
        _actors = [.. Enumerable.Range(0, devices.PlacedCount).Select(devices.Placed).Select(placed => paths.MapObject(paths.Level(placed.Cell), placed.Actor))];
        _signals = [.. _actors.Select(actor => paths.MapObject(actor, SignalCircuitClasses.SignalComponent))];
        _boxes = [.. _actors.Take(devices.Dropzones).Select(actor => paths.MapObject(actor, SignalCircuitClasses.BoxComponent))];
        _interactions = [.. _actors.Take(devices.Dropzones).Select(actor => paths.MapObject(actor, SignalCircuitClasses.InteractionComponent))];
        SignalButtonSpawner[] buttons = [.. Enumerable.Range(devices.PlacedCount, devices.Buttons).Select(devices.Button)];
        _byInteraction = _interactions.Index()
            .Concat(Enumerable.Range(devices.PlacedCount, devices.Buttons).Select(button => (button, ButtonGuid(button) + ButtonInteraction)))
            .ToDictionary(entry => entry.Item2, entry => entry.Item1);
        _placed = paths.Exports();

        NamedExports exports = new(FirstExportGuid);
        _meshes = [.. Enumerable.Range(0, devices.Dropzones).Select(devices.Dropzone).Select(dropzone => exports.Add(dropzone.Box.Mesh))];
        _archetypes = [.. buttons.Select(button => exports.AddClassDefault(button.Blueprint))];
        _animations = [.. buttons.Select(button => button.Interaction.AnimationContainer is { } container ? exports.AddAsset(container) : (ulong?)null)];
        _exports = exports.Build();
    }

    /// <summary>The devices of a map, or null on a map without signal circuits.</summary>
    public static SignalCircuitCatalog? Of(ReplicationContext replication, MapPaths paths, MapData map)
    {
        ArgumentNullException.ThrowIfNull(replication);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(map);
        return map.SignalCircuits.IsEmpty ? null : new SignalCircuitCatalog(replication, paths, new SignalCircuitDevices(map.SignalCircuits));
    }

    /// <summary>Level that places a drop zone or relay.</summary>
    public string Cell(int device) => _devices.Placed(device).Cell;

    /// <summary>The id of the interaction that uses a drop zone or button.</summary>
    /// <param name="device">Its device index.</param>
    /// <returns>The interaction id.</returns>
    public ulong Interaction(int device) => device < _interactions.Length ? _interactions[device] : ButtonGuid(device) + ButtonInteraction;

    /// <summary>The drop zone or button an interaction id belongs to, or null.</summary>
    public int? Find(ulong interaction) => _byInteraction.TryGetValue(interaction, out int device) ? device : null;

    /// <inheritdoc />
    public IReadOnlyList<ChannelBunch> ExportBunches(int device) => device < _devices.Dropzones
        ? [Bunches.Exports(_placed, [_signals[device], _boxes[device], _interactions[device]]), Bunches.Exports(_exports, [_meshes[device]])]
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

    /// <summary>Exports the class default a button is spawned from and the animation set of its interaction.</summary>
    /// <param name="device">Device index of the button.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch ButtonExportBunch(int device)
    {
        int button = device - _devices.PlacedCount;
        return Bunches.Exports(_exports, _animations[button] is { } animation ? [_archetypes[button], animation] : [_archetypes[button]]);
    }

    /// <summary>Spawns a button.</summary>
    /// <param name="device">Its device index.</param>
    /// <param name="place">Where it is in this raid.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch ButtonOpenBunch(int device, DynamicLootPoint place, int channel, int sequence)
    {
        ArgumentNullException.ThrowIfNull(place);
        ActorContentBlock actor = _replication.Encode(_devices.Button(device).Blueprint, new Dictionary<string, object?>
        {
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
        });
        ActorSpawn spawn = new(ButtonGuid(device), _archetypes[device - _devices.PlacedCount], 0, place.Location, place.Rotation);
        return new ActorInitialization(spawn, null, [actor]).ToBunch(channel, sequence, []);
    }

    /// <summary>Names the components of a spawned button.</summary>
    /// <param name="device">Its device index.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch ButtonComponentExportBunch(int device)
    {
        ulong guid = ButtonGuid(device);
        ObjectExports exports = new([
            new DynamicActorExport(guid),
            new StableSubobjectExport(guid + ButtonSignal, guid, SignalCircuitClasses.SignalComponent, 0),
            new StableSubobjectExport(guid + ButtonInteraction, guid, SignalCircuitClasses.InteractionComponent, 0),
        ]);
        return Bunches.Exports(exports, [guid + ButtonSignal, guid + ButtonInteraction]);
    }

    /// <summary>Sends the state of a spawned button whose components are named.</summary>
    /// <param name="device">Its device index.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="state">The state.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch ButtonStateBunch(int device, int channel, SignalDevice state)
    {
        BunkerInteraction shared = _devices.Button(device).Interaction;
        StableSubobjectContent signal = new(ButtonGuid(device) + ButtonSignal, Signal(state));
        StableSubobjectContent interaction = new(ButtonGuid(device) + ButtonInteraction, _replication.Encode(MultiProbeClasses.InteractionClass, new Dictionary<string, object?>
        {
            [PropertyNames.CurrentInteractionState] = (ulong)state.Interaction,
            [PropertyNames.InteractionType] = (ulong)shared.Type,
            [PropertyNames.HoldDuration] = (float)shared.HoldSeconds,
        }));
        return Bunches.Actor(channel, writer =>
        {
            signal.Write(writer);
            interaction.Write(writer);
        });
    }

    private static ulong ButtonGuid(int device) => FirstButtonGuid + (ButtonGuidStride * (ulong)device);

    private ActorContentBlock Signal(SignalDevice state) => _replication.Encode(SignalCircuitClasses.SignalComponentClass, new Dictionary<string, object?>
    {
        [$"{PropertyNames.Progress}.{PropertyNames.Current}"] = state.Progress,
        [$"{PropertyNames.Progress}.{PropertyNames.Required}"] = state.Required,
        [$"{PropertyNames.Progress}.{PropertyNames.Satisfied}"] = state.Satisfied,
        [PropertyNames.State] = (ulong)state.State,
        [PropertyNames.LastStateChangeTime] = state.ChangedAt,
    });

    private IEnumerable<StaticSubobjectContent> Components(int device, SignalDevice? previous, SignalDevice state)
    {
        yield return new StaticSubobjectContent(_signals[device], Signal(state));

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
