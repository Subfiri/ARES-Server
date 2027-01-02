using Ares.Common.Game.Expeditions;
using Ares.Common.Game.Projects;
using Ares.Common.Game.Quests;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <content>The departure of an Expedition.</content>
internal sealed partial class InventoryRules
{
    /// <summary>What a player takes along on an Expedition is worth, in coins: the stash, what they carry with its mods, and the coins.</summary>
    internal long Worth(PlayerInventory inventory) => Enum.GetValues<InventoryArea>()
            .Where(area => area != InventoryArea.Wallet && (area != InventoryArea.Outpost || catalog.Expeditions.Takes.Outpost))
            .SelectMany(area => InventoryAreas.Items(inventory, area)).SelectMany(item => (item.Mods ?? []).Prepend(item))
            .Sum(item => catalog.ScrapValue(catalog.AssetId(item.Type), item.Durability, item.Quantity))
        + inventory.Wallet.Concat((inventory.SetAside?.Items ?? []).Where(item => catalog.Knows(item.Type)))
            .Where(stack => catalog.AssetId(stack.Type) == catalog.CoinsAssetId).Sum(stack => stack.Quantity);

    /// <summary>
    /// The player's next Raider, without what the last one took along: the stash and what they carried, the currencies of the content, the
    /// blueprints, the level with its skills, the workshop and Scrappy, and the quests too when the player wants that. Everything not named here
    /// stays. What every account has, such as the first stash, is still to be added.
    /// </summary>
    internal PlayerInventory NextRaider(PlayerInventory inventory, bool resetQuests)
    {
        ExpeditionTakes takes = catalog.Expeditions.Takes;
        return inventory with
        {
            SetAside = LeftAside(inventory.SetAside),
            Stash = new PlayerStash(0, []) { BonusContainerAssetId = takes.BonusStash ? 0 : inventory.Stash.BonusContainerAssetId },
            Loadout = PlayerInventory.Empty.Loadout,
            Wallet = [.. inventory.Wallet.Where(stack => !takes.Currencies.Contains(catalog.AssetId(stack.Type)))],
            Unlocks = [.. inventory.Unlocks.Where(unlock => !catalog.Blueprints.Contains(unlock))],
            Experience = 0,
            // Without the experience they no longer say by themselves that the player was in a raid.
            RaidsPlayed = inventory.KnownRaidsPlayed,
            StatsOfEarlierRaiders = inventory.Stats,
            Skills = [],
            Workshop = null,
            Scrappy = null,
            Outpost = takes.Outpost ? null : inventory.Outpost,
            OfferTransactions = takes.LimitedOffers ? [] : inventory.OfferTransactions,
            Quests = resetQuests ? [] : inventory.Quests,
            // The Codex stays, also what quests showed in it.
            CodexTexts = resetQuests ? catalog.CodexBook.With(inventory.CodexTexts, catalog.CodexBook.Unlocked(inventory.CodexTexts, inventory.Quests)) : inventory.CodexTexts,
        };
    }

    /// <summary>
    /// What departing with <paramref name="caravan"/> gives the next Raider: its rewards, one for each part of its challenge that is done, the skill
    /// points and the next buff. A reward the wallet has no room for is lost: nothing may keep the player from leaving.
    /// </summary>
    /// <param name="next">The next Raider.</param>
    /// <param name="last">The Raider who left.</param>
    /// <param name="caravan">The Expedition.</param>
    /// <param name="windowId">The window they signed up in.</param>
    /// <param name="departedAt">When it departed, in Unix seconds.</param>
    /// <param name="etag">Version of the new items.</param>
    /// <param name="updatedAt">When they are given, in Unix milliseconds.</param>
    internal PlayerInventory GiveForDeparture(PlayerInventory next, PlayerInventory last, ProjectDefinition caravan, long windowId, long departedAt, string etag, long updatedAt)
    {
        ProjectGoal challenge = caravan.Steps[^1].Goals[0];
        int done = Math.Min(challenge.MaxRewards, DoneObjectives(last, (int)challenge.TargetIds[0]));
        next = (caravan.Description.Rewards.RewardedItems ?? []).Concat(Enumerable.Repeat(challenge.RewardPackage.RewardedItems ?? [], done).SelectMany(rewards => rewards))
            .Aggregate(next, (given, reward) => GiveQuestReward(given, new QuestRewardPackage([reward]), etag, updatedAt, overflow: true) ?? given);

        PlayerExpeditions before = last.Expeditions ?? PlayerExpeditions.None;
        ExpeditionSkillPoints points = catalog.Expeditions.SkillPoints;
        int earned = (int)Math.Min(Math.Min(points.Most, Worth(last) / points.Worth), Math.Max(0, points.MostInAll - before.SkillPoints));
        PlayerProjects projects = next.Projects ?? PlayerProjects.None;
        // Whoever starts over with this caravan one day has its quests to do again.
        HashSet<long> quests = [.. caravan.Goals.Where(goal => goal.GoalType == ProjectGoalTypes.CompleteQuests).SelectMany(goal => goal.TargetIds)];
        return next with
        {
            Stash = next.Stash with { ExpeditionContainerAssetId = catalog.ExpeditionContainer(before.Departed + 1) },
            Expeditions = catalog.ExpeditionBook.Departed(before, caravan, windowId, departedAt, earned),
            Projects = projects.With(new PlayerProjectState(caravan.Id, [], [.. caravan.Steps.Select(step => step.Id)], Completed: true) { Departed = true }) with
            {
                Quests = [.. projects.Quests.Where(quest => !quests.Contains(quest.QuestId))],
            },
        };
    }

    // What is set aside goes the way of what it would be: the workshop, Scrappy and known items go. Of an item nobody knows nobody can say whether it
    // was a currency, so it stays.
    private PlayerSetAside? LeftAside(PlayerSetAside? aside)
    {
        ExpeditionTakes takes = catalog.Expeditions.Takes;
        PlayerSetAside? left = aside is null ? null : new PlayerSetAside
        {
            Items = [.. aside.Items.Where(item => !catalog.Knows(item.Type) || (catalog.IsCurrency(item.Type) && !takes.Currencies.Contains(catalog.AssetId(item.Type))))],
            Unlocks = aside.Unlocks,
            OfferTransactions = takes.LimitedOffers ? [] : aside.OfferTransactions,
        };
        return left is { Count: > 0 } ? left : null;
    }

    // How many goals of a project's quest are done, groups not counted.
    private int DoneObjectives(PlayerInventory inventory, int id) =>
        inventory.Projects?.Quests.FirstOrDefault(state => state.QuestId == id) is { } saved && catalog.ProjectBook.Quest(id) is { } quest
            && catalog.ProjectBook.WithPassed(saved) is var shown
            ? quest.Goals.Values.Count(goal => goal.Kind == QuestGoalKind.Atomic && goal.IsDone(other => shown.Goals.FirstOrDefault(amount => amount.GoalId == other)?.Amount ?? 0)) : 0;
}
