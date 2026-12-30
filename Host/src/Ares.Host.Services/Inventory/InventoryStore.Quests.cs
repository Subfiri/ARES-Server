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
    /// <summary>The player's quests (<c>GET /v1/pioneer/quests</c>).</summary>
    public QuestsResponse QuestsResponse()
    {
        lock (_lock)
        {
            Refresh();
            return new QuestsResponse(Catalog.QuestBook.Project(_userId, ShownQuests()));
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
    /// quest again changes nothing. Refused while a raid is reserved, before the goals are done, and without room for the reward.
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

    private static string? Refusal(ServiceReply reply) => reply.Body switch
    {
        ErrorResponse { Error: "stash_full" } => "the stash has no room for what it gives",
        ErrorResponse error => error.Error,
        _ => null,
    };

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
        return _rules.GiveQuestReward(_state, quest.Description.AcceptRewardPackage, etag, updatedAt) is { } given
            ? SaveQuest(given, quest, new PlayerQuestState(quest.Id, QuestStatuses.Accepted, [], etag, updatedAt)) : ServiceReply.Error(400, "stash_full");
    }

    // The reward goes into the stash after the handed in items left it, so their room counts.
    private ServiceReply Complete(QuestDefinition quest, bool handIn, DateTimeOffset now)
    {
        string etag = ItemETag(checked(_state.Revision + 1));
        long updatedAt = now.ToUnixTimeMilliseconds();
        Func<int, int> amounts = Amounts(quest);
        QuestGoal[] owned = handIn ? [.. QuestBook.DoneBy(quest.Root, amounts).Where(goal => goal.Action is { CountsOwnedItems: true })] : [];
        if (_rules.HandIn(_state, owned, etag, updatedAt, out bool modReturnStashFull) is not { } paid)
        {
            return ServiceReply.Error(400, modReturnStashFull ? "stash_full" : "quest_goals_not_met");
        }

        bool bonus = handIn && quest.Goals.Values.Where(goal => goal.Optional).All(goal => goal.IsDone(amounts));
        if (_rules.GiveQuestReward(paid, quest.Description.CompleteRewardPackage, etag, updatedAt) is not { } given
            || _rules.GiveQuestReward(given, bonus ? quest.Description.OptionalsCompleteRewardPackage : null, etag, updatedAt) is not { } rewarded)
        {
            return ServiceReply.Error(400, "stash_full");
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
            Changeset items = SaveItems(candidate with { Quests = [.. _state.Quests.Where(state => state.QuestId != quest.Id), next] });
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

    // What the player takes into a raid of their quests, and how many of the items those want lie in the stash.
    private PlayerLoadout WithQuests(PlayerLoadout loadout)
    {
        IReadOnlySet<long> wanted = Catalog.QuestBook.WantedItems(_state.Quests);
        return loadout with
        {
            Quests = Catalog.QuestBook.Accepted(_state.Quests),
            QuestItemsInStash = [.. _state.Stash.Items.GroupBy(item => Catalog.AssetId(item.Type)).Where(group => wanted.Contains(group.Key))
                .Select(group => new ItemAssetAmount(group.Key, group.Sum(item => item.Quantity)))],
        };
    }
}
