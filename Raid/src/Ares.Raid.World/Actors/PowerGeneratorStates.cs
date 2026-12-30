using System.Collections.Immutable;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A player using a generator.</summary>
/// <param name="Use">What they use.</param>
/// <param name="Player">User id of the player.</param>
/// <param name="PressedAt">Server world time of their press.</param>
public readonly record struct GeneratorHold(GeneratorUse Use, long Player, double PressedAt);

/// <summary>A generator in one raid as clients see it.</summary>
/// <param name="Switch">State of the switch.</param>
/// <param name="SwitchedAt">Server world time the switch reached that state; 0 at the start.</param>
/// <param name="Full">Whether the drop box holds its object.</param>
/// <param name="FilledAt">Server world time it was filled; 0 before.</param>
/// <param name="Hold">The player using the box or the switch now, or null.</param>
public readonly record struct PowerGeneratorState(GeneratorSwitchState Switch, double SwitchedAt = 0, bool Full = false, double FilledAt = 0, GeneratorHold? Hold = null)
{
    /// <summary>State of an interaction: the box works until it is full, the switch once after that.</summary>
    /// <param name="use">The box or the switch.</param>
    /// <returns>The state.</returns>
    public CurrentInteractionState Interaction(GeneratorUse use)
    {
        bool done = use == GeneratorUse.Box ? Full : Switch != GeneratorSwitchState.Inactive;
        return done ? CurrentInteractionState.SuccessDisabled
            : use == GeneratorUse.Switch && !Full ? CurrentInteractionState.Disabled
            : Hold?.Use == use ? CurrentInteractionState.Ongoing
            : CurrentInteractionState.Idle;
    }
}

/// <summary>
/// The generators of one raid, shared by its connections. A player who carries the right object puts it into a generator's
/// drop box, which takes it out of their hands and the raid. After that anyone can use the switch; once it has moved, the
/// generator stays on and gives power to its doors.
/// </summary>
public sealed class PowerGeneratorStates
{
    private readonly ImmutableArray<PowerGenerator> _generators;
    private readonly DoorStates _doors;
    private readonly Func<long, int, bool> _take;
    private readonly (int Door, bool Opens)[][] _powered;
    private readonly bool[] _present;
    private readonly PowerGeneratorState[] _states;

    private PowerGeneratorStates(ImmutableArray<PowerGenerator> generators, bool[] present, (int Door, bool Opens)[][] powered, DoorStates doors, Func<long, int, bool> take)
    {
        _generators = generators;
        _present = present;
        _powered = powered;
        _doors = doors;
        _take = take;
        _states = [.. generators.Select(_ => new PowerGeneratorState(GeneratorSwitchState.Inactive))];
    }

    /// <summary>The generators of a raid.</summary>
    /// <param name="generators">The map's generators.</param>
    /// <param name="placements">The map's doors, by index.</param>
    /// <param name="doors">The raid's doors.</param>
    /// <param name="activeDataLayers">Names of the raid's active data layers.</param>
    /// <param name="take">
    /// Takes the object a generator asks for out of a player's hands, by user id and generator index; false when they no
    /// longer carry it.
    /// </param>
    /// <returns>The generators, or null when the raid has none.</returns>
    /// <exception cref="WorldPreparationException">A generator powers a door that is not one of the map's.</exception>
    public static PowerGeneratorStates? Of(ImmutableArray<PowerGenerator> generators, ImmutableArray<DoorPlacement> placements, DoorStates doors,
        IReadOnlyCollection<string> activeDataLayers, Func<long, int, bool> take)
    {
        ArgumentNullException.ThrowIfNull(doors);
        ArgumentNullException.ThrowIfNull(activeDataLayers);
        ArgumentNullException.ThrowIfNull(take);
        bool[] present = [.. generators.Select(generator => generator.DataLayer is not { } layer || activeDataLayers.Contains(layer))];
        return present.Contains(true)
            ? new PowerGeneratorStates(generators, present, [.. generators.Select(generator => PoweredDoors.Of(generator.Actor, generator.Doors, placements))], doors, take)
            : null;
    }

    /// <summary>Number of generators the map has.</summary>
    public int Count => _states.Length;

    /// <summary>Number of generators that are on.</summary>
    public int Running => _states.Count(state => state.Switch == GeneratorSwitchState.Active);

    /// <summary>A generator's state.</summary>
    /// <param name="generator">Generator index.</param>
    /// <returns>The state.</returns>
    public PowerGeneratorState Get(int generator) => _states[generator];

    /// <summary>What the map says about a generator.</summary>
    /// <param name="generator">Generator index.</param>
    /// <returns>The generator.</returns>
    public PowerGenerator Design(int generator) => _generators[generator];

    /// <summary>Whether a generator is in this raid: the map always has it, or its data layer is active.</summary>
    /// <param name="generator">Generator index.</param>
    /// <returns>True when it is.</returns>
    public bool Present(int generator) => _present[generator];

    /// <summary>A player starts using a generator's box or switch; ignored while that is not usable.</summary>
    /// <param name="generator">Generator index.</param>
    /// <param name="use">The box or the switch.</param>
    /// <param name="player">User id of the player.</param>
    /// <param name="at">Server world time of the press.</param>
    /// <returns>Whether the player uses it now.</returns>
    public bool Hold(int generator, GeneratorUse use, long player, double at)
    {
        if (!double.IsFinite(at) || !Present(generator) || _states[generator].Hold is not null || _states[generator].Interaction(use) != CurrentInteractionState.Idle)
        {
            return false;
        }

        _states[generator] = _states[generator] with { Hold = new GeneratorHold(use, player, at) };
        return true;
    }

    /// <summary>A player lets go of what they use before it succeeded: it is usable again.</summary>
    /// <param name="player">User id of the player.</param>
    /// <returns>Whether the player used one.</returns>
    public bool Release(long player)
    {
        int generator = Array.FindIndex(_states, state => state.Hold?.Player == player);
        if (generator < 0)
        {
            return false;
        }

        _states[generator] = _states[generator] with { Hold = null };
        return true;
    }

    /// <summary>Fills the boxes and turns the switches whose use succeeded, and gives power to the doors of each generator whose switch has moved.</summary>
    /// <param name="world">Server world time, in seconds.</param>
    public void Advance(double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        for (int generator = 0; generator < _states.Length; generator++)
        {
            PowerGeneratorState state = _states[generator];
            if (state.Hold is { } hold && world >= _generators[generator].Interaction(hold.Use).EndsAt(hold.PressedAt))
            {
                Succeed(generator, hold, world);
            }
            else if (state.Switch == GeneratorSwitchState.Activating && world >= state.SwitchedAt + PowerGeneratorClasses.SwitchingSeconds)
            {
                _states[generator] = state with { Switch = GeneratorSwitchState.Active, SwitchedAt = world };
                foreach ((int door, bool opens) in _powered[generator])
                {
                    _doors.PowerFromRelay(door, opens);
                }
            }
        }
    }

    private void Succeed(int generator, GeneratorHold hold, double world)
    {
        PowerGeneratorState state = _states[generator] with { Hold = null };
        if (hold.Use == GeneratorUse.Switch)
        {
            state = state with { Switch = GeneratorSwitchState.Activating, SwitchedAt = world };
        }
        else if (_take(hold.Player, generator))
        {
            // Otherwise the object left their hands meanwhile, and the box stays empty.
            state = state with { Full = true, FilledAt = world };
        }

        _states[generator] = state;
    }
}
