using Ares.Common.Game.Quests;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>A feat or milestone of a player, for the operator console.</summary>
/// <param name="Feat">The feat.</param>
/// <param name="State">See <see cref="QuestStatuses"/>.</param>
/// <param name="Amount">How much of its goal is done.</param>
/// <param name="Ends">When the player loses it, in Unix seconds.</param>
public sealed record PlayerFeatLine(QuestDefinition Feat, string State, int Amount, long Ends);

public sealed partial class InventoryStore
{
    /// <summary>The player's items at <paramref name="now"/>: without the points of a week that is over, which go with the next change of the feats.</summary>
    public IReadOnlyList<InventoryItem> Items(DateTimeOffset now)
    {
        lock (_lock)
        {
            Refresh();
            IReadOnlyList<InventoryItem> items = _projection.Snapshot.Items;
            return !Catalog.Feats.Enabled || _state.RaidTicketId is not null || _state.Feats is not { } feats || feats.WeekEnds == Catalog.Feats.WeekEnds(now) ? items
                : [.. items.Where(item => !Catalog.Feats.WeeklyItems.Contains(item.GameAssetId))];
        }
    }

    /// <summary>
    /// Gives the player the feats of the day and the milestones of the week once those of the last are over (<c>POST
    /// /v1/pioneer/quests/reconcile</c>, and before the quests are listed). The points of the last week go with its milestones.
    /// While a raid is reserved nothing changes: what the player took into it still counts.
    /// </summary>
    /// <returns>What came and went.</returns>
    public Changeset RefreshFeats(DateTimeOffset now)
    {
        lock (_lock)
        {
            Refresh();
            PlayerFeats? had = _state.Feats;
            if (_state.RaidTicketId is not null || Catalog.FeatBook.At(_userId, had, now, NextETag()) is not { } feats || ReferenceEquals(feats, had))
            {
                return Changeset.Empty;
            }

            return SaveFeats((had is null || had.WeekEnds == feats.WeekEnds ? _state : _rules.WithoutWeeklyItems(_state)) with { Feats = feats });
        }
    }

    /// <summary>How many feats the player may still swap today, and that it costs nothing.</summary>
    public QuestRerollCost RerollCost(DateTimeOffset now)
    {
        lock (_lock)
        {
            Refresh();
            return CostNow(now);
        }
    }

    /// <summary>
    /// Swaps the feat with <paramref name="instanceId"/> for another one of its tier that the player has not had that day.
    /// Refused while a raid is reserved, for a feat that is done or over, and once the player has swapped as many as a day allows.
    /// </summary>
    public ServiceReply RerollFeat(string? instanceId, DateTimeOffset now)
    {
        lock (_lock)
        {
            Refresh();
            if (_state.RaidTicketId is not null)
            {
                return ServiceReply.Error(409, "inventory_reserved_for_raid");
            }

            if (_state.Feats is not { } feats || FeatBook.Find(_userId, feats, instanceId) is not { } old || feats.DayEnds != Catalog.Feats.DayEnds(now))
            {
                return ServiceReply.Error(404, "unknown_quest");
            }

            if (old.State != QuestStatuses.Accepted)
            {
                return ServiceReply.Error(400, "quest_already_completed");
            }

            if (CostNow(now).RerollsRemainingToday == 0 || Catalog.FeatBook.Swapped(_userId, feats, old, now, NextETag()) is not { } swapped)
            {
                return ServiceReply.Error(400, "no_rerolls_left");
            }

            Changeset changes = SaveFeats(_state with { Feats = swapped with { Rerolls = swapped.Rerolls + 1 } });
            return ServiceReply.Ok(new RerollQuestResponse(changes, CostNow(now)));
        }
    }

    /// <summary>The name of the feat with the player's own id <paramref name="instanceId"/>, or null when there is none.</summary>
    public string? FeatTitle(string? instanceId)
    {
        lock (_lock)
        {
            return FeatBook.Find(_userId, _state.Feats, instanceId) is { } feat ? Catalog.FeatBook.Definition(feat.QuestId)?.Description.Title : null;
        }
    }

