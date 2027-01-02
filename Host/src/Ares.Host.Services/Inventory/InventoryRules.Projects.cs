using Ares.Common.Game.Projects;
using Ares.Common.Game.Quests;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

internal sealed partial class InventoryRules
{
    /// <summary>Begins a project, and accepts the quests of its first step. A project the player began already stays as it is.</summary>
    internal PlayerInventory StartProject(PlayerInventory inventory, ProjectDefinition project, string etag, long updatedAt)
    {
        PlayerProjects projects = inventory.Projects ?? PlayerProjects.None;
        return projects.Of(project.Id) is not null ? inventory
            : MoveProjectOn(inventory with { Projects = projects.With(new PlayerProjectState(project.Id, [], [], Completed: false)) }, project, etag, updatedAt);
    }

    /// <summary>
    /// Gives items away for a goal of the step the player is at, never more than it still needs, and gives the goal's reward once it is
    /// reached. Whoever gives for the next step has finished the one before. Returns null with the reason when the goal is not open, the
    /// items are not the ones it takes or not the player's, or the wallet has no room for the reward.
    /// </summary>
    internal PlayerInventory? GiveToProject(PlayerInventory inventory, ProjectDefinition project, ProjectRequest request, string etag, long updatedAt, out string rejection)
    {
        rejection = "project_goal_not_open";
        if (inventory.Projects?.Of(project.Id) is not { Completed: false } state || ProjectBook.Step(project, state) is not { } step)
        {
            return null;
        }

        if (step.Goals.All(goal => goal.Id != request.GoalAssetId && IsReached(state, goal)))
        {
            return FinishProjectStep(inventory, project, etag, updatedAt, out rejection) is { } next ? GiveToProject(next, project, request, etag, updatedAt, out rejection) : null;
        }

        if (step.Goals.FirstOrDefault(goal => goal.Id == request.GoalAssetId && goal.GoalType != ProjectGoalTypes.CompleteQuests) is not { } wanted
            || IsReached(state, wanted) || request.ItemsToCommit is not [_, ..])
        {
            return null;
        }

        rejection = "cost_not_met";
        foreach (CommittedItem given in request.ItemsToCommit)
        {
            long left = wanted.Amount - state.Amount(wanted.Id);
            if (Math.Min(given.Amount, left) <= 0)
            {
                continue;
            }

            (PlayerInventory Paid, long Counted)? gift = wanted.GoalType == ProjectGoalTypes.ContributeValue
                ? GiveWorth(inventory, wanted, given, left, request.StashOnly, etag, updatedAt) : GiveAmount(inventory, wanted, given, left, request.StashOnly, etag, updatedAt);
            if (gift is not var (paid, counted))
            {
                return null;
            }

            state = state.With(wanted.Id, state.Amount(wanted.Id) + counted);
            inventory = paid with { Projects = paid.Projects!.With(state) };
        }

        rejection = "wallet_full";
        return IsReached(state, wanted) ? GiveQuestReward(inventory, wanted.RewardPackage, etag, updatedAt, overflow: true) : inventory;
    }

    // Takes items a goal wants an amount of, and says how many.
    private (PlayerInventory Paid, long Counted)? GiveAmount(PlayerInventory inventory, ProjectGoal goal, CommittedItem given, long left, bool stashOnly, string etag, long updatedAt)
    {
        long amount = Math.Min(given.Amount, left);
        return Stacks(inventory, given.Identity, amount, stashOnly) is var (asset, chosen) && goal.TargetIds.Contains(asset)
            && Pay(inventory, [new ItemAssetAmount(asset, amount)], 1, chosen, [], etag, updatedAt) is { } paid ? (paid, amount) : null;
    }

