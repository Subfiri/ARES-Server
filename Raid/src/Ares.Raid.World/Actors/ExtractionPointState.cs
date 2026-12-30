using Ares.Common.Game;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>An extraction point's extraction timer (<c>FExtractionInfo</c>).</summary>
/// <param name="StartedAt">Server world time the extraction became possible, in seconds; the settings' "no extraction"
/// time once the extraction point has closed.</param>
/// <param name="Seconds">Seconds from that time until it leaves (its doors closed).</param>
public readonly record struct ExtractionTimer(double StartedAt, double Seconds);

/// <summary>The press that called an extraction point.</summary>
/// <param name="Button">The call button, as an index in <see cref="ExtractionPointModel.Buttons"/>.</param>
/// <param name="Player">User id of the player who pressed it.</param>
/// <param name="PressedAt">Server world time of the press.</param>
public readonly record struct ExtractionCall(int Button, long Player, double PressedAt)
{
    /// <summary>Server world time the press has run: the button's alignment and the settings' hold after it.</summary>
    /// <param name="model">What the extraction point's kind shares.</param>
    /// <returns>The time.</returns>
    public double EndsAt(ExtractionPointModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if ((uint)Button >= (uint)model.Buttons.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(model), Button, "Button index is out of range for extraction point model.");
        }

        return PressedAt + model.Buttons[Button].AlignmentSeconds + model.Settings.SummonHoldSeconds;
    }
}

/// <summary>A descend switch hold on a ready extraction point.</summary>
/// <param name="Button">The switch, as an index in <see cref="ExtractionPointModel.Buttons"/>.</param>
/// <param name="Player">User id of the player who holds it.</param>
/// <param name="PressedAt">Server world time of the press: the character starts lining up with the switch.</param>
/// <param name="Holding">Whether the hold itself runs (the alignment is over).</param>
public readonly record struct ExtractionDescent(int Button, long Player, double PressedAt, bool Holding = false)
{
    /// <summary>Server world time the hold starts: the switch's alignment after the press.</summary>
    /// <param name="model">What the extraction point's kind shares.</param>
    /// <returns>The time.</returns>
    public double HoldStartsAt(ExtractionPointModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if ((uint)Button >= (uint)model.Buttons.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(model), Button, "Button index is out of range for extraction point model.");
        }

        return PressedAt + model.Buttons[Button].AlignmentSeconds;
    }

    /// <summary>Server world time the hold succeeds: the settings' extraction hold after its start.</summary>
    /// <param name="model">What the extraction point's kind shares.</param>
    /// <returns>The time.</returns>
    public double EndsAt(ExtractionPointModel model) => HoldStartsAt(model) + model.Settings.ExtractionHoldSeconds;
}

