using Ares.Common.Game.Inventory;
using Ares.Common.Game.Quests;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>A quest of a player, for the operator console.</summary>
/// <param name="Quest">The quest.</param>
/// <param name="State">See <see cref="QuestStatuses"/>; null while the quests before it are not completed.</param>
/// <param name="GoalsDone">Its goals are done.</param>
public sealed record PlayerQuestLine(QuestDefinition Quest, string? State, bool GoalsDone);

public sealed partial class InventoryStore
{
    /// <summary>The player's quests, feats, milestones and quests of projects (<c>GET /v1/pioneer/quests</c>).</summary>
    /// <param name="now">The time, which decides whether the quests of a project are open; null for the current one.</param>
    public QuestsResponse QuestsResponse(DateTimeOffset? now = null)
    {
        lock (_lock)
        {
            Refresh();
            return new QuestsResponse([.. Catalog.QuestBook.Project(_userId, ShownQuests()), .. Catalog.FeatBook.Project(_userId, _state.Feats), .. Catalog.ProjectBook.Quests(_userId, _state.Projects, Seconds(now))]);
        }
    }

    /// <summary>Every quest there is, with the state the player has it in.</summary>
    public IReadOnlyList<PlayerQuestLine> QuestLines()
    {
        lock (_lock)
        {
            Refresh();
            return [.. Catalog.Quests.Select(quest => new PlayerQuestLine(quest, QuestBook.State(_state.Quests, quest), quest.Root.IsDone(Amounts(quest))))];
        }
    }

    /// <summary>The name of the quest with the player's own id <paramref name="instanceId"/>, or null when there is none.</summary>
    public string? QuestTitle(string? instanceId) => Catalog.QuestBook.Find(_userId, instanceId)?.Description.Title;

    /// <summary>
    /// Accepts the open quest with <paramref name="instanceId"/> and gives what accepting it gives. Accepting an accepted quest
    /// again changes nothing. Refused while a raid is reserved, since the raid has the quests the player entered with.
    /// </summary>
    public ServiceReply AcceptQuest(string? instanceId, DateTimeOffset now) => ChangeQuest(instanceId, quest => QuestBook.State(_state.Quests, quest) switch
    {
        QuestStatuses.Awaiting => Accept(quest, now),
        QuestStatuses.Accepted => QuestReply(Changeset.Empty, quest, ShownQuests()),
        QuestStatuses.Completed => ServiceReply.Error(400, "quest_already_completed"),
        _ => ServiceReply.Error(400, "quest_not_open"),
    });

    /// <summary>
    /// Completes the accepted quest with <paramref name="instanceId"/>: takes the items it asks for, gives its reward, the one for
    /// its optional goals too when all of those are done, and opens the quests that only waited for it. Completing a completed
    /// quest again changes nothing. Refused while a raid is reserved, before the goals are done, and without room in the wallet. A full stash
    /// takes the reward over its slots, until the player makes room.
    /// </summary>
    public ServiceReply CompleteQuest(string? instanceId, DateTimeOffset now) => ChangeQuest(instanceId, quest => QuestBook.State(_state.Quests, quest) switch
    {
        QuestStatuses.Accepted => quest.Root.IsDone(Amounts(quest)) ? Complete(quest, handIn: true, now) : ServiceReply.Error(400, "quest_goals_not_met"),
        QuestStatuses.Completed => QuestReply(Changeset.Empty, quest, ShownQuests()),
        _ => ServiceReply.Error(400, "quest_not_accepted"),
    });

    /// <summary>Accepts a quest from the local operator console, also one that is not open yet.</summary>
    /// <returns>Why it was refused, or null.</returns>
    public string? StartQuest(QuestDefinition quest, DateTimeOffset now) =>
        OperatorQuest(() => Record(quest) is null ? Refusal(Accept(quest, now)) : "the player has accepted or completed it already");

    /// <summary>Completes a quest from the local operator console, whatever its state and goals: it gives the reward and takes no items.</summary>
    /// <returns>Why it was refused, or null.</returns>
    public string? FinishQuest(QuestDefinition quest, DateTimeOffset now) =>
        OperatorQuest(() => Record(quest) is { State: QuestStatuses.Completed } ? "the player has completed it already" : Refusal(Complete(quest, handIn: false, now)));

    /// <summary>
    /// Forgets the player's progress on <paramref name="quest"/>, or on every quest, from the local operator console. What the
    /// player got for them stays.
    /// </summary>
    /// <returns>Why it was refused, or null.</returns>
    public string? ResetQuests(QuestDefinition? quest) => OperatorQuest(() =>
    {
        PlayerQuestState[] kept = quest is null ? [] : [.. _state.Quests.Where(state => state.QuestId != quest.Id)];
        if (kept.Length != _state.Quests.Count)
        {
            Save(_state with { Revision = checked(_state.Revision + 1), Quests = kept });
        }

        return null;
    });

    private string? OperatorQuest(Func<string?> change)
    {
        lock (_lock)
        {
            Refresh();
            return _state.RaidTicketId is null ? change() : "the player is in a raid with these quests, try again once it is over";
        }
    }

    private static string? Refusal(ServiceReply reply) => reply.Body is ErrorResponse ? "the wallet has no room for what it gives" : null;

    private ServiceReply ChangeQuest(string? instanceId, Func<QuestDefinition, ServiceReply> change)
    {
        lock (_lock)
        {
            Refresh();
            return _state.RaidTicketId is not null ? ServiceReply.Error(409, "inventory_reserved_for_raid")
                : Catalog.QuestBook.Find(_userId, instanceId) is { } quest ? change(quest) : ServiceReply.Error(404, "unknown_quest");
        }
    }

