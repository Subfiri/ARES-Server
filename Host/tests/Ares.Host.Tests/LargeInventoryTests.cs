using Ares.Common.Game.Inventory;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>What the largest stash can hold and one request can remove is saved and loads again.</summary>
public sealed class LargeInventoryTests : IDisposable
{
    private const string RequestId = "big-sale";

    private readonly TestDatabase _database = new();

    // The weapon with the most mod slots.
    private static long Weapon => TestCatalog.Definitions.AssetIds.Values
        .Where(asset => !TestCatalog.Definitions.ByAsset[asset].Stackable && TestCatalog.Real.ScrapValue(asset, 1.0, 1) > 0)
        .MaxBy(asset => TestCatalog.Definitions.ModSlots(asset).Count);

    [Fact]
    public void A_full_stash_of_weapons_with_mods_is_sold_in_one_request()
    {
        InventoryStore store = OpenWith(1);
        InventoryOperationsRequest sale = Sale(store);

        ServiceReply reply = store.Commit(sale, DateTimeOffset.UnixEpoch);

        Assert.Equal(200, reply.StatusCode);
        IReadOnlyList<string> deleted = Deleted(reply);
        Assert.True(deleted.Count > InventorySnapshots.MaximumItems);
        PlayerInventory after = Open().Inventory;
        Assert.DoesNotContain(after.Stash.Items, item => item.Type == TestCatalog.Real.TechnicalName(Weapon));
        Assert.Equal(sale.Operations!.Count, after.Stash.Items.Count);

        // The client did not get the reply and asks again.
        ServiceReply repeated = Open().Commit(sale, DateTimeOffset.UnixEpoch);
        Assert.Equal(deleted, Deleted(repeated));
        Assert.Equal(after.Revision, Open().Inventory.Revision);
        Assert.Equal(after.Wallet, Open().Inventory.Wallet);
    }

    [Fact]
    public void A_sale_that_forgot_its_items_is_still_not_carried_out_twice()
    {
        InventoryStore store = OpenWith(0);
        InventoryOperationsRequest sale = Sale(store);
        Assert.Equal(200, store.Commit(sale, DateTimeOffset.UnixEpoch).StatusCode);
        for (int index = 0; index < 3; index++)
        {
            Fill(store, 0);
            Assert.Equal(200, store.Commit(Sale(store) with { RequestId = $"{RequestId}-{index}" }, DateTimeOffset.UnixEpoch).StatusCode);
        }

        PlayerInventory after = Open().Inventory;
        Assert.Equal(4, after.OperationReceipts.Count);
        Assert.Empty(after.OperationReceipts[0].DeletedItemIds);
        Assert.NotEmpty(after.OperationReceipts[^1].DeletedItemIds);

        ServiceReply repeated = Open().Commit(sale, DateTimeOffset.UnixEpoch);
        Assert.Equal(200, repeated.StatusCode);
        Assert.Empty(Deleted(repeated));
        Assert.Equal(after.Wallet, Open().Inventory.Wallet);
    }

    // The receipt as Host stored it before it could load one that long.
    [Fact]
    public void An_account_that_sold_more_than_it_could_load_before_loads_again()
    {
        _ = OpenWith(0);
        string digest = new('a', 64);
        string ids = string.Join(", ", Enumerable.Range(0, 2000).Select(index => $"\"sold-{index}\""));
        string saved = _database.InventoryJson;
        string stored = saved.Replace("\"operationReceipts\" : []",
            $"\"operationReceipts\" : [{{ \"requestId\" : \"{RequestId}\", \"sha256\" : \"{digest}\", \"deletedItemIds\" : [{ids}] }}]", StringComparison.Ordinal);
        Assert.NotEqual(saved, stored);
        _database.ReplaceInventory(stored);

        InventoryStore store = Open();

        InventoryOperationReceipt receipt = Assert.Single(store.Inventory.OperationReceipts);
        Assert.Equal(2000, receipt.DeletedItemIds.Count);
        Assert.Equal(200, store.Commit(Sale(store) with { RequestId = "next" }, DateTimeOffset.UnixEpoch).StatusCode);
        Assert.Equal(409, Open().Commit(Sale(store) with { RequestId = RequestId }, DateTimeOffset.UnixEpoch).StatusCode);
    }

    [Fact]
    public void The_largest_stash_full_of_weapons_with_every_mod_and_a_skin_is_kept_over_a_raid()
    {
        InventoryStore store = OpenWith(TestCatalog.Definitions.ModSlots(Weapon).Count);
        IReadOnlyList<OwnedItem> items = store.Inventory.Stash.Items;
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout reserved = store.Reserve(ticket);

        Assert.Equal(RaidSettlement.Saved,
            store.Settle(new RaidResult(ticket, TestDatabase.UserId, reserved.Revision, RaidOutcomes.Extracted, []), DateTimeOffset.UnixEpoch));

        Assert.Equal(items.Select(item => item.InstanceId), Open().Inventory.Stash.Items.Select(item => item.InstanceId));
    }

    private InventoryStore Open()
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }

    private InventoryStore OpenWith(int mods)
    {
        InventoryStore store = Open();
        Fill(store, mods);
        return store;
    }

    // Fills the largest stash with the weapon, each with a skin and so many mods.
    private static void Fill(InventoryStore store, int mods)
    {
        long weapon = Weapon;
        PlayerStash largest = new(TestCatalog.Content.Stash.Tiers[^1].GameAssetId, [])
        {
            BonusContainerAssetId = TestCatalog.Content.Stash.BonusTiers[^1].GameAssetId,
        };
        long? skin = TestCatalog.Definitions.Skins.SlotOf(weapon)?.Skins[0];
        OwnedItem[] items =
        [
            .. Enumerable.Range(0, TestCatalog.Real.StashCapacity(largest)).Select(_ => New(weapon)
                .WithMods(TestCatalog.Definitions.ModSlots(weapon).Take(mods).Select((slot, index) =>
                    New(((SingleItemSlot)TestCatalog.Definitions.ByAsset[slot].SlotConfig!).AllowedSlotAssetIds[0]) with { Slot = index })) with
            {
                Skin = skin is { } asset ? new OwnedSkin(Guid.NewGuid().ToString("D"), asset, "test", 0) : null,
            }),
        ];
        store.Import(store.Inventory with { Stash = largest with { Items = items } }, store.Inventory.Revision);
        return;

        static OwnedItem New(long asset) => new(Guid.NewGuid().ToString("D"), TestCatalog.Real.TechnicalName(asset), 1, OwnedItem.FullDurability, OwnedItem.FullDurability, "test", 0);
    }

    private static InventoryOperationsRequest Sale(InventoryStore store) =>
        new([.. store.Inventory.Stash.Items.Select(item => new ScrapItem(item.InstanceId, null))], RequestId);

    private static IReadOnlyList<string> Deleted(ServiceReply reply) => Assert.IsType<InventoryOperationsResponse>(reply.Body).Changeset.Items.Deleted;

    public void Dispose() => _database.Dispose();
}
