using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Quests;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

public sealed class QuestTests : IDisposable
{
    private const int ExtractQuestId = 1000001;
    private const int CollectQuestId = 1000002;
    private static readonly string[] s_testTags = ["test"];

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public void Shipped_quests_are_empty_until_extracted_from_game_data()
    {
        InventoryCatalog shipped = SyntheticHost.Catalog(Path.Combine(_database.Directory, "shipped-content"));
        InventoryStore store = new(_database.Store, TestDatabase.UserId, shipped);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);

        Assert.Empty(shipped.Quests);
        Assert.Empty(store.QuestsResponse().Quests);

        ReconcileResponse reconciled = store.ReconcileQuests(DateTimeOffset.UnixEpoch.AddMinutes(5));
        Assert.Empty(reconciled.Changeset.Quests.Updated);
        Assert.Empty(reconciled.Changeset.Quests.Created);
        Assert.Empty(reconciled.Changeset.Quests.UpdatedObjectives);
    }

    [Fact]
    public void Auto_accepted_quest_starts_active_and_reconcile_is_stable()
    {
        InventoryCatalog catalog = CreateCatalogWithTestQuests();
        InventoryStore store = Create(catalog);
        DateTimeOffset now = DateTimeOffset.UnixEpoch.AddMinutes(5);

        QuestsResponse listed = store.QuestsResponse();
        Assert.Equal([ExtractQuestId, CollectQuestId], [.. listed.Quests.Select(quest => quest.GameAssetId)]);
        Assert.Equal(QuestStatuses.Active, listed.Quests.Single(quest => quest.GameAssetId == ExtractQuestId).Status);
        Assert.Equal(QuestStatuses.Active, listed.Quests.Single(quest => quest.GameAssetId == CollectQuestId).Status);

        ReconcileResponse first = store.ReconcileQuests(now);
        ReconcileResponse second = store.ReconcileQuests(now.AddSeconds(30));
        string firstJson = JsonSerializer.Serialize(first, BackendJson.Options);
        string secondJson = JsonSerializer.Serialize(second, BackendJson.Options);
        Assert.Equal(firstJson, secondJson);
        Assert.Equal(2, first.Changeset.Quests.Updated.Count);
    }

    [Fact]
    public void Quest_state_and_progress_persist_across_reloads()
    {
        DateTimeOffset now = DateTimeOffset.UnixEpoch.AddMinutes(10);
        InventoryCatalog catalog = CreateCatalogWithTestQuests();
        InventoryStore store = Create(catalog);

        Assert.Equal(0, store.RecordQuestEvent(new QuestProgressEvent(QuestObjectiveKinds.CollectItem, 2, TargetItem: ItemTechnicalNames.MetalParts), now));

        InventoryStore reloaded = Create(catalog);
        QuestState collect = reloaded.QuestsResponse().Quests.Single(quest => quest.GameAssetId == CollectQuestId);
        Assert.Equal(QuestStatuses.Active, collect.Status);
        Assert.Equal(2, Assert.Single(collect.Objectives).Progress);
        Assert.False(Assert.Single(collect.Objectives).Completed);
    }

    [Fact]
    public void Raid_settlement_advances_extract_complete_and_collect_objectives()
    {
        DateTimeOffset now = DateTimeOffset.UnixEpoch.AddMinutes(25);
        InventoryCatalog catalog = CreateCatalogWithTestQuests();
        InventoryStore store = Create(catalog);

        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout loadout = store.Reserve(ticket);
        long metalAssetId = store.Catalog.Items.AssetIds[ItemTechnicalNames.MetalParts];
        CarriedItem loot = new(
            CarriedPlaces.Backpack,
            0,
            new InventoryItem(Guid.NewGuid().ToString("D"), metalAssetId, 3, [], 1.0, 1.0, string.Empty, "raid-loot", now.ToUnixTimeMilliseconds()));
        RaidResult result = new(ticket, TestDatabase.UserId, loadout.Revision, RaidOutcomes.Extracted, [loot]) { Experience = 100, Seconds = 120 };

        Assert.Equal(RaidSettlement.Saved, store.Settle(result, now));

        QuestsResponse after = store.QuestsResponse();
        QuestState extract = after.Quests.Single(quest => quest.GameAssetId == ExtractQuestId);
        QuestState collect = after.Quests.Single(quest => quest.GameAssetId == CollectQuestId);
        Assert.Equal(QuestStatuses.Completed, extract.Status);
        Assert.Equal(QuestStatuses.Completed, collect.Status);
        Assert.Equal(3, Assert.Single(collect.Objectives).Progress);
    }

    private InventoryCatalog CreateCatalogWithTestQuests()
    {
        string contentDir = Path.Combine(_database.Directory, "content");
        SyntheticHost.Catalog(contentDir);
        File.WriteAllText(Path.Combine(contentDir, AresContent.QuestsFile), JsonSerializer.Serialize(new
        {
            quests = new object[]
            {
                new
                {
                    gameAssetId = ExtractQuestId,
                    title = "Test Extract",
                    description = "Synthetic test quest",
                    trader = "Shani",
                    tags = s_testTags,
                    prerequisiteQuestIds = Array.Empty<int>(),
                    objectives = new object[]
                    {
                        new { id = "extract_once", kind = QuestObjectiveKinds.ExtractRaid, target = 1, description = "Extract once" },
                    },
                    reward = new { experience = 0, items = Array.Empty<object>() },
                    autoAccept = true,
                },
                new
                {
                    gameAssetId = CollectQuestId,
                    title = "Test Collect",
                    description = "Synthetic test quest",
                    trader = "Tian Wen",
                    tags = s_testTags,
                    prerequisiteQuestIds = Array.Empty<int>(),
                    objectives = new object[]
                    {
                        new
                        {
                            id = "collect_metal",
                            kind = QuestObjectiveKinds.CollectItem,
                            target = 3,
                            targetItem = ItemTechnicalNames.MetalParts,
                            description = "Collect metal",
                        },
                    },
                    reward = new { experience = 0, items = Array.Empty<object>() },
                    autoAccept = true,
                },
            },
        }));
        return SyntheticHost.CatalogOf(AresContent.Load(contentDir));
    }

    private InventoryStore Create(InventoryCatalog catalog)
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, catalog);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }
}
