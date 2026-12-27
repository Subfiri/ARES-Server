using System.Collections.Immutable;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A device of a signal circuit in one raid as clients see it: a drop zone or a relay.</summary>
/// <param name="Progress">Current signal progress count.</param>
/// <param name="Required">Required signal progress count.</param>
/// <param name="Satisfied">Whether the progress requirement is satisfied.</param>
/// <param name="State">Replicated signal component state.</param>
/// <param name="ChangedAt">Server world time of the last state change.</param>
/// <param name="Hold">The player inserting a carried object into a drop zone now, or null.</param>
public readonly record struct SignalDevice(
    int Progress = 0,
    int Required = 1,
    bool Satisfied = false,
    SignalState State = SignalState.Inactive,
    double ChangedAt = 0,
    BunkerHold? Hold = null)
{
    /// <summary>State of a drop zone's interaction: usable until satisfied.</summary>
    public CurrentInteractionState Interaction =>
        Satisfied ? CurrentInteractionState.SuccessDisabled
        : Hold is not null ? CurrentInteractionState.Ongoing
        : CurrentInteractionState.Idle;
}

/// <summary>
/// The signal drop zone circuits of one raid, shared by its connections. A player carrying an accepted object inserts it
/// into a drop zone; once satisfied, its hatch shuts, and then it turns active and either advances its relay (such as the Ancient Fort triple relay)
/// or powers its doors directly (such as a standalone <c>BP_SignalMultiDropzone</c>).
/// </summary>
public sealed class SignalCircuitStates
{
    private readonly SignalCircuitDevices _devices;
    private readonly DoorStates _doors;
    private readonly Func<long, int, bool> _take;
    private readonly (int Door, bool Opens)[][] _powered;
    private readonly bool[] _present;
    private readonly bool[] _done;
    private readonly SignalDevice[] _states;

    private SignalCircuitStates(SignalCircuitDevices devices, bool[] present, (int Door, bool Opens)[][] powered, DoorStates doors, Func<long, int, bool> take)
    {
        _devices = devices;
        _present = present;
        _powered = powered;
        _doors = doors;
        _take = take;
        _done = new bool[present.Length];
        _states = new SignalDevice[devices.Count];
        for (int index = 0; index < devices.Dropzones; index++)
        {
            _states[index] = new SignalDevice(Required: devices.Dropzone(index).Required);
        }

        for (int circuit = 0; circuit < devices.Circuits.Length; circuit++)
        {
            if (devices.Relay(circuit) is { } relay)
            {
                _states[relay] = new SignalDevice(Required: devices.Circuits[circuit].Relay!.SourcesRequired);
            }
        }
    }

    /// <summary>The signal circuits of a raid, or null when the raid has none.</summary>
    public static SignalCircuitStates? Of(ImmutableArray<SignalCircuit> circuits, ImmutableArray<DoorPlacement> placements, DoorStates doors,
        IReadOnlyCollection<string> activeDataLayers, Func<long, int, bool> take)
    {
        ArgumentNullException.ThrowIfNull(doors);
        ArgumentNullException.ThrowIfNull(activeDataLayers);
        ArgumentNullException.ThrowIfNull(take);
        bool[] present = [.. circuits.Select(circuit => circuit.DataLayer is not { } layer || activeDataLayers.Contains(layer))];
        if (!present.Contains(true))
        {
            return null;
        }

        (int Door, bool Opens)[][] powered =
        [
            .. circuits.Select(circuit => PoweredDoors.Of(circuit.Relay?.Actor ?? circuit.Dropzones[0].Actor, circuit.Doors, placements)),
        ];
        return new SignalCircuitStates(new SignalCircuitDevices(circuits), present, powered, doors, take);
    }

    /// <summary>Number of devices: every drop zone of the map, then every relay.</summary>
    public int Count => _states.Length;

    /// <summary>Number of drop zones satisfied so far.</summary>
    public int Satisfied => Enumerable.Range(0, _devices.Dropzones).Count(index => _states[index].Satisfied);

    /// <summary>A device's state.</summary>
    public SignalDevice Get(int device) => _states[device];

    /// <summary>What the map says about a drop zone.</summary>
    public SignalDropzonePlacement Dropzone(int device) => _devices.Dropzone(device);

    /// <summary>Whether a device is in this raid.</summary>
    public bool Present(int device) => _present[_devices.Circuit(device)];

    /// <summary>A player starts inserting a carried object into a drop zone.</summary>
    public bool Hold(int device, long player, double at)
    {
        if (device >= _devices.Dropzones || !Present(device) || _states[device].Interaction != CurrentInteractionState.Idle)
        {
            return false;
        }

        _states[device] = _states[device] with { Hold = new BunkerHold(player, at) };
        return true;
    }

