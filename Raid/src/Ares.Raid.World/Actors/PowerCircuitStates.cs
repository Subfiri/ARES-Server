using System.Collections.Immutable;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A device of a power circuit in one raid as clients see it: a switch or a relay.</summary>
/// <param name="Engaged">Whether the switch is on; always false for a relay.</param>
/// <param name="Hold">The player using the switch now, or null.</param>
/// <param name="Activations">Number of switches of the relay that are on; always 0 for a switch.</param>
public readonly record struct PowerDevice(bool Engaged = false, BunkerHold? Hold = null, int Activations = 0)
{
    /// <summary>State of the switch's interaction: it works once.</summary>
    public CurrentInteractionState Interaction => Engaged ? CurrentInteractionState.SuccessDisabled
        : Hold is null ? CurrentInteractionState.Idle
        : CurrentInteractionState.Ongoing;
}

/// <summary>
/// The power circuits of one raid, shared by its connections. A player holds a switch's interaction to turn it on, which
/// takes the items it asks for once the hold succeeds; it then stays on. Once enough switches of a circuit are on, in any
/// order, its relay gives power to its doors, and those that open with power open.
/// </summary>
public sealed class PowerCircuitStates
{
    private readonly PowerCircuitDevices _devices;
    private readonly DoorStates _doors;
    private readonly Func<long, int, bool> _pay;
    private readonly (int Door, bool Opens)[][] _powered;
    private readonly bool[] _present;
    private readonly bool[] _done;
    private readonly PowerDevice[] _states;

    private PowerCircuitStates(PowerCircuitDevices devices, bool[] present, (int Door, bool Opens)[][] powered, DoorStates doors, Func<long, int, bool> pay)
    {
        _devices = devices;
        _present = present;
        _powered = powered;
        _doors = doors;
        _pay = pay;
        _done = new bool[present.Length];
        _states = new PowerDevice[devices.Count];
    }

    /// <summary>The power circuits of a raid.</summary>
    /// <param name="circuits">The map's circuits.</param>
    /// <param name="placements">The map's doors, by index.</param>
    /// <param name="doors">The raid's doors.</param>
    /// <param name="activeDataLayers">Names of the raid's active data layers.</param>
    /// <param name="pay">
    /// Takes the items a switch asks for from a player, by user id and the switch's device index; false when they no longer
    /// carry all of them, and then nothing is taken.
    /// </param>
    /// <returns>The circuits, or null when the raid has none.</returns>
    /// <exception cref="WorldPreparationException">A circuit powers a door that is not one of the map's.</exception>
    public static PowerCircuitStates? Of(ImmutableArray<PowerCircuit> circuits, ImmutableArray<DoorPlacement> placements, DoorStates doors,
        IReadOnlyCollection<string> activeDataLayers, Func<long, int, bool> pay)
    {
        ArgumentNullException.ThrowIfNull(doors);
        ArgumentNullException.ThrowIfNull(activeDataLayers);
        ArgumentNullException.ThrowIfNull(pay);
        bool[] present = [.. circuits.Select(circuit => circuit.DataLayer is not { } layer || activeDataLayers.Contains(layer))];
        if (!present.Contains(true))
        {
            return null;
        }

        (int Door, bool Opens)[][] powered = [.. circuits.Select(circuit => PoweredDoors.Of(circuit.Relay.Actor, circuit.Doors, placements))];
        return new PowerCircuitStates(new PowerCircuitDevices(circuits), present, powered, doors, pay);
    }

    /// <summary>Number of devices: every switch of the map, then every relay.</summary>
    public int Count => _states.Length;

    /// <summary>Number of switches turned on.</summary>
    public int Engaged => _states.Count(state => state.Engaged);

    /// <summary>A device's state.</summary>
    /// <param name="device">Device index.</param>
    /// <returns>The state.</returns>
    public PowerDevice Get(int device) => _states[device];

    /// <summary>Whether a device is in this raid: the map always has it, or its data layer is active.</summary>
    /// <param name="device">Device index.</param>
    /// <returns>True when it is.</returns>
    public bool Present(int device) => _present[_devices.Circuit(device)];

