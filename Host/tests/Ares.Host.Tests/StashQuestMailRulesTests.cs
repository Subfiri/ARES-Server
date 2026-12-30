using System.Globalization;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Quests;
using Ares.Common.Testing;
using Ares.Host.Services.Content;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Social;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>
/// Fast deterministic unit tests for stash capacity/upgrade edge cases, quest unlock/reward/hand-in rules,
/// and inbox claim/expiry/concurrency edge cases. Runs without MongoDB or ARES_GAMEDATA_DIR.
/// </summary>
public sealed class StashQuestMailRulesTests : IDisposable
{
    private const long UserA = 101;
    private const long UserB = 202;
    private const long T0 = 1_750_000_000;
    private const string Etag = "after";
    private const int QuestOne = 1;
    private const int QuestTwo = 2;
    private const int QuestThree = 3;
    private const int GoalPing = 11;
    private const int GoalDeliver = 12;
    private const int GoalObtain = 13;
    private const long FirstBonusTier = 4_000_006;
    private const long SecondTier = 4_000_003;
    private const long SecondBonusTier = 4_000_007;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-stash-quest-mail-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void Stash_upgrade_prices_reject_negative_coins_wrong_counts_and_non_positive_bonus_values()
    {
        AresContent content = SyntheticHost.Content(Path.Combine(_directory, "content-prices"));
        StashContent stash = content.Stash;

        Assert.Throws<ArgumentException>(() => new StashUpgradePrices(stash, [-1]));
        Assert.Throws<ArgumentException>(() => new StashUpgradePrices(stash, [10, 20]));
        Assert.Throws<ArgumentException>(() => new StashUpgradePrices(stash, [100], [0]));
        Assert.Throws<ArgumentException>(() => new StashUpgradePrices(stash, [100], [-5]));
        Assert.Throws<ArgumentException>(() => new StashUpgradePrices(stash, [100], [100, 200]));
    }

    [Fact]
    public void Stash_capacity_sums_main_and_bonus_tiers_handles_zero_and_rejects_unknown_tier()
    {
        AresContent content = SyntheticHost.Content(Path.Combine(_directory, "content-cap"));
        InventoryCatalog catalog = SyntheticHost.CatalogOf(content);

        Assert.Equal(4, catalog.StashCapacity(new PlayerStash(SyntheticHost.FirstTier, []) { BonusContainerAssetId = FirstBonusTier }));
        Assert.Equal(6, catalog.StashCapacity(new PlayerStash(SyntheticHost.FirstTier, []) { BonusContainerAssetId = SecondBonusTier }));
        Assert.Equal(8, catalog.StashCapacity(new PlayerStash(SecondTier, []) { BonusContainerAssetId = SecondBonusTier }));
        Assert.Equal(0, catalog.StashCapacity(new PlayerStash(0, []) { BonusContainerAssetId = 0 }));
        Assert.Throws<InvalidDataException>(() => catalog.StashCapacity(new PlayerStash(9_999_999, []) { BonusContainerAssetId = 0 }));
    }

    [Fact]
    public void Stash_upgrade_checks_target_tier_and_rejects_upgrading_last_bonus_tier()
    {
        AresContent content = SyntheticHost.Content(Path.Combine(_directory, "content-upgrade"));
        InventoryCatalog catalog = SyntheticHost.CatalogOf(content);
        InventoryRules rules = new(catalog);
        PlayerInventory inventory = EmptyInventory(
            wallet: [Item("coins-1", ItemTechnicalNames.Coins, SyntheticHost.UpgradeCoins)]);
        InventorySnapshot snapshot = InventoryProjection.Create(catalog, UserA, inventory).Snapshot;
        string mainId = snapshot.Items.Single(item => item.GameAssetId == SyntheticHost.FirstTier).InstanceId;

        Assert.Null(Upgrade(rules, inventory, snapshot, new UpgradeItem(mainId, null, 9_999_999), out string wrongTarget));
        Assert.Equal("item_not_upgradable", wrongTarget);

        PlayerInventory? upgraded = Upgrade(rules, inventory, snapshot, new UpgradeItem(mainId, null, SecondTier), out _);
        Assert.NotNull(upgraded);
        Assert.Equal(SecondTier, upgraded.Stash.ContainerAssetId);
        Assert.Empty(upgraded.Wallet);

        PlayerInventory maxed = upgraded with { Stash = upgraded.Stash with { BonusContainerAssetId = SecondBonusTier } };
        InventorySnapshot maxedSnap = InventoryProjection.Create(catalog, UserA, maxed).Snapshot;
        string bonusId = maxedSnap.Items.Single(item => item.GameAssetId == SecondBonusTier).InstanceId;
        Assert.Null(Upgrade(rules, maxed, maxedSnap, new UpgradeItem(bonusId, null, 0), out string maxedReason));
        Assert.Equal("item_not_upgradable", maxedReason);
    }

