using System.Collections.Immutable;
using System.Globalization;
using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Journeys;
using Ares.Raid.World.Replication;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Players;

/// <summary>
/// The end of a player's round on the controller, step by step, until the end of the round or the fallback back to the
/// main menu: after a departure (once an extraction point left with the player inside, the player went out through a raider
/// hatch, or an operator extracted them), or after the death of their character, whose body stays in the raid.
/// </summary>
internal sealed partial class PlayerDeparture
{
    // ARES's own choice, not a game value: how long the server waits after the end-of-round transition for the client
    // to say it is ready for the end of the round before sending it back to the main menu instead.
    private const double FallbackSeconds = 20.0;

    // ARES's own choice too: the next part of the journey waits while more bunches than these are unconfirmed on the
    // controller's channel, about four parts, so that a long journey never fills the channel's queue.
    private const int MostWaiting = 36;

    // This player's departure (the extraction point's index, hatch or probe and its index, or operator, and the server world time
    // they left), or the server world time of their defeat; whether an operator asked for an extraction, the inventory at the end
    // of the round, the exports naming the controller's end-of-round component and the inventory's assets, and the server world
    // times of each end-of-round step.
    private (string Exit, double At)? _departure;
    private double? _defeatAt;
    private bool _requested;
    private EndOfRoundInventory? _inventory;
    private ImmutableArray<ReliableKey> _endOfRoundExports = [];
    private double? _transitionAt;
    private double? _readyAt;
    private double? _endAt;
    private double? _fallbackAt;

    // The journey, once its sending started, how many of its parts were sent, and whether the client was told that was all.
    private JourneyReport? _journey;
    private int _journeyParts;
    private bool _journeyComplete;

    /// <summary>Whether the player left the raid (extraction point, raider hatch or operator): their input no longer acts or moves in it.</summary>
    public bool Departed => _departure is not null;

    /// <summary>Whether the end-of-round transition started: the client may now say it is ready for the end of the round.</summary>
    public bool Transitioning => _transitionAt is not null;

    /// <summary>
    /// The departure as extraction point@server time it left (hatch or probe and its index for a raider hatch or MultiProbe point, operator@ for an operator
    /// extraction, death@ for a defeat), then each end-of-round step with its server time: transition (the client starts its end of round), ready (the client is ready
    /// for it), end (the end of round sent) or fallback (no ready in time: sent back to the main menu). Empty before a
    /// departure or defeat.
    /// </summary>
    public string Summary => Start is not { } start ? string.Empty : string.Join(' ', ((string?[])[
        start,
        _transitionAt is { } transition ? $"transition@{PlayerChannels.Seconds(transition)}" : null,
        _readyAt is { } ready ? $"ready@{PlayerChannels.Seconds(ready)}" : null,
        _endAt is { } end ? $"end@{PlayerChannels.Seconds(end)}" : null,
        _fallbackAt is { } fallback ? $"fallback@{PlayerChannels.Seconds(fallback)}" : null,
    ]).OfType<string>());

    private string? Start => _departure is { } departure
        ? $"{departure.Exit}@{PlayerChannels.Seconds(departure.At)}"
        : _defeatAt is { } defeat ? $"death@{PlayerChannels.Seconds(defeat)}" : null;

    /// <summary>Copies the departure for speculative packet processing; it holds values only.</summary>
    /// <returns>The copy.</returns>
    public PlayerDeparture Copy() => (PlayerDeparture)MemberwiseClone();

    /// <summary>An operator extracts the player: the departure follows at the next tick, without an extraction point.</summary>
    /// <returns>False when the player has already departed or an extraction is already on its way.</returns>
    public bool Request()
    {
        if (_departure is not null || _requested)
        {
            return false;
        }

        _requested = true;
        return true;
    }

    /// <summary>The client says it is ready for the end of the round; the first time counts.</summary>
    /// <param name="raid">The raid, whose clock gives the time.</param>
    public void Ready(RaidWorld raid) => _readyAt ??= raid.WorldSeconds(raid.Clock());

