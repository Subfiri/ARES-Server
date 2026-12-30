using Ares.Common.Game;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>Players inside an extraction point when it left (its doors closed).</summary>
/// <param name="At">Server world time the doors started closing, in seconds.</param>
/// <param name="ClosedAt">Server world time they were closed.</param>
/// <param name="Players">User ids of the players inside its extraction zone once the doors closed.</param>
public sealed record ExtractionDeparture(double At, double ClosedAt, IReadOnlyList<long> Players);

/// <summary>
/// State of one raid's extraction points, shared by its connections. Every one starts closed with only its call buttons
/// usable. A press on a call button of a closed one calls it: once the press has run (the button's alignment and the
/// settings' summon hold) its elevator or train arrives, or its fan brakes, and it is ready (doors open, descend switches
/// usable) the raid settings' extraction ready time later, but not before a train is in. A held descend switch (its
/// alignment, then the settings' extraction hold) closes the doors; so does the end of the raid settings' extraction time
/// with nobody descending. The extraction point has left (closed, callable again) once the doors have closed. During the raid
/// they shut down for good, one after the other (<see cref="ExtractionPointShutdowns"/>).
/// </summary>
public sealed class ExtractionStates
{
    private readonly RaidSettings _raid;
    private readonly ExtractionPointModel[] _models;
    private readonly ExtractionPointState[] _states;
    private readonly ExtractionDeparture?[] _departures;

    /// <summary>Sets each extraction point to its start state.</summary>
    /// <param name="points">The raid's extraction points.</param>
    /// <param name="raid">The raid settings: the extraction ready and extraction times.</param>
    public ExtractionStates(IReadOnlyList<ExtractionPoint> points, RaidSettings raid)
    {
        ArgumentNullException.ThrowIfNull(points);
        _raid = raid ?? throw new ArgumentNullException(nameof(raid));
        _models = [.. points.Select(point => point.Model)];
        _states = [.. Enumerable.Repeat(new ExtractionPointState(ExtractionState.Closed, null), points.Count)];
        _departures = new ExtractionDeparture?[points.Count];
    }

    /// <summary>An extraction point's state.</summary>
    /// <param name="index">Its index.</param>
    /// <returns>The state.</returns>
    public ExtractionPointState Get(int index) => _states[index];