    private ServiceReply Accept(QuestDefinition quest, DateTimeOffset now)
    {
        string etag = ItemETag(checked(_state.Revision + 1));
        long updatedAt = now.ToUnixTimeMilliseconds();
        if (_rules.GiveQuestReward(_state, quest.Description.AcceptRewardPackage, etag, updatedAt, overflow: true) is not { } given)
        {
            return ServiceReply.Error(400, "wallet_full");
        }

        // One that completes itself and has no goal raids can count is done at once: no raid would ever complete it.
        PlayerQuestState accepted = new(quest.Id, QuestStatuses.Accepted, [], etag, updatedAt);
        PlayerInventory begun = _rules.FinishDoneQuest(given with { Quests = [.. given.Quests, accepted] }, quest, etag, updatedAt);
        return SaveQuest(begun, quest, begun.Quests.First(state => state.QuestId == quest.Id));
    }

    // The reward goes into the stash after the handed in items left it, so their room counts.
    private ServiceReply Complete(QuestDefinition quest, bool handIn, DateTimeOffset now)
    {
        string etag = ItemETag(checked(_state.Revision + 1));
        long updatedAt = now.ToUnixTimeMilliseconds();
        Func<int, int> amounts = Amounts(quest);
        QuestGoal[] owned = handIn ? [.. QuestBook.DoneBy(quest.Root, amounts).Where(goal => goal.Action is { CountsOwnedItems: true })] : [];
        if (_rules.HandIn(_state, owned, etag, updatedAt) is not { } paid)
        {
            return ServiceReply.Error(400, "quest_goals_not_met");
        }

        bool bonus = handIn && quest.Goals.Values.Where(goal => goal.Optional).All(goal => goal.IsDone(amounts));
        if (_rules.GiveQuestReward(paid, quest.Description.CompleteRewardPackage, etag, updatedAt, overflow: true) is not { } given
            || _rules.GiveQuestReward(given, bonus ? quest.Description.OptionalsCompleteRewardPackage : null, etag, updatedAt, overflow: true) is not { } rewarded)
        {
            return ServiceReply.Error(400, "wallet_full");
        }

        // The client reads the amounts of a completed quest from the quest, not from what the player owns.
        IEnumerable<QuestGoalAmount> counted = Counted(quest).ExceptBy(owned.Select(goal => goal.Id), amount => amount.GoalId);
        return SaveQuest(rewarded, quest, new PlayerQuestState(quest.Id, QuestStatuses.Completed,
            [.. counted, .. owned.Select(goal => new QuestGoalAmount(goal.Id, goal.Action!.Amount))], etag, updatedAt));
    }

    private ServiceReply SaveQuest(PlayerInventory candidate, QuestDefinition quest, PlayerQuestState next)
    {
        IReadOnlyList<PlayerQuestState> before = ShownQuests();
        try
        {
            Changeset items = SaveItems(candidate with { Quests = [.. _state.Quests.Where(state => state.QuestId != quest.Id), next] }, overflow: true);
            return QuestReply(items, quest, before);
        }
        catch (InvalidDataException)
        {
            // Such as without the augment the quest takes, whose places hold items.
            return ServiceReply.Error(400, "invalid_inventory_change");
        }
    }

    private ServiceReply QuestReply(Changeset changes, QuestDefinition quest, IReadOnlyList<PlayerQuestState> before) =>
        ServiceReply.Ok(new ReconcileResponse(changes with { Quests = Catalog.QuestBook.Changes(_userId, quest, before, ShownQuests()) }));

    private PlayerQuestState? Record(QuestDefinition quest) => _state.Quests.FirstOrDefault(state => state.QuestId == quest.Id);

    // The player's quests as the menu shows them, see QuestBook.WithPassed.
    private IReadOnlyList<PlayerQuestState> ShownQuests() =>
        [.. _state.Quests.Select(state => Catalog.QuestBook.WithPassed(state, goal => _rules.QuestAmount(_state, goal, state.Goals)))];

    private IReadOnlyList<QuestGoalAmount> Counted(QuestDefinition quest) => ShownQuests().FirstOrDefault(state => state.QuestId == quest.Id)?.Goals ?? [];

    private Func<int, int> Amounts(QuestDefinition quest)
    {
        IReadOnlyList<QuestGoalAmount> counted = Counted(quest);
        PlayerInventory inventory = _state;
        return goal => _rules.QuestAmount(inventory, quest.Goals[goal], counted);
    }

    private static long Seconds(DateTimeOffset? now) => (now ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds();

    // What the player takes into a raid of their quests, feats, projects and Trials, how many of the items those want they keep at home, in the stash and
    // the wallet, what they have yet to find for the Codex, and their buff.
    private PlayerLoadout WithGoals(PlayerLoadout loadout, DateTimeOffset? now)
    {
        HashSet<long> wanted = [.. Catalog.QuestBook.WantedItems(_state.Quests), .. Catalog.FeatBook.WantedItems(_state.Feats)];
        return loadout with
        {
            Quests = [.. Catalog.QuestBook.Accepted(_state.Quests), .. Catalog.FeatBook.Accepted(_state.Feats), .. Catalog.ProjectBook.Accepted(_state.Projects, Seconds(now)), .. now is { } time ? _rules.OpenTrials(_state, time.ToUnixTimeSeconds()) : []],
            QuestItemsInStash = [.. _state.Stash.Items.Concat(_state.Wallet).GroupBy(item => Catalog.AssetId(item.Type)).Where(group => wanted.Contains(group.Key))
                .Select(group => new ItemAssetAmount(group.Key, group.Sum(item => item.Quantity)))],
            LockedCodexTexts = Catalog.CodexBook.ToFind(UnlockedCodex(_state)),
            Bonuses = Catalog.ExpeditionBook.InRaid(_state.Expeditions, Seconds(now)),
        };
    }
}