/// <summary>An extraction point's state in one raid.</summary>
/// <param name="State">Its state.</param>
/// <param name="ChangedAt">Server world time the state started, in seconds; null while it keeps its start state.</param>
/// <param name="Call">The press that called it: running while it is still closed, done from its arrival until it has left; otherwise null.</param>
public readonly record struct ExtractionPointState(ExtractionState State, double? ChangedAt, ExtractionCall? Call = null)
{
    /// <summary>The descend hold under way while the extraction point is ready, or null.</summary>
    public ExtractionDescent? Descent { get; init; }

    /// <summary>The descend hold that sent the extraction point off, until it is ready again; null when it left on its own.</summary>
    public ExtractionDescent? Departed { get; init; }

    /// <summary>Whether a descend hold ran here: the descend switches send their hold start time from then on.</summary>
    public bool HoldRan { get; init; }

    /// <summary>Server world time the extraction point was last ready, once it is closing or has left; null otherwise.</summary>
    public double? ReadyAt { get; init; }

    /// <summary>Server world time its doors last started closing, once they did; null from its next arrival on.</summary>
    public double? ClosingAt { get; init; }

    /// <summary>
    /// Server world time the extraction point was shut down for the rest of the raid, or null. One that was called before
    /// still comes and leaves, and is disabled from then on; any other is disabled at once.
    /// </summary>
    public double? ShutAt { get; init; }

    /// <summary>The clock of an airshaft's fan (see <see cref="AirshaftFan"/>); 0, the start of the server's world time, until it is first called.</summary>
    public double FanSyncedAt { get; init; }

    /// <summary>Whether players can leave with the extraction point: its doors are open, or closing with them inside.</summary>
    public bool CanExtract => State is ExtractionState.Ready or ExtractionState.Closing;

    /// <summary>
    /// Seconds a ready extraction point stays open when nobody descends: the raid settings' extraction time, or less when it
    /// is shut down (at most the settings' shutdown time after that, or after it got ready if that is later).
    /// </summary>
    /// <param name="readyAt">Server world time it got ready.</param>
    /// <param name="model">What the extraction point's kind shares.</param>
    /// <param name="raid">The raid settings: the extraction time.</param>
    /// <returns>The seconds.</returns>
    public double OpenSeconds(double readyAt, ExtractionPointModel model, RaidSettings raid)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(raid);
        return ShutAt is { } shutAt
            ? Math.Min(raid.ExtractionSeconds, Math.Max(shutAt - readyAt, 0) + model.Settings.ShutdownMaxExtractionSeconds)
            : raid.ExtractionSeconds;
    }

    /// <summary>
    /// The extraction timer: it starts when the extraction point is ready and lasts until it closes by itself, plus the
    /// doors' closing; once the doors start closing it ends when they are closed, and after that it keeps its length
    /// with no start.
    /// </summary>
    /// <param name="model">What the extraction point's kind shares.</param>
    /// <param name="raid">The raid settings: the extraction time.</param>
    /// <returns>The timer, or null.</returns>
    public ExtractionTimer? Timer(ExtractionPointModel model, RaidSettings raid)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(raid);
        return (State, ChangedAt, ReadyAt, ClosingAt) switch
        {
            (ExtractionState.Ready, { } readyAt, _, _) => new ExtractionTimer(readyAt, OpenSeconds(readyAt, model, raid) + model.DoorsSeconds),
            (ExtractionState.Closing, _, { } readyAt, { } closingAt) => new ExtractionTimer(readyAt, closingAt - readyAt + model.DoorsSeconds),
            (ExtractionState.Closed or ExtractionState.Disabled, _, { } readyAt, { } closingAt) => new ExtractionTimer(model.NoExtractionStartedTime, closingAt - readyAt + model.DoorsSeconds),
            _ => null,
        };
    }

    /// <summary>States of the extraction point's buttons, in <see cref="ExtractionPointModel.Buttons"/> order.</summary>
    /// <remarks>
    /// The call buttons are usable while the extraction point is closed; the pressed one runs, and has succeeded (unusable)
    /// from the arrival until it closes, while any other is disabled. The descend switches are usable once it is ready; the
    /// held one runs, and the one that sent it off has succeeded (unusable) until it is ready again. Repair buttons stay
    /// disabled, and so are the other buttons of an extraction point that is shut down.
    /// </remarks>
    /// <param name="model">What the extraction point's kind shares: its buttons.</param>
    /// <returns>The button states.</returns>
    public IReadOnlyList<CurrentInteractionState> Buttons(ExtractionPointModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return [.. model.Buttons.Select(ButtonState)];
    }

    /// <summary>
    /// Hold start time each button sends, in <see cref="ExtractionPointModel.Buttons"/> order: none (null) before a descend
    /// hold ran; then on the descend switches the hold's start while it runs, otherwise the "no hold" time.
    /// </summary>
    /// <param name="model">What the extraction point's kind shares.</param>
    /// <returns>The hold start times.</returns>
    public IReadOnlyList<double?> HoldStarts(ExtractionPointModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        double?[] starts = new double?[model.Buttons.Length];
        for (int index = 0; index < starts.Length; index++)
        {
            starts[index] = HoldRan && model.Buttons[index].Role == ExtractionButtonRole.Descend
                ? Descent is { Holding: true } descent && descent.Button == index ? descent.HoldStartsAt(model) : model.NoHoldStartedTime
                : null;
        }

        return starts;
    }

    private CurrentInteractionState ButtonState(ExtractionButton button, int index) => button.Role switch
    {
        ExtractionButtonRole.Summon => State switch
        {
            ExtractionState.Closed => Call?.Button == index ? CurrentInteractionState.Ongoing : CurrentInteractionState.Idle,
            ExtractionState.Requested or ExtractionState.Arriving or ExtractionState.Ready or ExtractionState.Closing when Call?.Button == index =>
                CurrentInteractionState.SuccessDisabled,
            _ => CurrentInteractionState.Disabled,
        },
        ExtractionButtonRole.Descend when State == ExtractionState.Ready =>
            Descent?.Button == index ? CurrentInteractionState.Ongoing : CurrentInteractionState.Idle,
        ExtractionButtonRole.Descend when Departed?.Button == index => CurrentInteractionState.SuccessDisabled,
        _ => CurrentInteractionState.Disabled,
    };
}
