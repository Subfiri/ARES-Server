using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A player leaving through an open hatch.</summary>
/// <param name="Player">User id of the player.</param>
/// <param name="PressedAt">Server world time of the press.</param>
public readonly record struct HatchExit(long Player, double PressedAt);

/// <summary>A player who left the raid through a hatch.</summary>
/// <param name="Hatch">Hatch index.</param>
/// <param name="PressedAt">Server world time of the press on its extraction interaction.</param>
/// <param name="At">Server world time the interaction succeeded: the player is out.</param>
public readonly record struct HatchDeparture(int Hatch, double PressedAt, double At);

/// <summary>A raider hatch's state in one raid.</summary>
/// <param name="State">Closed, ready (open), or disabled in a raid that leaves the hatches out.</param>
/// <param name="ChangedAt">Server world time the state started, in seconds.</param>
/// <param name="UnlockedAt">Server world time its unlock interaction was pressed, while that press runs; otherwise null.</param>
/// <param name="Exit">The player leaving through it now, or null.</param>
public readonly record struct HatchState(ExtractionState State, double ChangedAt, double? UnlockedAt = null, HatchExit? Exit = null)
{
    /// <summary>State of the unlock interaction: usable while the hatch is closed.</summary>
    public CurrentInteractionState Unlock => (State, UnlockedAt) switch
    {
        (ExtractionState.Closed, null) => CurrentInteractionState.Idle,
        (ExtractionState.Closed, _) => CurrentInteractionState.Ongoing,
        (ExtractionState.Disabled, _) => CurrentInteractionState.Disabled,
        _ => CurrentInteractionState.SuccessDisabled,
    };

    /// <summary>State of the extraction interaction: usable while the hatch is open, by one player at a time.</summary>
    public CurrentInteractionState Extract => (State, Exit) switch
    {
        (ExtractionState.Ready, null) => CurrentInteractionState.Idle,
        (ExtractionState.Ready, _) => CurrentInteractionState.Ongoing,
        _ => CurrentInteractionState.Disabled,
    };
}

/// <summary>
/// Raider hatch state of one raid, shared by its connections. Every hatch starts closed. An unlock press opens it once
/// the press has run; players then leave through it one after the other, each on their own. It closes when its open time
/// is over, after the player leaving at that moment is out, and can be unlocked again. In a raid whose round leaves the
/// hatches out they are all disabled, and no key opens them.
/// </summary>
public sealed class HatchStates
{
    private readonly ExtractionHatch _hatch;
    private readonly double _openSeconds;
    private readonly HatchState[] _states;
    private readonly Dictionary<long, HatchDeparture> _departures = [];

    /// <summary>Sets each hatch to its start state.</summary>
    /// <param name="hatch">What the hatches share: their interactions.</param>
    /// <param name="openSeconds">Seconds an unlocked hatch stays open.</param>
    /// <param name="count">Number of hatches.</param>
    /// <param name="inService">Whether the raid's round has the hatches.</param>
    public HatchStates(ExtractionHatch hatch, double openSeconds, int count, bool inService = true)
    {
        _hatch = hatch ?? throw new ArgumentNullException(nameof(hatch));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(openSeconds);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        _openSeconds = openSeconds;
        _states = [.. Enumerable.Repeat(new HatchState(inService ? ExtractionState.Closed : ExtractionState.Disabled, 0), count)];
    }

    /// <summary>A hatch's state.</summary>
    /// <param name="index">Hatch index.</param>
    /// <returns>The state.</returns>
    public HatchState Get(int index) => _states[index];

    /// <summary>How a player left through a hatch.</summary>
    /// <param name="player">User id.</param>
    /// <returns>The departure, or null while the player has not left through one.</returns>
    public HatchDeparture? Departure(long player) => _departures.TryGetValue(player, out HatchDeparture departure) ? departure : null;

    /// <summary>Unlocks a closed hatch; ignored while it is open or its unlock already runs.</summary>
    /// <param name="index">Hatch index.</param>
    /// <param name="at">Server world time of the press, in seconds.</param>
    /// <returns>Whether the unlock started.</returns>
    public bool Unlock(int index, double at)
    {
        HatchState state = _states[index];
        if (!double.IsFinite(at) || state is not { State: ExtractionState.Closed, UnlockedAt: null })
        {
            return false;
        }

        _states[index] = state with { UnlockedAt = at };
        return true;
    }

    /// <summary>A player starts leaving through an open hatch; ignored while another player does or its open time is over.</summary>
    /// <param name="index">Hatch index.</param>
    /// <param name="player">User id of the player.</param>
    /// <param name="at">Server world time of the press, in seconds.</param>
    /// <returns>Whether the player started leaving.</returns>
    public bool Extract(int index, long player, double at)
    {
        HatchState state = _states[index];
        if (!double.IsFinite(at) || state is not { State: ExtractionState.Ready, Exit: null } || at >= state.ChangedAt + _openSeconds)
        {
            return false;
        }

        _states[index] = state with { Exit = new HatchExit(player, at) };
        return true;
    }

    /// <summary>Stops a player leaving through a hatch before they are out; the hatch is usable again.</summary>
    /// <param name="index">Hatch index.</param>
    /// <param name="player">User id of the player.</param>
    public void CancelExit(int index, long player)
    {
        if (_states[index].Exit?.Player == player)
        {
            _states[index] = _states[index] with { Exit = null };
        }
    }

    /// <summary>
    /// Moves the hatches on to where the time puts them, each change at its exact time: an unlocked one opens once its
    /// press has run, a leaving player is out once theirs has, and an open one closes at the end of its open time.
    /// </summary>
    /// <param name="at">Server world time, in seconds.</param>
    public void Advance(double at)
    {
        if (!double.IsFinite(at))
        {
            return;
        }

        for (int index = 0; index < _states.Length; index++)
        {
            HatchState state = _states[index];
            if (state is { State: ExtractionState.Closed, UnlockedAt: { } unlocked } && at >= _hatch.Unlock.EndsAt(unlocked))
            {
                state = new HatchState(ExtractionState.Ready, _hatch.Unlock.EndsAt(unlocked));
            }

            double closes = state.ChangedAt + _openSeconds;
            if (state is { State: ExtractionState.Ready, Exit: { } exit } && at >= _hatch.Extract.EndsAt(exit.PressedAt))
            {
                double left = _hatch.Extract.EndsAt(exit.PressedAt);
                _departures[exit.Player] = new HatchDeparture(index, exit.PressedAt, left);
                closes = Math.Max(closes, left);
                state = state with { Exit = null };
            }

            if (state is { State: ExtractionState.Ready, Exit: null } && at >= closes)
            {
                state = new HatchState(ExtractionState.Closed, closes);
            }

            _states[index] = state;
        }
    }
}
