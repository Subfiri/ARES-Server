using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A Harvester's core as all clients see it.</summary>
/// <param name="State">What it does.</param>
/// <param name="Heat">How hot a venting looks, from 0 to 1.</param>
/// <param name="Baseline">How hot it looks between two ventings.</param>
public readonly record struct HarvesterCoreView(HarvesterCoreState State, double Heat, double Baseline);

/// <summary>A weak point as all clients see it.</summary>
/// <param name="Active">Whether it can be shot.</param>
/// <param name="Destroyed">Whether it is gone.</param>
public readonly record struct HarvesterWeakPointView(bool Active, bool Destroyed);

/// <summary>A player at one of a Harvester's boxes.</summary>
/// <param name="Use">What they use.</param>
/// <param name="Player">User id of the player.</param>
/// <param name="PressedAt">Server world time of their press.</param>
public readonly record struct HarvesterBoxHold(HarvesterBoxUse Use, long Player, double PressedAt);

/// <summary>A box for a power cell as all clients see it.</summary>
/// <param name="Hatch">What its hatch does.</param>
/// <param name="Loaded">Whether it has its cell.</param>
/// <param name="Hold">The player at it now, or null.</param>
public readonly record struct HarvesterBoxView(HarvesterBoxState Hatch, bool Loaded = false, HarvesterBoxHold? Hold = null)
{
    /// <summary>State of an interaction: a closed hatch can be opened, and an open box takes a cell. Neither works once it has one.</summary>
    /// <param name="use">The hatch or the place for the cell.</param>
    /// <returns>The state.</returns>
    public CurrentInteractionState Interaction(HarvesterBoxUse use) => Loaded ? CurrentInteractionState.SuccessDisabled
        : Hatch != (use == HarvesterBoxUse.Hatch ? HarvesterBoxState.Closed : HarvesterBoxState.Open) ? CurrentInteractionState.Disabled
        : Hold?.Use == use ? CurrentInteractionState.Ongoing
        : CurrentInteractionState.Idle;
}

/// <summary>
/// The core of the Harvester of one raid, shared by its connections. It vents heat again and again. Raiders open its boxes and
/// put a power cell into each; then the shutters in front of its weak points open, except while it vents. Once all weak points
/// are destroyed it stops venting and opens.
/// </summary>
/// <remarks>
/// The game files hold the states and the times, but not when the server changes from one to the next. What is assumed here:
/// each cell moves the core one stage on, and the time to the next venting starts with the raid and after each venting.
/// </remarks>
public sealed class HarvesterCoreStates
{
    // How long the core shows the stage before the last one after a venting: clients stop the effects of a venting only in a
    // stage with closed shutters.
    private const double SettlingSeconds = 0.5;

    private readonly HarvesterCore _core;
    private readonly DoorStates _doors;
    private readonly int[] _ventDoors;
    private readonly Func<long, int, bool> _take;
    private readonly HarvesterBoxView[] _boxes;
    private readonly double?[] _hatchesChangeAt;
    private readonly long?[] _loaders;
    private readonly HarvesterWeakPoint[] _weakPoints;
    private readonly double[] _health;
    private double? _changesAt;
    private double _settledAt;

    /// <summary>The core at the start of a raid.</summary>
    /// <param name="core">What the map says about it.</param>
    /// <param name="ventDoors">Indices of the doors that open while it vents.</param>
    /// <param name="doors">The raid's doors.</param>
    /// <param name="take">Takes the power cell for a box out of a player's hands, by user id and box index; false when they no longer carry one.</param>
    public HarvesterCoreStates(HarvesterCore core, int[] ventDoors, DoorStates doors, Func<long, int, bool> take)
    {
        ArgumentNullException.ThrowIfNull(core);
        _core = core;
        _ventDoors = ventDoors;
        _doors = doors;
        _take = take;
        _weakPoints = [.. core.Sectors.SelectMany(sector => sector.WeakPoints)];
        _health = [.. _weakPoints.Select(point => point.Health)];
        _boxes = [.. core.Sectors.Select(_ => new HarvesterBoxView(HarvesterBoxState.Closed))];
        _hatchesChangeAt = new double?[_boxes.Length];
        _loaders = new long?[_boxes.Length];
    }