    // Takes items for a goal that wants them to be worth something, no more of them than it takes, and says what of their worth counts.
    private (PlayerInventory Paid, long Counted)? GiveWorth(PlayerInventory inventory, ProjectGoal goal, CommittedItem given, long left, bool stashOnly, string etag, long updatedAt)
    {
        long? asset = given.Identity switch
        {
            CommittedStack named => Find(inventory, named.ItemInstanceId) is var (_, item) ? catalog.AssetId(item.Type) : null,
            CommittedAsset named => named.ItemAssetId,
            _ => null,
        };
        if (asset is not { } type || !catalog.Accepts(new ItemScrapValueOfferCost(goal.TargetIds, goal.TargetTags ?? [], goal.Amount), type))
        {
            return null;
        }

        IEnumerable<OwnedItem> owned = (stashOnly ? [InventoryArea.Stash] : Enum.GetValues<InventoryArea>())
            .SelectMany(area => InventoryAreas.Items(inventory, area).OrderBy(item => item.Quantity));
        List<ItemAmountToConsume> chosen = [];
        long amount = given.Amount;
        long worth = 0;
        foreach (OwnedItem stack in owned.Where(item => given.Identity is CommittedStack named ? item.InstanceId == named.ItemInstanceId : catalog.AssetId(item.Type) == type))
        {
            long unit = catalog.ScrapValue(type, stack.Durability, 1);
            // A stack too worn to be worth anything is passed over.
            long taken = unit <= 0 ? 0 : Math.Min(Math.Min(stack.Quantity, amount), (left - worth + unit - 1) / unit);
            if (taken <= 0)
            {
                continue;
            }

            chosen.Add(new ItemAmountToConsume(stack.InstanceId, taken));
            amount -= taken;
            worth += unit * taken;
        }

        // Fewer than promised are taken only once they are enough.
        return chosen.Count > 0 && (amount == 0 || worth >= left)
            && Pay(inventory, [new ItemAssetAmount(type, chosen.Sum(stack => stack.Amount))], 1, chosen, [], etag, updatedAt) is { } paid ? (paid, Math.Min(worth, left)) : null;
    }

    /// <summary>
    /// Finishes the step the player is at: gives its reward and accepts the quests of the next one. The last step gives the project's reward
    /// too. Returns null with the reason when a goal is not reached or the wallet has no room for a reward. Nobody finishes the last step of an
    /// Expedition: that is the departure.
    /// </summary>
    internal PlayerInventory? FinishProjectStep(PlayerInventory inventory, ProjectDefinition project, string etag, long updatedAt, out string rejection)
    {
        rejection = "project_goals_not_met";
        if (inventory.Projects?.Of(project.Id) is not { Completed: false } state || ProjectBook.Step(project, state) is not { } step || step.Goals.Any(goal => !IsReached(state, goal))
            || (project.IsExpedition && ExpeditionBook.IsBuilt(project, state)))
        {
            return null;
        }

        rejection = "wallet_full";
        PlayerProjectState next = state with { Steps = [.. state.Steps, step.Id] };
        bool last = ProjectBook.Step(project, next) is null;
        return GiveQuestReward(inventory, step.RewardPackage, etag, updatedAt, overflow: true) is not { } given
            || GiveQuestReward(given, last ? project.Description.Rewards : null, etag, updatedAt, overflow: true) is not { } rewarded ? null
            : MoveProjectOn(rewarded with { Projects = rewarded.Projects!.With(next with { Completed = last }) }, project, etag, updatedAt);
    }

    /// <summary>
    /// Finishes a project whatever is left of it, an Expedition up to its departure: gives every reward the player did not get yet, and takes no
    /// items. Returns null when the wallet has no room for one.
    /// </summary>
    internal PlayerInventory? FinishProject(PlayerInventory inventory, ProjectDefinition project, string etag, long updatedAt)
    {
        PlayerInventory current = StartProject(inventory, project, etag, updatedAt);
        while (current.Projects!.Of(project.Id) is { Completed: false } state)
        {
            if (project.IsExpedition && ExpeditionBook.IsBuilt(project, state))
            {
                return current;
            }

            foreach (ProjectGoal goal in ProjectBook.Step(project, state)!.Goals.Where(goal => !IsReached(state, goal)))
            {
                if (GiveQuestReward(current, goal.RewardPackage, etag, updatedAt, overflow: true) is not { } given)
                {
                    return null;
                }

                state = state.With(goal.Id, goal.Amount);
                current = given with { Projects = given.Projects!.With(state) };
            }

            if (FinishProjectStep(current, project, etag, updatedAt, out _) is not { } next)
            {
                return null;
            }

            current = next;
        }

        // What is left of its quests leads nowhere.
        HashSet<long> quests = [.. project.Goals.Where(goal => goal.GoalType == ProjectGoalTypes.CompleteQuests).SelectMany(goal => goal.TargetIds)];
        return current with
        {
            Projects = current.Projects with { Quests = [.. current.Projects.Quests.Where(quest => quest.State == QuestStatuses.Completed || !quests.Contains(quest.QuestId))] },
        };
    }

    /// <summary>The inventory after a raid got the quests of the player's projects this far.</summary>
    internal PlayerInventory WithProjectProgress(PlayerInventory inventory, IReadOnlyList<QuestProgress> progress, string etag, long updatedAt)
    {
        if (inventory.Projects is not { } projects)
        {
            return inventory;
        }

        PlayerInventory counted = inventory with { Projects = projects with { Quests = catalog.ProjectBook.WithProgress(projects.Quests, progress, etag, updatedAt) } };
        return projects.Projects.Select(state => catalog.ProjectBook.Definition(state.ProjectId)).OfType<ProjectDefinition>()
            .Aggregate(counted, (current, project) => MoveProjectOn(current, project, etag, updatedAt));
    }

