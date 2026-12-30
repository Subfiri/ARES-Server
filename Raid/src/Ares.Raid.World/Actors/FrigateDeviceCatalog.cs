using System.Collections.Frozen;
using Ares.Common.GameData;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The power cores and the relay aboard the Frigate as clients get them, each with a channel of its own: the cores first, then
/// the relay. The ship's level places them, so they are named by their paths in it. The shields have no channel, as their states
/// come with the round's own actor: a core names its shields along with itself, so that shots and presses can say which they are on.
/// The core that raiders raise has none either: the last device names its controls and its shields.
/// </summary>
public sealed class FrigateDeviceCatalog : IPlacedDevices<FrigatePowerView>
{
    private readonly ReplicationContext _replication;
    private readonly ObjectExports _exports;
    private readonly int _cores;
    private readonly ulong[] _actors;

    // What each device names: itself, and the components of its shields, which bring the shields along.
    private readonly ulong[][] _named;

    // The device that names each shield.
    private readonly int[] _owners;
    private readonly FrozenDictionary<ulong, int> _shields;
    private readonly FrozenDictionary<ulong, int> _breaches;
    private readonly (ulong Shield, ulong Cylinder, ulong Breach)[] _ids;
    private readonly ulong[] _controls;

    private FrigateDeviceCatalog(ReplicationContext replication, MapPaths paths, ulong level, FrigateDevices devices)
    {
        _replication = replication;
        _cores = devices.Cores.Count;
        _actors = [.. devices.Cores.Select(core => paths.MapObject(level, core.Actor)), .. devices.Relay is { } relay ? [paths.MapObject(level, relay.Actor)] : (ulong[])[]];
        _ids =
        [
            .. devices.Shields.Select(shield =>
            {
                ulong actor = paths.MapObject(level, shield.Actor);
                return (actor, paths.MapObject(actor, FrigateDeviceMembers.Cylinder), shield.Breach is null ? 0 : paths.MapObject(actor, FrigateDeviceMembers.Breach));
            }),
        ];

        _controls = [];
        if (devices.RisingCore is { } rising)
        {
            ulong actor = paths.MapObject(level, rising.Actor);
            _controls = [.. rising.Controls.Select(control => paths.MapObject(actor, control.Component))];
        }

        // A shield no core has goes with the last device.
        _owners = [.. devices.Shields.Select(shield => devices.Cores.Index().Where(core => core.Item.Shields.Contains(shield.Actor)).Select(core => core.Index).FirstOrDefault(_actors.Length - 1))];
        _named =
        [
            .. _actors.Select((actor, device) => (ulong[])
            [
                actor,
                .. _owners.Index().Where(owner => owner.Item == device)
                    .SelectMany(owner => new[] { _ids[owner.Index].Cylinder, _ids[owner.Index].Breach }).Where(guid => guid != 0),
                .. device == ControlsOwner ? _controls : [],
            ]),
        ];
        _shields = _ids.Index().ToFrozenDictionary(shield => shield.Item.Shield, shield => shield.Index);
        _breaches = _ids.Index().Where(shield => shield.Item.Breach != 0).ToFrozenDictionary(shield => shield.Item.Breach, shield => shield.Index);
        _exports = paths.Exports();
    }

    /// <summary>What is aboard the ship of a round.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="paths">Map path ids.</param>
    /// <param name="map">The map's data.</param>
    /// <param name="round">The raid's map condition, or null for none.</param>
    /// <returns>The catalog, or null in a round without the ship and with game data that does not hold what is aboard.</returns>
    public static FrigateDeviceCatalog? Of(ReplicationContext replication, MapPaths paths, MapData map, RoundConfiguration? round)
    {
        ArgumentNullException.ThrowIfNull(replication);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(map);
        return !map.FrigatePoses.IsEmpty && round is { Frigate.Devices: { Cores.Count: > 0 } devices } && RoundFrigate.LevelOf(round) is not null
            ? new FrigateDeviceCatalog(replication, paths, RoundFrigate.LevelIn(paths, round, map.CellLevels), devices)
            : null;
    }

    /// <summary>Number of cores and relays.</summary>
    public int Count => _actors.Length;

    /// <summary>The device whose channel names a shield.</summary>
    /// <param name="shield">Shield index.</param>
    /// <returns>Its index.</returns>
    public int Owner(int shield) => _owners[shield];