    /// <summary>Number of boxes, one for each sector.</summary>
    public int Boxes => _boxes.Length;

    /// <summary>Number of weak points, of all sectors in their order.</summary>
    public int WeakPoints => _health.Length;

    /// <summary>Number of boxes that have their cell.</summary>
    public int Loaded => _boxes.Count(box => box.Loaded);

    /// <summary>Number of weak points that are destroyed.</summary>
    public int Destroyed => _health.Count(health => health <= 0);

    /// <summary>Number of ventings that are over.</summary>
    public int Ventings { get; private set; }

    /// <summary>What the core does.</summary>
    public HarvesterCoreState State { get; private set; } = HarvesterCoreState.Idle;

    /// <summary>The core as clients see it.</summary>
    public HarvesterCoreView View => new(State, _core.Venting.HeatOf(Ventings), _core.Venting.BaselineOf(Ventings));

    // The stage the cells in the boxes bring the core to.
    private HarvesterCoreState Stage => Loaded == _boxes.Length ? HarvesterCoreState.Stage3
        : (HarvesterCoreState)Math.Min((int)HarvesterCoreState.Idle + Loaded, (int)HarvesterCoreState.Stage2);

    /// <summary>A box as clients see it.</summary>
    /// <param name="box">Box index.</param>
    /// <returns>The view.</returns>
    public HarvesterBoxView Box(int box) => _boxes[box];

    /// <summary>What the map says about a box.</summary>
    /// <param name="box">Box index.</param>
    /// <returns>The box.</returns>
    public HarvesterBox Design(int box) => _core.Sectors[box].Box;

    /// <summary>Who put the cell into a box.</summary>
    /// <param name="box">Box index.</param>
    /// <returns>User id of the player, or null while the box is empty.</returns>
    public long? LoadedBy(int box) => _loaders[box];

    /// <summary>What the map says about a weak point.</summary>
    /// <param name="weakPoint">Weak point index.</param>
    /// <returns>The weak point.</returns>
    public HarvesterWeakPoint WeakPointDesign(int weakPoint) => _weakPoints[weakPoint];

    /// <summary>A weak point as clients see it.</summary>
    /// <param name="weakPoint">Weak point index.</param>
    /// <returns>The view.</returns>
    public HarvesterWeakPointView WeakPoint(int weakPoint)
    {
        bool destroyed = _health[weakPoint] <= 0;
        return new HarvesterWeakPointView(!destroyed && State == HarvesterCoreState.Stage3, destroyed);
    }

    /// <summary>A player starts using a box; ignored while that is not usable or someone else is at it.</summary>
    /// <param name="box">Box index.</param>
    /// <param name="use">The hatch or the place for the cell.</param>
    /// <param name="player">User id of the player.</param>
    /// <param name="at">Server world time of the press.</param>
    /// <returns>Whether the player uses it now.</returns>
    public bool Hold(int box, HarvesterBoxUse use, long player, double at)
    {
        if (!double.IsFinite(at) || _boxes[box].Hold is not null || _boxes[box].Interaction(use) != CurrentInteractionState.Idle)
        {
            return false;
        }

        _boxes[box] = _boxes[box] with { Hold = new HarvesterBoxHold(use, player, at) };
        return true;
    }

    /// <summary>A player lets go of the box they use before it succeeded: it is usable again.</summary>
    /// <param name="player">User id of the player.</param>
    /// <returns>Whether the player used one.</returns>
    public bool Release(long player)
    {
        int box = Array.FindIndex(_boxes, state => state.Hold?.Player == player);
        if (box < 0)
        {
            return false;
        }

        _boxes[box] = _boxes[box] with { Hold = null };
        return true;
    }

