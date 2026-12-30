using System.Collections.Immutable;
using Ares.Raid.World.Loot;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A device of a signal circuit in one raid as clients see it: a drop zone, a relay or a button.</summary>
/// <param name="Progress">Current signal progress count.</param>
/// <param name="Required">Required signal progress count.</param>
/// <param name="Satisfied">Whether the progress requirement is satisfied.</param>
/// <param name="State">Replicated signal component state.</param>
/// <param name="ChangedAt">Server world time of the last state change.</param>
/// <param name="Hold">The player inserting a carried object into a drop zone or pressing a button now, or null.</param>
public readonly record struct SignalDevice(
    int Progress = 0,
    int Required = 1,
    bool Satisfied = false,
    SignalState State = SignalState.Inactive,
    double ChangedAt = 0,
    BunkerHold? Hold = null)
{
    /// <summary>State of a drop zone's or button's interaction: usable until satisfied.</summary>
    public CurrentInteractionState Interaction =>
        Satisfied ? CurrentInteractionState.SuccessDisabled
        : Hold is not null ? CurrentInteractionState.Ongoing
        : CurrentInteractionState.Idle;
}

/// <summary>
/// The signal circuits of one raid, shared by its connections. A player carrying an accepted object inserts it
/// into a drop zone; once satisfied, its hatch shuts, and then it turns active and either advances its relay (such as the Ancient Fort triple relay)
/// or powers its doors directly (such as a standalone <c>BP_SignalMultiDropzone</c>). A button, which the raid puts at one of its
/// places, turns active as soon as a player pressed it and stays so; its relay counts it the same way.
/// </summary>
public sealed class SignalCircuitStates
{
    // Turns the raid's seed into the seed of the places of its buttons, so that they draw apart from the rest.
    private const int ButtonSeedSalt = 0x42555454;

    private readonly SignalCircuitDevices _devices;
    private readonly DoorStates _doors;
    private readonly Func<long, int, bool> _take;
    private readonly (int Door, bool Opens)[][] _powered;
    private readonly bool[] _present;
    private readonly bool[] _done;
    private readonly SignalDevice[] _states;
    private readonly DynamicLootPoint[] _buttons;

    private SignalCircuitStates(SignalCircuitDevices devices, bool[] present, (int Door, bool Opens)[][] powered, DoorStates doors, Func<long, int, bool> take, Random random)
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

