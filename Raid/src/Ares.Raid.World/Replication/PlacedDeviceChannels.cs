using Ares.Raid.Transport;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Replication;

/// <summary>How clients get a kind of devices the map places, each with a state all players share.</summary>
/// <typeparam name="TState">The state.</typeparam>
internal interface IPlacedDevices<in TState>
    where TState : struct, IEquatable<TState>
{
    /// <summary>Exports what the channel of a device names.</summary>
    /// <param name="device">Device index.</param>
    /// <returns>The bunches.</returns>
    IReadOnlyList<ChannelBunch> ExportBunches(int device);

    /// <summary>Exports what the channel of a device names, by the client's own names of the placed levels.</summary>
    /// <param name="device">Device index.</param>
    /// <param name="levels">The placed levels the client has (<see cref="Players.IPlayerChannelsContext.PlacedLevelNames"/>).</param>
    /// <returns>The bunches.</returns>
    IReadOnlyList<ChannelBunch> ExportBunches(int device, IReadOnlyDictionary<string, string> levels) => ExportBunches(device);

    /// <summary>Opens a device's channel with its state.</summary>
    /// <param name="device">Device index.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <param name="state">The state.</param>
    /// <returns>The bunch.</returns>
    ChannelBunch OpenBunch(int device, int channel, int sequence, TState state);

    /// <summary>Updates an open device channel with what changed.</summary>
    /// <param name="device">Device index.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="previous">The state the client has.</param>
    /// <param name="state">The state now, another one.</param>
    /// <returns>The bunch.</returns>
    ChannelBunch UpdateBunch(int device, int channel, TState previous, TState state);

    /// <summary>Whether a device is gone for the rest of the raid: clients lose it instead of its last change.</summary>
    /// <param name="state">The state.</param>
    /// <returns>True when it is.</returns>
    bool Destroyed(TState state) => false;
}

/// <summary>The channels of such devices on one connection: each is open while the client has the device's level.</summary>
/// <typeparam name="TState">The state of a device.</typeparam>
/// <param name="channels">The channels, one for each device.</param>
internal sealed class PlacedDeviceChannels<TState>(ChannelRange channels)
    where TState : struct, IEquatable<TState>
{
    // Devices whose exports may wait for the client at the same time, and the exports from which on no other device's join them: a
    // wreck has up to 15. All exports share the control channel, whose queue has an end: a client that takes long to load has a
    // whole map to get at once, and would be dropped when it is full.
    private const int MaxExporting = 8;
    private const int EnoughExports = 32;

    private readonly Dictionary<int, (Stage Stage, ReliableKey[] Keys, TState Shown)> _devices = [];
    private readonly HashSet<int> _failed = [];

    private enum Stage
    {
        Closed,
        Exporting,
        Open,
        Closing,

        // The client lost the device. Its level brings it back when the client loads that again.
        Destroyed,
    }

    /// <summary>Devices whose state this client has.</summary>
    public int Ready => _devices.Values.Count(device => device.Stage == Stage.Open);

    /// <summary>Whether the client has a device and can use it.</summary>
    /// <param name="device">Device index.</param>
    /// <returns>True while it has.</returns>
    public bool Has(int device) => !_failed.Contains(device) && _devices.GetValueOrDefault(device).Stage == Stage.Open;

    /// <summary>The same channels for a packet that may not be sent.</summary>
    /// <returns>The copy.</returns>
    public PlacedDeviceChannels<TState> Copy()
    {
        PlacedDeviceChannels<TState> copy = new(channels);
        foreach ((int device, (Stage, ReliableKey[], TState) entry) in _devices)
        {
            copy._devices[device] = entry;
        }

        copy._failed.UnionWith(_failed);
        return copy;
    }

    /// <summary>The client could not open a channel: if it is a device's, the client does without the device.</summary>
    /// <param name="channel">Channel index.</param>
    /// <returns>Whether it is a device's.</returns>
    public bool Failed(int channel)
    {
        if (channels.IndexOf(channel) is not { } device)
        {
            return false;
        }

        _failed.Add(device);
        return true;
    }

    /// <summary>Gives the client a device while it has the device's level.</summary>
    /// <param name="sender">The connection's sender.</param>
    /// <param name="devices">How clients get the devices.</param>
    /// <param name="device">Device index.</param>
    /// <param name="value">Its state now.</param>
    /// <param name="present">Whether the raid has it and the client its level.</param>
    /// <param name="levels">The placed levels the client has, with its own names for them; null for devices no such level has.</param>
    public void Service(ReliableSender sender, IPlacedDevices<TState> devices, int device, TState value, bool present, IReadOnlyDictionary<string, string>? levels = null)
    {
        (Stage stage, ReliableKey[] keys, TState shown) = _devices.GetValueOrDefault(device, (Stage.Closed, [], default));

        // What follows on an open channel arrives in order, so a change does not wait for the last one: the client may need it
        // for what comes next, such as a container's id for its loot screen.
        if (_failed.Contains(device) || (stage != Stage.Open && Array.Exists(keys, sender.Pending)))
        {
            return;
        }

        int channel = channels.Channel(device);
        switch (stage)
        {
            case Stage.Closed when present && !CanExport(sender):
                return;
            case Stage.Closed when present:
                (stage, keys) = (Stage.Exporting, [.. (levels is null ? devices.ExportBunches(device) : devices.ExportBunches(device, levels)).Select(sender.Queue)]);
                break;
            case Stage.Exporting or Stage.Destroyed when !present:
            case Stage.Closing:
                (stage, keys) = (Stage.Closed, []);
                break;
            case Stage.Exporting:
                (stage, keys, shown) = (Stage.Open, [sender.Queue(devices.OpenBunch(device, channel, sender.NextSequence(channel), value))], value);
                break;
            case Stage.Open when !present:
                (stage, keys) = (Stage.Closing, [sender.Queue(Bunches.Close(channel, Bunches.LevelUnloaded))]);
                break;
            case Stage.Open when devices.Destroyed(value):
                (stage, keys) = (Stage.Destroyed, [sender.Queue(Bunches.Close(channel, Bunches.Destroyed))]);
                break;
            case Stage.Open when !value.Equals(shown):
                (keys, shown) = ([sender.Queue(devices.UpdateBunch(device, channel, shown, value))], value);
                break;
            default:
                return;
        }

        _devices[device] = (stage, keys, shown);
    }

    // Whether another device's exports can join those the client has yet to confirm.
    private bool CanExport(ReliableSender sender)
    {
        ReliableKey[][] waiting = [.. _devices.Values.Where(device => device.Stage == Stage.Exporting && Array.Exists(device.Keys, sender.Pending)).Select(device => device.Keys)];
        return waiting.Length < MaxExporting && waiting.Sum(keys => keys.Length) < EnoughExports;
    }
}