    [Fact]
    public void Stash_bonus_upgrade_pays_accepted_scrap_value_and_rejects_insufficient_value()
    {
        AresContent content = SyntheticHost.Content(Path.Combine(_directory, "content-bonus"));
        InventoryCatalog catalog = SyntheticHost.CatalogOf(content);
        InventoryRules rules = new(catalog);
        long metalAsset = SyntheticHost.Asset(ItemTechnicalNames.MetalParts);
        long unit = catalog.ScrapValue(metalAsset, OwnedItem.FullDurability, 1);
        Assert.True(unit > 0);
        long needed = (1000 + unit - 1) / unit;

        PlayerInventory poor = EmptyInventory(stash: [Item("metal-1", ItemTechnicalNames.MetalParts, needed - 1)]);
        InventorySnapshot poorSnap = InventoryProjection.Create(catalog, UserA, poor).Snapshot;
        string bonusId = poorSnap.Items.Single(item => item.GameAssetId == FirstBonusTier).InstanceId;
        UpgradePayment shortPay = new([new ItemAmountToConsume("metal-1", needed - 1)]);
        Assert.Null(Upgrade(rules, poor, poorSnap, new UpgradeItem(bonusId, shortPay, 0), out string shortReason));
        Assert.Equal("upgrade_cost_not_met", shortReason);

        PlayerInventory rich = EmptyInventory(stash: [Item("metal-1", ItemTechnicalNames.MetalParts, needed)]);
        InventorySnapshot richSnap = InventoryProjection.Create(catalog, UserA, rich).Snapshot;
        UpgradePayment fullPay = new([new ItemAmountToConsume("metal-1", needed)]);
        PlayerInventory? upgraded = Upgrade(rules, rich, richSnap, new UpgradeItem(bonusId, fullPay, 0), out _);
        Assert.NotNull(upgraded);
        Assert.Equal(SecondBonusTier, upgraded.Stash.BonusContainerAssetId);
        Assert.Empty(upgraded.Stash.Items);
    }

    [Fact]
    public void Quest_with_two_prerequisites_opens_only_after_both_are_completed()
    {
        string dir = Path.Combine(_directory, "content-prereq");
        _ = SyntheticHost.Content(dir);
        TestQuests.Write(dir,
            TestQuests.Quest(QuestOne, [], TestQuests.Goal(GoalPing, QuestActionTypes.Ping)),
            TestQuests.Quest(QuestTwo, [], TestQuests.Goal(21, QuestActionTypes.Photo)),
            TestQuests.Quest(QuestThree, [QuestOne, QuestTwo], TestQuests.Goal(31, QuestActionTypes.Ping)));
        InventoryCatalog catalog = SyntheticHost.CatalogOf(AresContent.Load(dir));
        QuestDefinition third = catalog.Quests.Single(q => q.Id == QuestThree);

        Assert.Null(QuestBook.State([], third));
        Assert.Null(QuestBook.State([new PlayerQuestState(QuestOne, QuestStatuses.Completed, [], "tag", 1)], third));
        Assert.Equal(QuestStatuses.Awaiting, QuestBook.State([
            new PlayerQuestState(QuestOne, QuestStatuses.Completed, [], "tag", 1),
            new PlayerQuestState(QuestTwo, QuestStatuses.Completed, [], "tag", 2),
        ], third));
    }