    /// <summary>What the map says about a switch.</summary>
    /// <param name="device">Device index of the switch.</param>
    /// <returns>The switch.</returns>
    public PowerSwitchPlacement Switch(int device) => _devices.Switch(device);

    /// <summary>A player starts using a switch; ignored while it is not usable.</summary>
    /// <param name="device">Device index of the switch.</param>
    /// <param name="player">User id of the player.</param>
    /// <param name="at">Server world time of the press.</param>
    /// <returns>Whether the player uses it now.</returns>
    public bool Hold(int device, long player, double at)
    {
        if (!double.IsFinite(at) || !Present(device) || _states[device].Interaction != CurrentInteractionState.Idle)
        {
            return false;
        }

        _states[device] = new PowerDevice(Hold: new BunkerHold(player, at));
        return true;
    }

    /// <summary>A player lets go of a switch before it turned on: it is usable again.</summary>
    /// <param name="player">User id of the player.</param>
    /// <returns>Whether the player used one.</returns>
    public bool Release(long player)
    {
        int device = Array.FindIndex(_states, state => state.Hold?.Player == player);
        if (device < 0)
        {
            return false;
        }

        _states[device] = default;
        return true;
    }

    /// <summary>Turns on the switches whose use succeeded, and gives power to the doors of each circuit that has enough of them on.</summary>
    /// <param name="world">Server world time, in seconds.</param>
    public void Advance(double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        for (int device = 0; device < _devices.Switches; device++)
        {
            if (_states[device].Hold is not { } hold || world < _devices.Switch(device).Interaction.EndsAt(hold.PressedAt))
            {
                continue;
            }

            if (!_pay(hold.Player, device))
            {
                // They gave the item away meanwhile: the switch stays off.
                _states[device] = default;
                continue;
            }

            _states[device] = new PowerDevice(Engaged: true);
            Activate(_devices.Circuit(device));
        }
    }

    private void Activate(int circuit)
    {
        int relay = _devices.Relay(circuit);
        int activations = _states[relay].Activations + 1;
        _states[relay] = new PowerDevice(Activations: activations);
        if (_done[circuit] || activations < _devices.Circuits[circuit].Relay.ActivationsRequired)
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

/// <summary>The devices of a map's power circuits by index: every switch, circuit by circuit, then the relay of each circuit.</summary>
/// <param name="circuits">The map's circuits.</param>
public sealed class PowerCircuitDevices(ImmutableArray<PowerCircuit> circuits)
{
    private readonly (PowerSwitchPlacement Switch, int Circuit)[] _switches =
        [.. circuits.SelectMany((circuit, index) => circuit.Switches.Select(placed => (placed, index)))];

    /// <summary>The circuits.</summary>
    public ImmutableArray<PowerCircuit> Circuits { get; } = circuits;

    /// <summary>Number of switches; they come first.</summary>
    public int Switches => _switches.Length;

    /// <summary>Number of devices.</summary>
    public int Count => _switches.Length + Circuits.Length;

    /// <summary>What the map says about a switch.</summary>
    /// <param name="device">Device index of the switch.</param>
    /// <returns>The switch.</returns>
    public PowerSwitchPlacement Switch(int device) => _switches[device].Switch;

    /// <summary>Device index of a circuit's relay.</summary>
    /// <param name="circuit">Index of the circuit.</param>
    /// <returns>The index.</returns>
    public int Relay(int circuit) => _switches.Length + circuit;

    /// <summary>The circuit a device belongs to.</summary>
    /// <param name="device">Device index.</param>
    /// <returns>The circuit's index.</returns>
    public int Circuit(int device) => device < _switches.Length ? _switches[device].Circuit : device - _switches.Length;

    /// <summary>The level that places a device, and its actor's name.</summary>
    /// <param name="device">Device index.</param>
    /// <returns>The level and the name.</returns>
    public (string Cell, string Actor) Placed(int device) => device < _switches.Length
        ? (_switches[device].Switch.Cell, _switches[device].Switch.Actor)
        : (Circuits[device - _switches.Length].Relay.Cell, Circuits[device - _switches.Length].Relay.Actor);
}