    /// <summary>The device whose channel names the controls of the core that raiders raise.</summary>
    public int ControlsOwner => _actors.Length - 1;

    /// <summary>Network ids of the interactions of those controls, by index; none for a ship without them.</summary>
    public IReadOnlyList<ulong> Controls => _controls;

    /// <summary>The control an interaction is of.</summary>
    /// <param name="interaction">Network id of the interaction.</param>
    /// <returns>Its index, or null when it is none.</returns>
    public int? FindControl(ulong interaction) => Array.IndexOf(_controls, interaction) is >= 0 and var control ? control : null;

    /// <summary>The network ids a shield has with its owner's channel.</summary>
    /// <param name="shield">Shield index.</param>
    /// <returns>That of the shield, that of its cylinder, and that of the interaction that breaches it, 0 for one raiders cannot breach.</returns>
    public (ulong Shield, ulong Cylinder, ulong Breach) Ids(int shield) => _ids[shield];

    /// <summary>The shield a network id belongs to.</summary>
    /// <param name="actor">The id.</param>
    /// <returns>Its index, or null when it is none.</returns>
    public int? FindShield(ulong actor) => _shields.TryGetValue(actor, out int shield) ? shield : null;

    /// <summary>The shield an interaction breaches.</summary>
    /// <param name="interaction">Network id of the interaction.</param>
    /// <returns>Its index, or null when it is none.</returns>
    public int? FindBreach(ulong interaction) => _breaches.TryGetValue(interaction, out int shield) ? shield : null;

    /// <summary>Whether a client names the cylinder of a shield as what it hit.</summary>
    /// <param name="shield">Shield index.</param>
    /// <param name="component">The component the client names.</param>
    /// <returns>True when it is that.</returns>
    public bool IsCylinder(int shield, NetObjectReference component)
    {
        ArgumentNullException.ThrowIfNull(component);
        return component.ByPath ? component.Path == FrigateDeviceMembers.Cylinder : component.Guid == _ids[shield].Cylinder;
    }

    /// <summary>What clients get of a device now.</summary>
    /// <param name="states">The states of what is aboard.</param>
    /// <param name="device">Device index.</param>
    /// <returns>The view.</returns>
    public FrigatePowerView View(FrigateDeviceStates states, int device)
    {
        ArgumentNullException.ThrowIfNull(states);
        return device < _cores ? new FrigatePowerView(states.Out(device), 0) : new FrigatePowerView(false, states.Activations);
    }

    /// <inheritdoc />
    public IReadOnlyList<ChannelBunch> ExportBunches(int device) => [.. _named[device].Select(named => Bunches.Exports(_exports, [named]))];

    /// <inheritdoc />
    public IReadOnlyList<ChannelBunch> ExportBunches(int device, IReadOnlyDictionary<string, string> levels) => [.. _named[device].Select(named => Bunches.Exports(_exports, [named], levels))];

    /// <inheritdoc />
    /// <remarks>A client that gets a core once it is out is told as if it went out now: nothing else says so.</remarks>
    public ChannelBunch OpenBunch(int device, int channel, int sequence, FrigatePowerView state)
    {
        Dictionary<string, object?> values = new()
        {
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
        };
        if (device >= _cores)
        {
            values[PropertyNames.Activations] = state.Activations;
        }

        ActorContentBlock opened = _replication.Encode(ClassOf(device), values);
        return new StaticActorInitialization(new StaticActorReference(_actors[device]), state.Out ? [opened, WentOut()] : [opened]).ToBunch(channel, sequence);
    }

    /// <inheritdoc />
    public ChannelBunch UpdateBunch(int device, int channel, FrigatePowerView previous, FrigatePowerView state) => Bunches.Actor(channel, device < _cores
        ? WentOut()
        : _replication.Encode(ClassOf(device), new Dictionary<string, object?> { [PropertyNames.Activations] = state.Activations }));

    private string ClassOf(int device) => device < _cores ? ClassPaths.FrigatePowerCore : ClassPaths.FrigateRelay;

    private ActorContentBlock WentOut() =>
        _replication.Calls().Call(ClassPaths.FrigatePowerCore, FunctionNames.MulticastOnFullyDestroyed, new Dictionary<string, object?>(), RpcDirection.Multicast);
}