    /// <summary>
    /// Ends this player's round once an extraction point left with them inside (its doors closed) or they went out through a
    /// hatch or with a MultiProbe capsule: the extraction, the controller's end-of-round component and its quest progress, the experience earned,
    /// the transition to the end-of-round screen and the player's journey, a part per service. Once their character died and its client was
    /// shown the death, the defeat instead (<see cref="ServiceDefeat"/>). The client then collects its data and says when
    /// it is ready; the end of the round follows (after a defeat, with the defeat music first), and the client returns to
    /// the main menu by itself. A client that never says it is ready is sent back to the main menu.
    /// </summary>
    /// <param name="player">The player's channels.</param>
    /// <param name="families">The player's families: a descend hold, an exit through a hatch and the stay in a pod end with the departure.</param>
    /// <param name="sender">The connection's sender.</param>
    /// <param name="now">Raid clock.</param>
    public void Service(IPlayerChannelsContext player, PlayerFamilies families, ReliableSender sender, double now)
    {
        RaidWorld raid = player.Raid;
        double at = raid.WorldSeconds(now);
        if (_departure is null && _defeatAt is null)
        {
            if (player.Member.Vitals.IsDead)
            {
                if (player.LifeShown != PlayerStateStatus.Dead)
                {
                    return;
                }

                _defeatAt = at;
                player.ReleaseLoot();
                if (raid.IsOnboarding)
                {
                    return;
                }

                PrepareInventory(player, sender);
                LogLife(player, PlayerLifeLog.EndOfRoundComponentSent, at);
                return;
            }

            HatchDeparture? hatch = raid.HatchStates.Departure(player.Member.Id);
            MultiProbeDeparture? probe = raid.MultiProbeStates.Departure(player.Member.Id);
            ExtractionPoint? point = hatch is null && probe is null ? LeftWith(player, at) : null;
            (string Exit, double At)? left = hatch is { } through ? (string.Create(CultureInfo.InvariantCulture, $"hatch{through.Hatch}"), through.At)
                : probe is { } capsule ? (string.Create(CultureInfo.InvariantCulture, $"probe{capsule.Point}"), capsule.At)
                : point is not null ? (point.Index.ToString(CultureInfo.InvariantCulture), raid.ExtractionStates.Departure(point.Index)!.ClosedAt)
                : null;
            if ((left ?? (_requested ? ("operator", at) : null)) is not { } departure)
            {
                return;
            }

            _departure = departure;
            raid.LeftRaid(player.Member, point, departure.At);
            families.Of<PlayerExtractionPoints>().Depart();
            families.Of<PlayerHatches>().Depart(player);
            families.Of<PlayerMultiProbes>().Leave(player, now);
            player.Member.Depart();
            string type = hatch is not null ? raid.GameData.Map.ExtractionHatch.ExtractionType
                : probe is not null ? raid.GameData.Map.MultiProbeModel!.ExtractionType
                : point?.Model.ExtractionType ?? ScriptWiring.ElevatorExtractionType;
            player.QueueControllerCall(sender, FunctionNames.ClientNotifyExtracted, new Dictionary<string, object?> { [PropertyNames.ExtractionType] = new GameplayTag(type) });
            if (raid.IsOnboarding)
            {
                FinishOnboarding(player, sender, at);
            }
            else
            {
                PrepareInventory(player, sender);
            }

            return;
        }

        if (raid.IsOnboarding)
        {
            ServiceOnboarding(player, sender, at);
            return;
        }

        bool won = _defeatAt is null;
        if (_transitionAt is null)
        {
            if (_endOfRoundExports.Any(sender.Pending))
            {
                return;
            }

            if (won)
            {
                ServiceExtraction(player, sender);
            }
            else
            {
                LogLife(player, PlayerLifeLog.EndOfRoundComponentAcknowledged, at);
                ServiceDefeat(player, sender, at);
            }

            _transitionAt = at;
            return;
        }

        if (_endAt is not null || _fallbackAt is not null)
        {
            return;
        }

        ServiceJourney(player, sender, won, at);
        if (_readyAt is not null && (_journeyComplete || at >= _transitionAt + FallbackSeconds))
        {
            if (!won && raid.GameData.Data.GameplayTags.Find(GameNames.DownedTags.SessionDefeatMusic) is not null)
            {
                player.QueueControllerCall(sender, FunctionNames.ClientPlayMusicEvent, new Dictionary<string, object?>
                {
                    [PropertyNames.MusicEvent] = new GameplayTag(GameNames.DownedTags.SessionDefeatMusic),
                });
            }

            player.QueueControllerCall(sender, FunctionNames.ClientStartEndOfRound, new Dictionary<string, object?> { [PropertyNames.PlayerWon] = won });
            _endAt = at;
            LogDefeat(player, won, FunctionNames.ClientStartEndOfRound, at);
        }
        else if (at >= _transitionAt + FallbackSeconds)
        {
            // With an empty return reason.
            player.QueueControllerCall(sender, FunctionNames.ClientReturnToMainMenuWithTextReason, new Dictionary<string, object?> { [PropertyNames.ReturnReason] = "" });
            _fallbackAt = at;
            LogDefeat(player, won, FunctionNames.ClientReturnToMainMenuWithTextReason, at);
        }
    }