    /// <summary>A player lets go of a drop zone before the insert succeeded.</summary>
    public bool Release(long player)
    {
        int device = Array.FindIndex(_states, state => state.Hold?.Player == player);
        if (device < 0)
        {
            return false;
        }

        _states[device] = _states[device] with { Hold = null };
        return true;
    }

    /// <summary>Completes inserts whose interaction finished, advances relays, and powers doors once satisfied.</summary>
    public void Advance(double world)
    {
        for (int device = 0; device < _devices.Dropzones; device++)
        {
            SignalDevice state = _states[device];
            if (state.State == SignalState.Transitioning && state.ChangedAt + _devices.Dropzone(device).HatchSeconds is var shut && world >= shut)
            {
                _states[device] = state with { State = SignalState.Active, ChangedAt = shut };
                Activate(_devices.Circuit(device), shut);
                continue;
            }

            if (state.Hold is not { } hold || world < _devices.Dropzone(device).Box.Interaction.EndsAt(hold.PressedAt))
            {
                continue;
            }

            if (!_take(hold.Player, device))
            {
                _states[device] = state with { Hold = null };
                continue;
            }

            int progress = state.Progress + 1;
            bool satisfied = progress >= state.Required;
            _states[device] = new SignalDevice(progress, state.Required, satisfied, satisfied ? SignalState.Transitioning : SignalState.Inactive,
                satisfied ? world : state.ChangedAt);
        }
    }

    // A relay only counts the drop zones that are active, and has no hatch, so it is active as soon as it has them all.
    private void Activate(int circuit, double world)
    {
        if (_devices.Relay(circuit) is { } relay)
        {
            SignalDevice previous = _states[relay];
            int progress = previous.Progress + 1;
            bool satisfied = progress >= previous.Required;
            _states[relay] = new SignalDevice(progress, previous.Required, satisfied, satisfied ? SignalState.Active : SignalState.Inactive,
                satisfied ? world : previous.ChangedAt);
            if (!satisfied || _done[circuit])
            {
                return;
            }
        }

        if (_done[circuit])
        {
            return;
        }

        _done[circuit] = true;
        foreach ((int door, bool opens) in _powered[circuit])
        {
            _doors.PowerFromRelay(door, opens);
        }
    }
}

/// <summary>The devices of a map's signal circuits by index: every drop zone first, then each relay.</summary>
public sealed class SignalCircuitDevices
{
    private readonly (SignalDropzonePlacement Dropzone, int Circuit)[] _dropzones;
    private readonly (int? RelayDevice, int Circuit)[] _relaysByCircuit;
    private readonly (string Cell, string Actor, string Blueprint, int Circuit)[] _relays;

    /// <summary>Indexes the circuits' drop zones and relays.</summary>
    public SignalCircuitDevices(ImmutableArray<SignalCircuit> circuits)
    {
        Circuits = circuits;
        _dropzones = [.. circuits.SelectMany((circuit, index) => circuit.Dropzones.Select(placed => (placed, index)))];
        List<(string Cell, string Actor, string Blueprint, int Circuit)> relays = [];
        _relaysByCircuit = new (int?, int)[circuits.Length];
        for (int index = 0; index < circuits.Length; index++)
        {
            if (circuits[index].Relay is { } relay)
            {
                _relaysByCircuit[index] = (_dropzones.Length + relays.Count, index);
                relays.Add((relay.Cell, relay.Actor, relay.Blueprint, index));
            }
            else
            {
                _relaysByCircuit[index] = (null, index);
            }
        }

        _relays = [.. relays];
    }

    /// <summary>The circuits.</summary>
    public ImmutableArray<SignalCircuit> Circuits { get; }

    /// <summary>Number of drop zones; they come first.</summary>
    public int Dropzones => _dropzones.Length;

    /// <summary>Number of devices.</summary>
    public int Count => _dropzones.Length + _relays.Length;

    /// <summary>What the map says about a drop zone.</summary>
    public SignalDropzonePlacement Dropzone(int device) => _dropzones[device].Dropzone;

    /// <summary>Device index of a circuit's relay, or null when the circuit has none.</summary>
    public int? Relay(int circuit) => _relaysByCircuit[circuit].RelayDevice;

    /// <summary>The circuit a device belongs to.</summary>
    public int Circuit(int device) => device < _dropzones.Length ? _dropzones[device].Circuit : _relays[device - _dropzones.Length].Circuit;

    /// <summary>The level, actor name and Blueprint class path of a device.</summary>
    public (string Cell, string Actor, string Blueprint) Placed(int device) => device < _dropzones.Length
        ? (_dropzones[device].Dropzone.Cell, _dropzones[device].Dropzone.Actor, _dropzones[device].Dropzone.Blueprint)
        : (_relays[device - _dropzones.Length].Cell, _relays[device - _dropzones.Length].Actor, _relays[device - _dropzones.Length].Blueprint);
}