    [Fact]
    public void Quest_hand_in_and_reward_rules_cover_obtain_deliver_xp_cap_and_unlock_dedup()
    {
        string dir = Path.Combine(_directory, "content-quests");
        _ = SyntheticHost.Content(dir);
        InventoryCatalog baseCatalog = SyntheticHost.CatalogOf(AresContent.Load(dir));
        long xpAsset = baseCatalog.Levels.ExperienceItemAssetId;
        long metalAsset = SyntheticHost.Asset(ItemTechnicalNames.MetalParts);
        long unlockAsset = baseCatalog.UnlockItems.Concat(baseCatalog.RecipeUnlocks).First();
        TestQuests.Write(dir,
            TestQuests.Quest(QuestOne, [],
                TestQuests.Group(10, QuestObjectiveNodeKinds.AllOf, GoalObtain, GoalDeliver),
                TestQuests.Goal(GoalObtain, QuestActionTypes.Obtain, 2, (QuestParameters.Item, metalAsset.ToString(CultureInfo.InvariantCulture))),
                TestQuests.Goal(GoalDeliver, QuestActionTypes.Deliver, 3, (QuestParameters.Item, metalAsset.ToString(CultureInfo.InvariantCulture)))) with
            {
                CompleteRewardPackage = TestQuests.Reward((xpAsset, 500), (unlockAsset, 1)),
            });
        InventoryCatalog catalog = SyntheticHost.CatalogOf(AresContent.Load(dir));
        InventoryRules rules = new(catalog);
        QuestDefinition quest = catalog.Quests.Single();

        PlayerInventory inventory = EmptyInventory(stash: [Item("metal-1", ItemTechnicalNames.MetalParts, 5)]) with
        {
            Experience = LevelTracks.MaximumAmount - 100,
            Unlocks = [unlockAsset],
        };

        // Obtain goal counts owned items without consuming them.
        Assert.Equal(2, rules.QuestAmount(inventory, quest.Goals[GoalObtain], []));
        PlayerInventory? afterObtainOnly = rules.HandIn(inventory, [quest.Goals[GoalObtain]], Etag, T0, out bool obtainFull);
        Assert.NotNull(afterObtainOnly);
        Assert.False(obtainFull);
        Assert.Equal(5, afterObtainOnly.Stash.Items.Sum(i => i.Quantity));

        // Deliver goal consumes exact amount and reward caps XP + deduplicates existing unlock.
        PlayerInventory? afterDeliver = rules.HandIn(inventory, [quest.Goals[GoalDeliver]], Etag, T0, out bool deliverFull);
        Assert.NotNull(afterDeliver);
        Assert.False(deliverFull);
        Assert.Equal(2, afterDeliver.Stash.Items.Sum(i => i.Quantity));

        PlayerInventory? rewarded = rules.GiveQuestReward(afterDeliver, quest.Description.CompleteRewardPackage, Etag, T0);
        Assert.NotNull(rewarded);
        Assert.Equal(LevelTracks.MaximumAmount, rewarded.Experience);
        Assert.Single(rewarded.Unlocks, unlockAsset);

        // Full stash rejects item reward cleanly.
        OwnedItem[] full = [.. Enumerable.Range(0, catalog.StashCapacity(inventory.Stash))
            .Select(slot => Item($"duck-{slot}", ItemTechnicalNames.RubberDuck, 1000) with { Slot = slot })];
        PlayerInventory fullInv = inventory with { Stash = inventory.Stash with { Items = full } };
        QuestRewardPackage itemReward = TestQuests.Reward((SyntheticHost.Asset(ItemTechnicalNames.Wires), 1));
        Assert.Null(rules.GiveQuestReward(fullInv, itemReward, Etag, T0));
    }

    [Fact]
    public void Inbox_isolates_users_allows_claiming_read_messages_and_returns_multiple_attachments()
    {
        InboxService inbox = new();
        InboxMessage msg = inbox.Deliver(
            UserA,
            "  Quartermaster  ",
            "  Supply Drop  ",
            "Two rewards",
            T0,
            T0 + 60,
            [new InboxAttachment(100, 5), new InboxAttachment(200, 12)]);

        Assert.Equal("Quartermaster", msg.Sender);
        Assert.Equal("Supply Drop", msg.Subject);

        InboxClaimResult wrongUser = inbox.ClaimAttachments(UserB, msg.MessageId, T0 + 1);
        Assert.False(wrongUser.Succeeded);
        Assert.Equal("message_not_found", wrongUser.Error);
        Assert.Null(inbox.MarkRead(UserB, msg.MessageId, T0 + 1));

        InboxMessage? read = inbox.MarkRead(UserA, msg.MessageId, T0 + 1);
        Assert.NotNull(read);
        Assert.True(read.IsRead);
        Assert.False(read.IsClaimed);

        InboxClaimResult claimed = inbox.ClaimAttachments(UserA, msg.MessageId, T0 + 2);
        Assert.True(claimed.Succeeded);
        Assert.Equal([new InboxAttachment(100, 5), new InboxAttachment(200, 12)], claimed.ClaimedAttachments);

        InboxClaimResult repeated = inbox.ClaimAttachments(UserA, msg.MessageId, T0 + 3);
        Assert.False(repeated.Succeeded);
        Assert.Equal("already_claimed", repeated.Error);
        Assert.Empty(repeated.ClaimedAttachments);
        Assert.Null(repeated.Message);
    }