    // A step of the death exit goes in the raid's life log; an extraction's steps do not.
    private static void LogDefeat(IPlayerChannelsContext player, bool won, string step, double at)
    {
        if (!won)
        {
            LogLife(player, step, at);
        }
    }

    private static void LogLife(IPlayerChannelsContext player, string step, double at) => player.Raid.LifeLog.Add(player.Member.Id, step, at);

    // The experience the player earned in the raid, for the client's end-of-round screen: the experience of each category,
    // then the extraction bonus as a share of their sum, which only an extracted player gets, and the one of the player's Expeditions.
    private static void QueueExperience(IPlayerChannelsContext player, ReliableSender sender)
    {
        ExperienceReport report = player.Member.Experience.Report;
        object?[] entries = [.. report.Entries.Select(entry => new Dictionary<string, object?>
        {
            [PropertyNames.CategoryId] = entry.CategoryId,
            [PropertyNames.XpAmount] = entry.Amount,
        })];
        object?[] rewards =
        [
            .. new (ExperienceRewardSource Source, double? Bonus)[]
            {
                (ExperienceRewardSource.ExtractionBoost, report.ExtractionBonus), (ExperienceRewardSource.ExpeditionBoost, report.ExpeditionBonus),
            }.Where(reward => reward.Bonus is not null).Select(reward => new Dictionary<string, object?>
            {
                [PropertyNames.Reason] = (ulong)reward.Source,
                [PropertyNames.XpMultiplier] = reward.Bonus,
                [PropertyNames.ItemAssetId] = player.Raid.GameData.Experience.ItemAssetId,
                [PropertyNames.ItemAmountGrantedByServer] = 0L,
                // No cap.
                [PropertyNames.SoftCapAmount] = -1L,
            }),
        ];
        player.QueueControllerCall(sender, FunctionNames.ReceiveXpData, new Dictionary<string, object?>
        {
            [PropertyNames.XpEventLog] = new Dictionary<string, object?> { [PropertyNames.Entries] = entries },
            [PropertyNames.XpBasedRewardsLog] = new Dictionary<string, object?> { [PropertyNames.Rewards] = rewards },
        });
    }

    // The player's journey, which the client takes from the transition on: how much there is with the first part, a part per
    // service while the client keeps up, and in the service after the last one that it was all.
    private void ServiceJourney(IPlayerChannelsContext player, ReliableSender sender, bool won, double at)
    {
        if (_journeyComplete || sender.Waiting(ChannelLayout.Controller) > MostWaiting)
        {
            return;
        }

        if (_journey is null)
        {
            _journey = JourneyReport.Of(player.Raid, player.Member);
            player.QueueControllerCall(sender, FunctionNames.ReceiveEndOfRoundJourneySummary, _journey.Summary);
            LogDefeat(player, won, FunctionNames.ReceiveEndOfRoundJourneySummary, at);
        }

        if (_journeyParts < _journey.Parts)
        {
            player.QueueControllerCall(sender, FunctionNames.ReceiveEndOfRoundJourneyData, _journey.Part(_journeyParts++));
            return;
        }

        player.QueueControllerCall(sender, FunctionNames.EndOfRoundJourneyDataTransferComplete, []);
        LogDefeat(player, won, FunctionNames.EndOfRoundJourneyDataTransferComplete, at);
        _journeyComplete = true;
    }