    /// <summary>The player's feats and milestones, with how far they are.</summary>
    public IReadOnlyList<PlayerFeatLine> FeatLines(DateTimeOffset now)
    {
        lock (_lock)
        {
            _ = RefreshFeats(now);
            return _state.Feats is not { } feats || !Catalog.Feats.Enabled ? [] :
                [.. feats.Daily.SelectMany(feat => Line(feat, feats.DayEnds)), .. feats.Milestones.SelectMany(milestone => Line(milestone, feats.WeekEnds))];
        }

        IEnumerable<PlayerFeatLine> Line(PlayerQuestState state, long ends) => Catalog.FeatBook.Definition(state.QuestId) is not { } feat ? [] :
            [new PlayerFeatLine(feat, state.State, feat.Goals.Values.Sum(goal => Amount(goal, state)), ends)];

        int Amount(QuestGoal goal, PlayerQuestState state) =>
            state.State == QuestStatuses.Completed ? goal.Action?.Amount ?? 0 : _rules.QuestAmount(_state, goal, state.Goals);
    }

    /// <summary>Completes one of the player's feats, or all of them, from the local operator console. They give their reward, and so do the milestones the points reach.</summary>
    /// <param name="feat">The feat; null for all.</param>
    /// <param name="now">The time.</param>
    /// <returns>Why it was refused, or null.</returns>
    public string? FinishFeats(QuestDefinition? feat, DateTimeOffset now) => OperatorFeats(feat, now, (owned, feats, etag, updatedAt) =>
        feats.Daily.Where(state => feat is null || state.QuestId == feat.Id)
            .Aggregate(owned, (inventory, state) => _rules.CompleteFeats(inventory, state, etag, updatedAt)));

    /// <summary>Starts one of the player's feats, or all of them, over from the local operator console. What the player got for them stays.</summary>
    /// <param name="feat">The feat; null for all.</param>
    /// <param name="now">The time.</param>
    /// <returns>Why it was refused, or null.</returns>
    public string? ResetFeats(QuestDefinition? feat, DateTimeOffset now) => OperatorFeats(feat, now, (owned, feats, etag, updatedAt) => owned with
    {
        Feats = feats with
        {
            Daily = [.. feats.Daily.Select(state => feat is null || state.QuestId == feat.Id ? new PlayerQuestState(state.QuestId, QuestStatuses.Accepted, [], etag, updatedAt) : state)],
        },
    });

    /// <summary>Swaps one of the player's feats, or all of them, from the local operator console, whatever their state. It doesn't use up the player's own swaps.</summary>
    /// <param name="feat">The feat; null for all.</param>
    /// <param name="now">The time.</param>
    /// <returns>Why it was refused, or null.</returns>
    public string? SwapFeats(QuestDefinition? feat, DateTimeOffset now) => OperatorFeats(feat, now, (owned, feats, etag, _) => owned with
    {
        Feats = feats.Daily.Where(state => feat is null || state.QuestId == feat.Id)
            .Aggregate(feats, (swapped, state) => Catalog.FeatBook.Swapped(_userId, swapped, state, now, etag) ?? swapped),
    });

    private string? OperatorFeats(QuestDefinition? feat, DateTimeOffset now, Func<PlayerInventory, PlayerFeats, string, long, PlayerInventory> change)
    {
        lock (_lock)
        {
            _ = RefreshFeats(now);
            if (_state.RaidTicketId is not null)
            {
                return "the player is in a raid with these feats, try again once it is over";
            }

            if (!Catalog.Feats.Enabled || _state.Feats is not { } feats || feat is not null && feats.Daily.All(state => state.QuestId != feat.Id))
            {
                return "the player does not have it";
            }

            _ = SaveItems(change(_state, feats, NextETag(), now.ToUnixTimeMilliseconds()));
            return null;
        }
    }

    // Saves changed feats, and tells of the items that came and went and the feats that came.
    private Changeset SaveFeats(PlayerInventory candidate)
    {
        PlayerFeats? before = _state.Feats;
        Changeset items = SaveItems(candidate);
        return items with { Quests = items.Quests with { Created = Catalog.FeatBook.Created(_userId, before, _state.Feats) } };
    }

    // An older day's swaps don't count: the feats of the new one come with the next refresh.
    private QuestRerollCost CostNow(DateTimeOffset now) => new(!Catalog.Feats.Enabled ? 0
        : Math.Max(Catalog.Feats.Rerolls - (_state.Feats is { } feats && feats.DayEnds == Catalog.Feats.DayEnds(now) ? feats.Rerolls : 0), 0), 0, 0);

    private string NextETag() => ItemETag(checked(_state.Revision + 1));
}
