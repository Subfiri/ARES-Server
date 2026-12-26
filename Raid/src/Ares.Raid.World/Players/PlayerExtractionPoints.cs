using Ares.Common.Game.Enemies;
using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// The extraction points as one player sees them: the state and buttons of each one whose level the client has, on its own
/// channel, the player's calls, and the player's descend hold. A called or leaving one is loud to the raid's ARCs.
/// </summary>
internal sealed class PlayerExtractionPoints : ITimedFamily
{
    private readonly ChannelRange _channels;
    private readonly ExtractionCatalog _catalog;
    private Dictionary<int, (PointChannel State, ReliableKey[] Keys)> _delivered = [];
    private Dictionary<int, ExtractionPointState> _states = [];
    private HashSet<int> _failed = [];
    private BoundedLog _requests = new(PlayerChannels.InteractionRequestLog);
    private BoundedLog _changes = new(PlayerChannels.InteractionRequestLog);

    // This player's descend hold: the extraction point, the switch (index in its buttons), the input frame of the
    // press and its server world time.
    private (ExtractionPoint Point, int Button, uint Frame, double PressedAt)? _descent;

    /// <summary>Creates the extraction points of a connection that has none yet.</summary>
    /// <param name="channels">Their channels, one each.</param>
    /// <param name="catalog">The map's extraction points.</param>
    public PlayerExtractionPoints(ChannelRange channels, ExtractionCatalog catalog)
    {
        _channels = channels;
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    }

    private enum PointChannel
    {
        Closed,
        Exporting,
        Opening,
        Open,
        Closing,
    }

    /// <summary>Extraction points whose state and buttons this client has.</summary>
    public int Ready => _delivered.Values.Count(point => point.State == PointChannel.Open);

    /// <summary>
    /// States this client has, by extraction point index: the state (Called while the call press runs) and the
    /// server world time it started, with the descend switch held (+switch@press, ~hold@hold start once the hold runs)
    /// or, once the extraction point left, the one that sent it (^switch).
    /// </summary>
    public string States => string.Join(' ', _states.OrderBy(entry => entry.Key).Select(entry => Describe(_catalog.Points[entry.Key], entry.Value)));

    /// <summary>Calls of an extraction point by this player.</summary>
    public int Calls { get; private set; }

    /// <summary>State changes this client got, oldest first, as index:state@server time (see <see cref="States"/>).</summary>
    public IReadOnlyList<string> Changes => _changes;

    /// <summary>Descend holds started by this player.</summary>
    public int Descents { get; private set; }

    /// <summary>Descend holds this player stopped by moving.</summary>
    public int CancelledDescents { get; private set; }

    /// <summary>Descend holds of this player that sent an extraction point off.</summary>
    public int CompletedDescents { get; private set; }

    /// <summary>Requests received on extraction point buttons, oldest first, as extraction point/button request@input frame.</summary>
    public IReadOnlyList<string> Requests => _requests;