    // Settles the inventory at the end of the round and names what the calls that follow need: the controller's end-of-round
    // component, and the assets of the inventory.
    private void PrepareInventory(IPlayerChannelsContext player, ReliableSender sender)
    {
        _inventory = EndOfRoundInventory.Of(player.Raid, player.Member);
        ChannelBunch component = Bunches.Exports(player.Raid.State.EndOfRoundExports(player.Player), [player.Player.EndOfRound]);
        _endOfRoundExports = [.. _inventory.Exports().Prepend(component).Select(sender.Queue)];
    }

    private void QueueInventory(IPlayerChannelsContext player, ReliableSender sender) =>
        sender.Queue(Bunches.Actor(ChannelLayout.Controller, player.Raid.State.EndOfRoundCall(player.Player, FunctionNames.ClientFinalizeInventory,
            new Dictionary<string, object?> { [PropertyNames.InData] = _inventory!.Data }, _inventory.Objects).Write));

    // The extraction's end-of-round data once the client has the end-of-round component: the inventory (what the player brought and
    // what they bring home), quest progress, the experience earned, no reconnect, the transition.
    private void ServiceExtraction(IPlayerChannelsContext player, ReliableSender sender)
    {
        QueueInventory(player, sender);
        sender.Queue(Bunches.Actor(ChannelLayout.Controller, player.Raid.State.EndOfRoundCall(player.Player, FunctionNames.ClientFinalizeQuestProgress,
            new Dictionary<string, object?> { [PropertyNames.PlayerWon] = true }).Write));
        QueueExperience(player, sender);
        player.QueueControllerCall(sender, FunctionNames.ClientClearReconnectData, []);
        player.QueueControllerCall(sender, FunctionNames.ClientStartEndOfRoundTransition, new Dictionary<string, object?> { [PropertyNames.PlayerWon] = true });
    }

    // The defeat's end of round once the client has the end-of-round component, in the order the game sends it: the
    // inventory (what the player brought and what they keep) and the lost quest progress, the experience earned, no reconnect
    // (unreliably), the lost transition; then the character's defeat (no inventory, defeated, no weight, no shield capacity), and
    // the player state's defeat with the round finished. No extraction is announced, and the character stays in the raid as the
    // player's body.
    private void ServiceDefeat(IPlayerChannelsContext player, ReliableSender sender, double at)
    {
        WorldState state = player.Raid.State;
        QueueInventory(player, sender);
        LogLife(player, FunctionNames.ClientFinalizeInventory, at);
        sender.Queue(Bunches.Actor(ChannelLayout.Controller, state.EndOfRoundCall(player.Player, FunctionNames.ClientFinalizeQuestProgress,
            new Dictionary<string, object?> { [PropertyNames.PlayerWon] = false }).Write));
        QueueExperience(player, sender);
        player.QueueControllerCall(sender, FunctionNames.ClientClearReconnectData, [], reliable: false);
        player.QueueControllerCall(sender, FunctionNames.ClientStartEndOfRoundTransition, new Dictionary<string, object?> { [PropertyNames.PlayerWon] = false });
        LogLife(player, FunctionNames.ClientStartEndOfRoundTransition, at);
        sender.Queue(Bunches.Actor(ChannelLayout.Pawn, state.DefeatContent(player.Player)));
        sender.Queue(Bunches.Actor(ChannelLayout.PlayerState, state.PlayerStateStatusContent(PlayerStateStatus.Defeated, finishedRound: true)));
    }

    // The extraction point that left (its doors closed) with this player inside, once it has.
    private static ExtractionPoint? LeftWith(IPlayerChannelsContext player, double at)
    {
        foreach (ExtractionPoint point in player.Raid.Extraction.Points)
        {
            if (player.Raid.ExtractionStates.Departure(point.Index) is { } departure && departure.Players.Contains(player.Member.Id) && at >= departure.ClosedAt)
            {
                return point;
            }
        }

        return null;
    }
}