    /// <summary>States of an extraction point's buttons, in <see cref="ExtractionPointModel.Buttons"/> order.</summary>
    /// <param name="index">Its index.</param>
    /// <returns>The button states.</returns>
    public IReadOnlyList<CurrentInteractionState> Buttons(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _states.Length);
        return _states[index].Buttons(_models[index]);
    }

    /// <summary>The players inside an extraction point when it last left.</summary>
    /// <param name="index">Its index.</param>
    /// <returns>The departure, or null before it first left.</returns>
    public ExtractionDeparture? Departure(int index) => _departures[index];

    /// <summary>Calls a closed extraction point; ignored while it is not closed or its call already runs.</summary>
    /// <param name="index">Its index.</param>
    /// <param name="button">The call button, as an index in <see cref="ExtractionPointModel.Buttons"/>.</param>
    /// <param name="player">User id of the caller.</param>
    /// <param name="at">Server world time of the press, in seconds.</param>
    /// <returns>The call, or null when it was not applied.</returns>
    public ExtractionCall? Call(int index, int button, long player, double at)
    {
        ExtractionPointState state = _states[index];
        if (!double.IsFinite(at) || state is not { State: ExtractionState.Closed, Call: null } || _models[index].Buttons[button].Role != ExtractionButtonRole.Summon)
        {
            return null;
        }

        ExtractionCall call = new(button, player, at);
        _states[index] = state with { Call = call };
        return call;
    }

    /// <summary>Starts a hold on a descend switch of a ready extraction point; ignored while another hold runs.</summary>
    /// <param name="index">Its index.</param>
    /// <param name="button">The switch, as an index in <see cref="ExtractionPointModel.Buttons"/>.</param>
    /// <param name="player">User id of the player.</param>
    /// <param name="at">Server world time of the press, in seconds.</param>
    /// <returns>Whether the hold started.</returns>
    public bool Descend(int index, int button, long player, double at)
    {
        ExtractionPointState state = _states[index];
        if (!double.IsFinite(at) || state.State != ExtractionState.Ready || state.Descent is not null || _models[index].Buttons[button].Role != ExtractionButtonRole.Descend)
        {
            return false;
        }

        _states[index] = state with { Descent = new ExtractionDescent(button, player, at), HoldRan = true };
        return true;
    }

    /// <summary>Stops a player's descend hold before it succeeded; the switch is usable again.</summary>
    /// <param name="index">The extraction point's index.</param>
    /// <param name="player">User id of the player.</param>
    /// <returns>Whether a hold of that player stopped.</returns>
    public bool CancelDescent(int index, long player)
    {
        ExtractionPointState state = _states[index];
        if (state.Descent?.Player != player)
        {
            return false;
        }

        _states[index] = state with { Descent = null };
        return true;
    }

    /// <summary>
    /// Shuts an extraction point down for the rest of the raid; does nothing once it is. One that is closed and not called is
    /// disabled at once. One that was called still comes, or stays ready for at most the settings' shutdown time, and is
    /// disabled once it has left.
    /// </summary>
    /// <param name="index">Its index.</param>
    /// <param name="at">Server world time, in seconds.</param>
    public void ShutDown(int index, double at)
    {
        ExtractionPointState state = _states[index];
        if (!double.IsFinite(at) || state.ShutAt is not null)
        {
            return;
        }

        _states[index] = state is { State: ExtractionState.Closed, Call: null }
            ? Disabled(_models[index], state with { ShutAt = at }, at)
            : state with { ShutAt = at };
    }

    /// <summary>
    /// Moves the extraction points on to where the time puts them, each change at its exact time: called ones arrive once the
    /// call press has run and are ready after the arrival time; a ready one starts closing when a descend hold succeeds or
    /// its extraction time is over, whichever comes first, and has left once its doors have closed.
    /// </summary>
    /// <param name="at">Server world time, in seconds.</param>
    /// <param name="inside">User ids of the players inside an extraction zone, by extraction point index; asked when its
    /// doors have closed.</param>
    public void Advance(double at, Func<int, IReadOnlyList<long>>? inside = null)
    {
        if (!double.IsFinite(at))
        {
            return;
        }

        for (int index = 0; index < _states.Length; index++)
        {
            ExtractionPointModel model = _models[index];
            ExtractionPointState state = _states[index];
            if (state is { State: ExtractionState.Closed, Call: { } call } && at >= call.EndsAt(model))
            {
                state = Arriving(model, state, call.EndsAt(model));
            }

            if (state is { State: ExtractionState.Arriving, ChangedAt: { } arriving } && at >= arriving + ReadySeconds(model))
            {
                state = state with { State = ExtractionState.Ready, ChangedAt = arriving + ReadySeconds(model), Departed = null };
            }

            if (state is { State: ExtractionState.Ready, ChangedAt: { } ready })
            {
                state = Open(model, state, ready, at);
            }

            if (state is { State: ExtractionState.Closing, ChangedAt: { } closingAt } && at >= closingAt + model.DoorsSeconds)
            {
                double closedAt = closingAt + model.DoorsSeconds;
                state = state.ShutAt is null
                    ? state with { State = ExtractionState.Closed, ChangedAt = closedAt, Call = null }
                    : Disabled(model, state with { Call = null }, closedAt);
                _departures[index] = new ExtractionDeparture(closingAt, closedAt, inside?.Invoke(index) ?? []);
            }

            _states[index] = state;
        }
    }

    private static ExtractionPointState Arriving(ExtractionPointModel model, ExtractionPointState state, double at) => state with
    {
        State = ExtractionState.Arriving,
        ChangedAt = at,
        ReadyAt = null,
        ClosingAt = null,
        FanSyncedAt = model.Fan is { } fan ? AirshaftFan.LastTurn(fan, state.FanSyncedAt, at) : state.FanSyncedAt,
    };

    // Its fan, which turned until now, stops for good.
    private static ExtractionPointState Disabled(ExtractionPointModel model, ExtractionPointState state, double at) => state with
    {
        State = ExtractionState.Disabled,
        ChangedAt = at,
        FanSyncedAt = model.Fan is { } fan ? AirshaftFan.TurnAt(fan, state.FanSyncedAt, at) : state.FanSyncedAt,
    };

    private double ReadySeconds(ExtractionPointModel model) => Math.Max(_raid.ExtractionReadySeconds, model.ArrivalSeconds);

    // A ready extraction point: it stays open, or starts closing, which starts its fan again.
    private ExtractionPointState Open(ExtractionPointModel model, ExtractionPointState state, double ready, double at)
    {
        double timeout = ready + state.OpenSeconds(ready, model, _raid);
        ExtractionDescent? descent = state.Descent;
        double closing = descent is { } held && held.EndsAt(model) < timeout ? held.EndsAt(model) : timeout;
        if (at < closing)
        {
            return descent is { Holding: false } aligning && at >= aligning.HoldStartsAt(model) ? state with { Descent = aligning with { Holding = true } } : state;
        }

        return state with
        {
            State = ExtractionState.Closing,
            ChangedAt = closing,
            ReadyAt = ready,
            ClosingAt = closing,
            Descent = null,
            Departed = descent is { } done && done.EndsAt(model).Equals(closing) ? done : null,
            FanSyncedAt = model.Fan is null ? state.FanSyncedAt : closing,
        };
    }
}