        Array.Fill(_states, new SignalDevice(State: SignalState.Inactive), devices.PlacedCount, devices.Buttons);
        _buttons =
        [
            .. Enumerable.Range(devices.PlacedCount, devices.Buttons).Select(devices.Button)
                .Select(button => button.Points[DynamicLootRuns.Weighted(button.Points.Select(point => point.Weight), random)]),
        ];
    }

    /// <summary>The signal circuits of a raid, or null when the raid has none.</summary>
    /// <param name="circuits">The map's circuits.</param>
    /// <param name="placements">The map's doors.</param>
    /// <param name="doors">The raid's doors.</param>
    /// <param name="activeDataLayers">Names of the raid's active data layers.</param>
    /// <param name="take">Takes what a player carries for a drop zone, unless they hold nothing it accepts by now.</param>
    /// <param name="seed">The raid's seed: it picks the place of each button.</param>
    /// <returns>The circuits.</returns>
    public static SignalCircuitStates? Of(ImmutableArray<SignalCircuit> circuits, ImmutableArray<DoorPlacement> placements, DoorStates doors,
        IReadOnlyCollection<string> activeDataLayers, Func<long, int, bool> take, int seed)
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
        return new SignalCircuitStates(new SignalCircuitDevices(circuits), present, powered, doors, take, new Random(seed ^ ButtonSeedSalt));
    }

    /// <summary>Number of devices: every drop zone of the map, then every relay, then every button.</summary>
    public int Count => _states.Length;

    /// <summary>Number of devices the map places itself: those before the first button.</summary>
    public int PlacedCount => _devices.PlacedCount;

    /// <summary>A device's state.</summary>
    public SignalDevice Get(int device) => _states[device];

    /// <summary>What the map says about a drop zone.</summary>
    public SignalDropzonePlacement Dropzone(int device) => _devices.Dropzone(device);

    /// <summary>Whether a device is a button, which takes nothing from the player.</summary>
    /// <param name="device">Device index.</param>
    /// <returns>True for a button.</returns>
    public bool IsButton(int device) => device >= _devices.PlacedCount;

    /// <summary>Where a button is in this raid.</summary>
    /// <param name="device">Device index of the button.</param>
    /// <returns>The place.</returns>
    public DynamicLootPoint ButtonPlace(int device) => _buttons[device - _devices.PlacedCount];

    /// <summary>What a player does to use a drop zone or button.</summary>
    /// <param name="device">Its device index.</param>
    /// <returns>The interaction.</returns>
    public BunkerInteraction Interaction(int device) => IsButton(device) ? _devices.Button(device).Interaction : _devices.Dropzone(device).Box.Interaction;

    /// <summary>Where a player uses a drop zone or button.</summary>
    /// <param name="device">Its device index.</param>
    /// <returns>The place in the world.</returns>
    public Vector3D Prompt(int device)
    {
        if (!IsButton(device))
        {
            return _devices.Dropzone(device).Box.Location;
        }

        DynamicLootPoint place = ButtonPlace(device);
        Vector3D offset = place.Rotation.Rotate(_devices.Button(device).Prompt);
        return new Vector3D(place.Location.X + offset.X, place.Location.Y + offset.Y, place.Location.Z + offset.Z);
    }

    /// <summary>Whether a device is in this raid.</summary>
    public bool Present(int device) => _present[_devices.Circuit(device)];

    /// <summary>A player starts inserting a carried object into a drop zone, or pressing a button.</summary>
    public bool Hold(int device, long player, double at)
    {
        if (!double.IsFinite(at) || (device >= _devices.Dropzones && !IsButton(device)) || !Present(device) || _states[device].Interaction != CurrentInteractionState.Idle)
        {
            return false;
        }

        _states[device] = _states[device] with { Hold = new BunkerHold(player, at) };
        return true;
    }

    /// <summary>A player lets go of a drop zone or button before its use succeeded.</summary>
    public void Release(long player)
    {
        int device = Array.FindIndex(_states, state => state.Hold?.Player == player);
        if (device >= 0)
        {
            _states[device] = _states[device] with { Hold = null };
        }
    }

    /// <summary>Completes inserts and presses whose interaction finished, advances relays, and powers doors once satisfied.</summary>
    public void Advance(double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        for (int button = _devices.PlacedCount; button < Count; button++)
        {
            if (_states[button].Hold is not { } press)
            {
                continue;
            }

            double pressed = _devices.Button(button).Interaction.EndsAt(press.PressedAt);
            if (world < pressed)
            {
                continue;
            }

            _states[button] = new SignalDevice(1, 1, true, SignalState.Active, pressed);
            Activate(_devices.Circuit(button), pressed);
        }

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

    // A relay only counts the drop zones and buttons that are active, and has no hatch, so it is active as soon as it has them all.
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

/// <summary>The devices of a map's signal circuits by index: every drop zone first, then each relay, then every button.</summary>
public sealed class SignalCircuitDevices
{
    private readonly (SignalDropzonePlacement Dropzone, int Circuit)[] _dropzones;
    private readonly (int? RelayDevice, int Circuit)[] _relaysByCircuit;
    private readonly (string Cell, string Actor, string Blueprint, int Circuit)[] _relays;
    private readonly (SignalButtonSpawner Button, int Circuit)[] _buttons;

    /// <summary>Indexes the circuits' drop zones, relays and buttons.</summary>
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
        _buttons = [.. circuits.SelectMany((circuit, index) => (circuit.Buttons ?? []).Select(button => (button, index)))];
    }

    /// <summary>The circuits.</summary>
    public ImmutableArray<SignalCircuit> Circuits { get; }

    /// <summary>Number of drop zones; they come first.</summary>
    public int Dropzones => _dropzones.Length;

    /// <summary>Number of devices the map places itself: the drop zones and relays, which come before the buttons.</summary>
    public int PlacedCount => _dropzones.Length + _relays.Length;

    /// <summary>Number of buttons, which the raid spawns.</summary>
    public int Buttons => _buttons.Length;

    /// <summary>Number of devices.</summary>
    public int Count => PlacedCount + Buttons;

    /// <summary>What the map says about a drop zone.</summary>
    public SignalDropzonePlacement Dropzone(int device) => _dropzones[device].Dropzone;

    /// <summary>What the map says about a button.</summary>
    /// <param name="device">Its device index.</param>
    /// <returns>The spawner that places it.</returns>
    public SignalButtonSpawner Button(int device) => _buttons[device - PlacedCount].Button;

    /// <summary>Device index of a circuit's relay, or null when the circuit has none.</summary>
    public int? Relay(int circuit) => _relaysByCircuit[circuit].RelayDevice;

    /// <summary>The circuit a device belongs to.</summary>
    public int Circuit(int device) => device < _dropzones.Length ? _dropzones[device].Circuit
        : device < PlacedCount ? _relays[device - _dropzones.Length].Circuit
        : _buttons[device - PlacedCount].Circuit;

    /// <summary>The level, actor name and Blueprint class path of a drop zone or relay.</summary>
    public (string Cell, string Actor, string Blueprint) Placed(int device) => device < _dropzones.Length
        ? (_dropzones[device].Dropzone.Cell, _dropzones[device].Dropzone.Actor, _dropzones[device].Dropzone.Blueprint)
        : (_relays[device - _dropzones.Length].Cell, _relays[device - _dropzones.Length].Actor, _relays[device - _dropzones.Length].Blueprint);
}