    /// <summary>Hurts a weak point; ignored while its shutter is closed.</summary>
    /// <param name="weakPoint">Weak point index.</param>
    /// <param name="damage">The damage.</param>
    /// <returns>Whether that destroyed it.</returns>
    public bool Hurt(int weakPoint, double damage)
    {
        if (!double.IsFinite(damage) || damage <= 0 || !WeakPoint(weakPoint).Active)
        {
            return false;
        }

        _health[weakPoint] -= damage;
        return _health[weakPoint] <= 0;
    }

    /// <summary>Moves the hatches and the core on.</summary>
    /// <param name="world">Server world time, in seconds.</param>
    public void Advance(double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        for (int box = 0; box < _boxes.Length; box++)
        {
            AdvanceBox(box, world);
        }

        _changesAt ??= State == HarvesterCoreState.Idle ? world + _core.Venting.IdleSeconds : null;
        if (State is HarvesterCoreState.Open)
        {
            return;
        }

        if (State != HarvesterCoreState.Opening && Destroyed == _health.Length)
        {
            Change(HarvesterCoreState.Opening, world + _core.OpeningSeconds);
        }
        else if (world >= _changesAt)
        {
            Next(world);
        }
        else if (State <= HarvesterCoreState.Stage3 && world >= _settledAt)
        {
            State = Stage;
        }
    }

    // What follows once the time of a state is over.
    private void Next(double world)
    {
        switch (State)
        {
            case HarvesterCoreState.VentingPrep:
                Change(HarvesterCoreState.Venting, world + _core.Venting.Seconds);
                break;
            case HarvesterCoreState.Venting:
                Ventings++;
                _settledAt = world + SettlingSeconds;
                Change(Stage < HarvesterCoreState.Stage3 ? Stage : HarvesterCoreState.Stage2, world + _core.Venting.IdleSeconds);
                break;
            case HarvesterCoreState.Opening:
                Change(HarvesterCoreState.Open, null);
                break;
            default:
                Change(HarvesterCoreState.VentingPrep, world + _core.Venting.WarningSeconds);
                break;
        }
    }

    // The Harvester's doors are open while the core vents.
    private void Change(HarvesterCoreState state, double? until)
    {
        (State, _changesAt) = (state, until);
        foreach (int door in _ventDoors)
        {
            _doors.Vent(door, state == HarvesterCoreState.Venting);
        }
    }

    // A hatch opens for some seconds, but it waits for a player who puts a cell in. It closes over the cell.
    private void AdvanceBox(int box, double world)
    {
        HarvesterBoxView view = _boxes[box];
        if (view.Hold is { } hold)
        {
            if (world >= Design(box).Interaction(hold.Use).EndsAt(hold.PressedAt))
            {
                Succeed(box, hold, world);
            }

            return;
        }

        if (_hatchesChangeAt[box] is not { } at || world < at)
        {
            return;
        }

        switch (view.Hatch)
        {
            case HarvesterBoxState.Opening:
                Move(box, HarvesterBoxState.Open, world + Design(box).OpenSeconds);
                break;
            case HarvesterBoxState.Open:
                Move(box, HarvesterBoxState.Closing, world + HarvesterCoreClasses.HatchSeconds);
                break;
            default:
                Move(box, view.Loaded ? HarvesterBoxState.Loaded : HarvesterBoxState.Closed, null);
                break;
        }
    }

    private void Succeed(int box, HarvesterBoxHold hold, double world)
    {
        _boxes[box] = _boxes[box] with { Hold = null };
        if (hold.Use == HarvesterBoxUse.Hatch)
        {
            Move(box, HarvesterBoxState.Opening, world + HarvesterCoreClasses.HatchSeconds);
        }
        else if (_take(hold.Player, box))
        {
            // Otherwise the cell left their hands meanwhile, and the box stays empty.
            _boxes[box] = _boxes[box] with { Loaded = true };
            _loaders[box] = hold.Player;
            Move(box, HarvesterBoxState.Closing, world + HarvesterCoreClasses.HatchSeconds);
        }
    }

    private void Move(int box, HarvesterBoxState hatch, double? until)
    {
        _boxes[box] = _boxes[box] with { Hatch = hatch };
        _hatchesChangeAt[box] = until;
    }
}
