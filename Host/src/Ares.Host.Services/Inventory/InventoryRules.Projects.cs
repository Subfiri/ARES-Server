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

        if (step.Goals.FirstOrDefault(goal => goal.Id == request.GoalAssetId && goal.GoalType == ProjectGoalTypes.ContributeItems) is not { } wanted
            || IsReached(state, wanted) || request.ItemsToCommit is not [_, ..])
        {
            return null;
        }

        rejection = "cost_not_met";
        foreach (CommittedItem given in request.ItemsToCommit)
        {
            long amount = Math.Min(given.Amount, wanted.Amount - state.Amount(wanted.Id));
            if (amount <= 0)
            {
                continue;
            }

            if (Stacks(inventory, given.Identity, amount, request.StashOnly) is not var (asset, chosen) || !wanted.TargetIds.Contains(asset)
                || Pay(inventory, [new ItemAssetAmount(asset, amount)], 1, chosen, [], etag, updatedAt) is not { } paid)
            {
                return null;
            }

            state = state.With(wanted.Id, state.Amount(wanted.Id) + amount);
            inventory = paid with { Projects = paid.Projects!.With(state) };
        }

        rejection = "wallet_full";
        return IsReached(state, wanted) ? GiveQuestReward(inventory, wanted.RewardPackage, etag, updatedAt, overflow: true) : inventory;
    }

    /// <summary>
    /// Finishes the step the player is at: gives its reward and accepts the quests of the next one. The last step gives the project's reward
    /// too. Returns null with the reason when a goal is not reached or the wallet has no room for a reward.
    /// </summary>
    internal PlayerInventory? FinishProjectStep(PlayerInventory inventory, ProjectDefinition project, string etag, long updatedAt, out string rejection)
    {
        rejection = "project_goals_not_met";
        if (inventory.Projects?.Of(project.Id) is not { Completed: false } state || ProjectBook.Step(project, state) is not { } step || step.Goals.Any(goal => !IsReached(state, goal)))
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

    /// <summary>Finishes a project whatever is left of it: gives every reward the player did not get yet, and takes no items. Returns null when the wallet has no room for one.</summary>
    internal PlayerInventory? FinishProject(PlayerInventory inventory, ProjectDefinition project, string etag, long updatedAt)
    {
        PlayerInventory current = StartProject(inventory, project, etag, updatedAt);
        while (current.Projects!.Of(project.Id) is { Completed: false } state)
        {
            if (ProjectBook.Step(project, state) is not { } step)
            {
                if (GiveQuestReward(current, project.Description.Rewards, etag, updatedAt) is not { } rewarded)
                {
                    return null;
                }

                current = rewarded with { Projects = rewarded.Projects!.With(state with { Completed = true }) };
                break;
            }

            foreach (ProjectGoal goal in step.Goals.Where(goal => !IsReached(state, goal)))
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

    /// <summary>
    /// Completes any begun project whose remaining steps were removed from the content, granting its final reward once.
    /// A project whose reward does not fit in the stash stays uncompleted until the next update.
    /// </summary>
    internal PlayerInventory CompleteRemovedStepProjects(PlayerInventory inventory, string etag, long updatedAt)
    {
        if (inventory.Projects is not { } projects)
        {
            return inventory;
        }

        PlayerInventory current = inventory;
        foreach (PlayerProjectState state in projects.Projects)
        {
            if (state.Completed || catalog.ProjectBook.Definition(state.ProjectId) is not { } project || ProjectBook.Step(project, state) is not null)
            {
                continue;
            }

            if (GiveQuestReward(current, project.Description.Rewards, etag, updatedAt) is { } rewarded)
            {
                current = rewarded with { Projects = rewarded.Projects!.With(state with { Completed = true }) };
            }
        }

        return current;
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
        if (ProjectBook.Step(project, state) is not { } step)
        {
            if (!state.Completed && GiveQuestReward(inventory, project.Description.Rewards, etag, updatedAt) is { } rewarded)
            {
                return rewarded with { Projects = rewarded.Projects!.With(state with { Completed = true }) };
            }

            return inventory;
        }

        foreach (ProjectGoal goal in step.Goals)
        {
            if (goal.GoalType != ProjectGoalTypes.CompleteQuests || IsReached(state, goal))
            {
                continue;
            }

            inventory = goal.TargetIds.Aggregate(inventory, (current, quest) => CompleteProjectQuest(current, (int)quest, etag, updatedAt));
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