    // Accepts the quests of the step the player is at, completes those that are done, and moves the goals on that ask for them. A quest or
    // goal whose reward has no room in the wallet stays as it is until the next time.
    private PlayerInventory MoveProjectOn(PlayerInventory inventory, ProjectDefinition project, string etag, long updatedAt)
    {
        PlayerProjectState state = inventory.Projects!.Of(project.Id)!;
        foreach (ProjectGoal goal in ProjectBook.Step(project, state)?.Goals ?? [])
        {
            if (goal.GoalType != ProjectGoalTypes.CompleteQuests || IsReached(state, goal))
            {
                continue;
            }

            inventory = goal.TargetIds.Aggregate(inventory, (current, quest) => CompleteProjectQuest(current, (int)quest, etag, updatedAt));
            if (project.IsExpedition && ExpeditionBook.IsBuilt(project, state))
            {
                // What the challenge of a departure gives comes with the departure.
                continue;
            }
            long done = Math.Min(goal.Amount, inventory.Projects!.Quests.Count(quest => quest.State == QuestStatuses.Completed && goal.TargetIds.Contains(quest.QuestId)));
            if (done == state.Amount(goal.Id)
                || (done == goal.Amount ? GiveQuestReward(inventory, goal.RewardPackage, etag, updatedAt, overflow: true) : inventory) is not { } rewarded)
            {
                continue;
            }

            state = state.With(goal.Id, done);
            inventory = rewarded with { Projects = rewarded.Projects!.With(state) };
        }

        return inventory;
    }

    private PlayerInventory CompleteProjectQuest(PlayerInventory inventory, int id, string etag, long updatedAt)
    {
        QuestDefinition quest = catalog.ProjectBook.Quest(id)!;
        PlayerProjects projects = inventory.Projects!;
        PlayerQuestState? saved = projects.Quests.FirstOrDefault(state => state.QuestId == id);
        PlayerQuestState accepted = saved ?? new PlayerQuestState(id, QuestStatuses.Accepted, [], etag, updatedAt);
        PlayerInventory current = saved is not null ? inventory : inventory with { Projects = projects with { Quests = [.. projects.Quests, accepted] } };
        PlayerQuestState shown = catalog.ProjectBook.WithPassed(accepted);
        if (accepted.State == QuestStatuses.Completed || !quest.Root.IsDone(goal => shown.Goals.FirstOrDefault(amount => amount.GoalId == goal)?.Amount ?? 0)
            || GiveQuestReward(current, quest.Description.CompleteRewardPackage, etag, updatedAt, overflow: true) is not { } given)
        {
            return current;
        }

        PlayerQuestState completed = shown with { State = QuestStatuses.Completed, ETag = etag, UpdatedAt = updatedAt };
        return given with { Projects = given.Projects! with { Quests = [.. given.Projects.Quests.Select(state => state.QuestId == id ? completed : state)] } };
    }

    // The item given away, and the stacks it comes from: null for the ones Pay takes by itself.
    private (long Asset, IReadOnlyList<ItemAmountToConsume>? Chosen)? Stacks(PlayerInventory inventory, CommittedItemIdentity? identity, long amount, bool stashOnly)
    {
        switch (identity)
        {
            case CommittedStack stack:
                return Find(inventory, stack.ItemInstanceId) is var (_, item) ? (catalog.AssetId(item.Type), [new ItemAmountToConsume(item.InstanceId, amount)]) : null;
            case CommittedAsset { ItemAssetId: var asset } when !stashOnly:
                return (asset, null);
            case CommittedAsset { ItemAssetId: var asset }:
                List<ItemAmountToConsume> chosen = [];
                foreach (OwnedItem owned in inventory.Stash.Items.Concat(inventory.Wallet).Where(owned => catalog.AssetId(owned.Type) == asset).OrderBy(owned => owned.Quantity))
                {
                    long taken = Math.Min(owned.Quantity, amount);
                    if (taken == 0)
                    {
                        break;
                    }

                    chosen.Add(new ItemAmountToConsume(owned.InstanceId, taken));
                    amount -= taken;
                }

                return amount > 0 ? null : (asset, chosen);
            default:
                return null;
        }
    }

    private static bool IsReached(PlayerProjectState state, ProjectGoal goal) => state.Amount(goal.Id) >= goal.Amount;
}