    [Fact]
    public void Inbox_list_pagination_tie_breaking_expiry_boundary_and_validation()
    {
        InboxService inbox = new();
        Assert.Empty(inbox.List(UserB, T0));
        Assert.Equal(0, inbox.PruneExpired(UserB, T0));
        Assert.Throws<ArgumentOutOfRangeException>(() => inbox.List(UserA, T0, offset: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => inbox.List(UserA, T0, limit: -1));
        Assert.Throws<ArgumentException>(() => inbox.Deliver(UserA, "Sys", "Sub", "Body", T0, attachments: [new InboxAttachment(1, -3)]));

        InboxMessage first = inbox.Deliver(UserA, "Sys", "A", "Body", T0, T0 + 10);
        InboxMessage second = inbox.Deliver(UserA, "Sys", "B", "Body", T0, T0 + 10);

        Assert.Empty(inbox.List(UserA, T0, limit: 0));
        Assert.Empty(inbox.List(UserA, T0, offset: 5));

        string[] expectedOrder = [.. new[] { first.MessageId, second.MessageId }.Order(StringComparer.Ordinal)];
        Assert.Equal(expectedOrder, inbox.List(UserA, T0 + 9).Select(m => m.MessageId));
        Assert.Equal(0, inbox.PruneExpired(UserA, T0 + 9));
        Assert.Equal(2, inbox.PruneExpired(UserA, T0 + 10));
        Assert.Empty(inbox.List(UserA, T0 + 10));
    }

    [Fact]
    public async Task Inbox_concurrent_claims_succeed_exactly_once()
    {
        InboxService inbox = new();
        InboxMessage msg = inbox.Deliver(UserA, "System", "Race", "Body", T0, attachments: [new InboxAttachment(999, 1)]);

        Task<InboxClaimResult>[] tasks = [.. Enumerable.Range(0, 16)
            .Select(_ => Task.Run(() => inbox.ClaimAttachments(UserA, msg.MessageId, T0 + 1)))];
        InboxClaimResult[] results = await Task.WhenAll(tasks);

        Assert.Single(results, r => r.Succeeded);
        Assert.Equal(15, results.Count(r => !r.Succeeded && r.Error == "already_claimed"));
    }

    private static OwnedItem Item(string id, string type, long quantity) =>
        new(id, type, quantity, OwnedItem.FullDurability, OwnedItem.FullDurability, "tag", 0);

    private static PlayerInventory? Upgrade(InventoryRules rules, PlayerInventory inventory, InventorySnapshot snapshot,
        UpgradeItem op, out string rejection) =>
        rules.Apply(inventory, [op], snapshot.Items.ToDictionary(item => item.InstanceId, StringComparer.Ordinal), Etag, T0, T0, out rejection)?.Inventory;

    private static PlayerInventory EmptyInventory(
        IReadOnlyList<OwnedItem>? stash = null, IReadOnlyList<OwnedItem>? wallet = null) =>
        new(
            Revision: 1,
            Stash: new PlayerStash(SyntheticHost.FirstTier, stash ?? []) { BonusContainerAssetId = FirstBonusTier },
            Loadout: new PlayerLoadoutState(
                Augment: null,
                Shield: null,
                MainWeapon: null,
                SecondaryWeapon: null,
                Backpack: new PlayerItemContainer([]),
                QuickUse: new PlayerItemContainer([]),
                SafePockets: new PlayerItemContainer([])))
        {
            Wallet = wallet ?? [],
            Unlocks = [],
        };
}