    /// <summary>Whether the client has every extraction point it can have, so that it knows them by their ids.</summary>
    /// <returns>True once their channels are open, but for those that failed.</returns>
    public bool Delivered() => _catalog.Points.All(point => _failed.Contains(point.Index) || Open(point));

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerExtractionPoints copy = (PlayerExtractionPoints)MemberwiseClone();
        copy._delivered = new Dictionary<int, (PointChannel, ReliableKey[])>(_delivered);
        copy._states = new Dictionary<int, ExtractionPointState>(_states);
        copy._failed = [.. _failed];
        copy._requests = _requests.Copy();
        copy._changes = _changes.Copy();
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel)
    {
        if (_channels.IndexOf(channel) is not { } point)
        {
            return false;
        }

        _failed.Add(point);
        return true;
    }

    /// <inheritdoc />
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        RaidWorld raid = player.Raid;
        if (raid.Extraction.ByButton(request.Target) is not { } target)
        {
            return false;
        }

        if (!repeated)
        {
            _requests.Add($"{target.Point.Name}/{target.Button.Component} {request.Request}@{request.Frame}");
        }

        // A press on a call button of a closed extraction point calls it. The client runs the press itself (the button
        // is focused and usable in its pawn frames); no frame may reset it until its ending has played.
        // A press on a descend switch of a ready one starts its hold, which the client runs the same way
        // (lining up, then holding); the server ends it.
        double at = raid.WorldSeconds(now);
        if ((request.Request & PendulumInput.PressRequest) != 0 && Callable(player, request.Target) is { } called
            && raid.ExtractionStates.Call(called.Point.Index, called.Button, player.Member.Id, at) is { } call)
        {
            Calls++;
            double started = call.PressedAt + called.Point.Model.Buttons[called.Button].AlignmentSeconds;
            player.ShowInteraction(new PawnInteraction(request.Target, LastInteractionEvent.AlignmentStarted, call.PressedAt, call.PressedAt, started, 0,
                Animation: called.Point.Animations[called.Button]), call.EndsAt(called.Point.Model));
            player.ExtendFrameHold(now + (call.EndsAt(called.Point.Model) - call.PressedAt) + PlayerChannels.BreachEndingSeconds);
        }
        else if ((request.Request & PendulumInput.PressRequest) != 0 && _descent is null && Descendable(player, request.Target) is { } descend
            && raid.ExtractionStates.Descend(descend.Point.Index, descend.Button, player.Member.Id, at))
        {
            Descents++;
            _descent = (descend.Point, descend.Button, request.Frame, at);
            // The descend hold immobilizes the character, which blocks reloading; the call button's press does not.
            player.Member.Weapons.InteractionBlocksReload(request.Frame);
            double started = at + descend.Point.Model.Buttons[descend.Button].AlignmentSeconds;
            player.ShowInteraction(new PawnInteraction(request.Target, LastInteractionEvent.AlignmentStarted, at, at, started, 0,
                Animation: descend.Point.Animations[descend.Button], Immobilizes: true), null);
        }

        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target) => Callable(player, target) is not null || Descendable(player, target) is not null;

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) => player.Raid.Extraction.ByButton(target) is not null;

    /// <inheritdoc />
    public bool UsableWhileDowned(IPlayerChannelsContext player, ulong target) =>
        player.Raid.Extraction.ByButton(target) is { } found && DownedInteractable.Allows(found.Point.ActorClass, found.Button.Component);

    /// <inheritdoc />
    public bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target) =>
        player.Raid.Extraction.ByButton(target) is { } found && Open(found.Point);

    /// <inheritdoc />
    public bool HoldsFrames(IPlayerChannelsContext player) => _descent is not null;

    /// <inheritdoc />
    /// <remarks>Watches the player's movement axes after the press frame of a descend hold.</remarks>
    public void FollowInput(IPlayerChannelsContext player, double now)
    {
        if (_descent is not { } descent || !player.MovedSince(descent.Frame) || !player.Raid.ExtractionStates.CancelDescent(descent.Point.Index, player.Member.Id))
        {
            return;
        }

        CancelledDescents++;
        _descent = null;
        player.ShownInteractionEvent(LastInteractionEvent.Failed);
    }

    /// <summary>The player left with an extraction point: their descend hold ends with it.</summary>
    public void Depart() => _descent = null;

    /// <summary>The player lets go of the descend switch, which another can hold then.</summary>
    /// <param name="player">The player's channels.</param>
    public void LetGo(IPlayerChannelsContext player)
    {
        if (_descent is not { } descent)
        {
            return;
        }

        player.Raid.ExtractionStates.CancelDescent(descent.Point.Index, player.Member.Id);
        _descent = null;
        player.ShownInteractionEvent(LastInteractionEvent.Failed);
    }

    /// <inheritdoc />
    /// <remarks>Its descend hold ends. A downed character keeps it: the descend switches are usable while downed.</remarks>
    public InterruptionOutcome Interrupt(IPlayerChannelsContext player, ReliableSender sender, Interruption cause, double now)
    {
        if (_descent is not null && cause == Interruption.Downed)
        {
            return InterruptionOutcome.GoesOn;
        }

        LetGo(player);
        return InterruptionOutcome.Nothing;
    }

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        // Gives the client each extraction point of the levels it has: exports its buttons by path, then opens its channel
        // with its state and the button states. The channel gets every later change, and closes when the level unloads.
        RaidWorld raid = player.Raid;
        Sound(raid, now);
        ServiceDescent(player, sender, now);
        foreach (ExtractionPoint point in _catalog.Points)
        {
            (PointChannel state, ReliableKey[] keys) = _delivered.GetValueOrDefault(point.Index, (PointChannel.Closed, []));
            if (Array.Exists(keys, sender.Pending))
            {
                continue;
            }

            int channel = _channels.Channel(point.Index);
            ExtractionPointState value = raid.ExtractionStates.Get(point.Index);
            bool wanted = player.LevelVisible(point.Placement.Cell) && !_failed.Contains(point.Index);
            switch (state)
            {
                case PointChannel.Closed when wanted:
                    (state, keys) = (PointChannel.Exporting, [.. raid.Extraction.ExportBunches(point).Select(sender.Queue)]);
                    break;
                case PointChannel.Exporting:
                    (state, keys) = (PointChannel.Opening, [sender.Queue(raid.Extraction.OpenBunch(point, channel, sender.NextSequence(channel), value,
                        raid.WorldSeconds(now)))]);
                    _states[point.Index] = value;
                    LogChange(point, value);
                    break;
                case PointChannel.Opening:
                    (state, keys) = (PointChannel.Open, []);
                    break;
                case PointChannel.Open when !player.LevelVisible(point.Placement.Cell):
                    (state, keys) = (PointChannel.Closing, [sender.Queue(Bunches.Close(channel, Bunches.LevelUnloaded))]);
                    _states.Remove(point.Index);
                    break;
                case PointChannel.Open when value != _states[point.Index]:
                    keys = raid.Extraction.UpdateBunch(point, channel, _states[point.Index], value) is { } update ? [sender.Queue(update)] : [];
                    _states[point.Index] = value;
                    LogChange(point, value);
                    break;
                case PointChannel.Closing:
                    (state, keys) = (PointChannel.Closed, []);
                    break;
            }

            _delivered[point.Index] = (state, keys);
        }
    }

    // An extraction point is loud from its call until its doors open, and again while they close as it leaves: ARCs in earshot hear it.
    private static void Sound(RaidWorld raid, double now)
    {
        foreach (ExtractionPoint point in raid.Extraction.Points)
        {
            ArcWorldNoise? noise = raid.ExtractionStates.Get(point.Index) switch
            {
                { State: ExtractionState.Closed, Call: not null } or { State: ExtractionState.Arriving } => ArcWorldNoise.ElevatorCall,
                { State: ExtractionState.Closing } => ArcWorldNoise.ElevatorDeparture,
                _ => null,
            };
            if (noise is { } loud)
            {
                raid.Arcs.HearWorldNoise(loud, point.Placement.Location, now);
            }
        }
    }

    private static string Describe(ExtractionPoint point, ExtractionPointState state)
    {
        bool called = state is { State: ExtractionState.Closed, Call: not null };
        string text = $"{point.Index}:{(called ? "Called" : state.State.ToString())}" + (state.ChangedAt is { } at ? $"@{PlayerChannels.Seconds(at)}" : string.Empty);
        if (state.Descent is { } descent)
        {
            text += $"+{point.Model.Buttons[descent.Button].Component}@{PlayerChannels.Seconds(descent.PressedAt)}"
                + (descent.Holding ? $"~hold@{PlayerChannels.Seconds(descent.HoldStartsAt(point.Model))}" : string.Empty);
        }
        else if (state.Departed is { } departed && state.State != ExtractionState.Ready)
        {
            text += $"^{point.Model.Buttons[departed.Button].Component}";
        }

        return text;
    }

    // Ends this player's descend hold once the extraction point moved on. When the hold sent it off, the character's
    // interactor gets the succeeded hold (the switch's animation set) and the end of the interaction, and no pawn frame
    // is sent until its ending has played; otherwise (it left on its own) the hold just stops.
    private void ServiceDescent(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        if (_descent is not var (point, pressed, _, pressedAt))
        {
            return;
        }

        RaidWorld raid = player.Raid;
        ExtractionPointState state = raid.ExtractionStates.Get(point.Index);
        if (state.Descent?.Player == player.Member.Id)
        {
            return;
        }

        if (state.Departed is { } departed && departed.Player == player.Member.Id && departed.PressedAt.Equals(pressedAt))
        {
            if (!player.InteractorExported)
            {
                return;
            }

            ulong button = point.Buttons[pressed];
            player.RunInteraction(new PawnInteraction(button, LastInteractionEvent.Succeeded, departed.PressedAt, departed.PressedAt, departed.HoldStartsAt(point.Model),
                player.NextInteractionSequence(), Animation: point.Animations[pressed]));
            sender.Queue(Bunches.Actor(ChannelLayout.Pawn, raid.State.InteractorCall(player.Player, FunctionNames.ClientEndInteractionSuccessfullyImplementation, button,
                point.Model.Buttons[pressed].Class).Write));
            player.ShownInteractionEvent(LastInteractionEvent.Succeeded);
            CompletedDescents++;
        }
        else
        {
            player.ShownInteractionEvent(LastInteractionEvent.Failed);
        }

        _descent = null;
        player.ExtendFrameHold(now + PlayerChannels.BreachEndingSeconds);
    }

    private void LogChange(ExtractionPoint point, ExtractionPointState state)
    {
        string entry = Describe(point, state);
        if (_changes.Count == 0 || _changes[^1] != entry)
        {
            _changes.Add(entry);
        }
    }

    private bool Open(ExtractionPoint point) => _delivered.GetValueOrDefault(point.Index).State == PointChannel.Open;

    // The extraction point of a call button this player may press, and the button's index: possessed, the extraction point on
    // this connection, closed and not called yet.
    private (ExtractionPoint Point, int Button)? Callable(IPlayerChannelsContext player, ulong button) =>
        player.Phase == DeliveryPhase.Possessed && player.Raid.Extraction.ByButton(button) is ({ } point, { Role: ExtractionButtonRole.Summon }) && Open(point)
        && player.Raid.ExtractionStates.Get(point.Index) is { State: ExtractionState.Closed, Call: null } ? (point, point.ButtonIndex(button)) : null;

    // The extraction point and switch of a descend switch this player may press: possessed, the extraction point on this
    // connection, ready and nobody holding a switch.
    private (ExtractionPoint Point, int Button)? Descendable(IPlayerChannelsContext player, ulong button) =>
        player.Phase == DeliveryPhase.Possessed && player.Raid.Extraction.ByButton(button) is ({ } point, { Role: ExtractionButtonRole.Descend }) && Open(point)
        && player.Raid.ExtractionStates.Get(point.Index) is { State: ExtractionState.Ready, Descent: null } ? (point, point.ButtonIndex(button)) : null;
}
