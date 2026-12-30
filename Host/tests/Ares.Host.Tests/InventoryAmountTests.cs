using Ares.Common.Game.Inventory;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

public sealed class InventoryAmountTests : IDisposable
{
    private const string SplitId = "0f6c2a1e-7b3d-4c5a-9e8f-1a2b3c4d5e6f";
    private readonly TestDatabase _database = new();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Splitting_creates_a_placed_stack_and_reduces_the_source(bool intoBackpack)
    {
        InventoryStore store = Create();
        string source = AddAmmo(store, 30);
        string target = intoBackpack ? BackpackSlot(store) : StashSlot(store, 5);
        ServiceReply reply = store.Commit(Request(new MoveItemAmount(source, SplitId, 15), new SetItemParents(SplitId, [target])), DateTimeOffset.UnixEpoch);

        Assert.Equal(200, reply.StatusCode);
        ItemChanges changes = Changes(reply);
        Assert.Equal(15, Assert.Single(changes.Created, item => item.InstanceId == SplitId).Amount);
        Assert.Contains(changes.Updated, item => item.InstanceId == source && item.Amount == 15);
        Assert.Empty(changes.Deleted);
        Assert.Equal(15, Amount(store, source));
        Assert.Equal(15, Amount(store, SplitId));
        Assert.Equal(intoBackpack, store.Inventory.Loadout.Backpack.Items.Any(item => item.InstanceId == SplitId));
    }

    [Fact]
    public void Merging_a_whole_stack_deletes_the_source()
    {
        InventoryStore store = Create();
        string target = AddAmmo(store, 30);
        string source = AddAmmo(store, 20);
        ServiceReply reply = store.Commit(Request(new MoveItemAmount(source, target, 20)), DateTimeOffset.UnixEpoch);

        Assert.Equal(200, reply.StatusCode);
        ItemChanges changes = Changes(reply);
        Assert.Equal([source], changes.Deleted);
        Assert.Contains(changes.Updated, item => item.InstanceId == target && item.Amount == 50);
        Assert.Equal(50, Amount(store, target));
        Assert.DoesNotContain(store.Inventory.Stash.Items, item => item.InstanceId == source);
    }

    [Fact]
    public void Unloading_the_backpack_after_a_raid_knows_the_items_by_the_ids_the_raid_gave_them()
    {
        InventoryStore store = Create();
        string stack = AddAmmo(store, 30);
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout reserved = store.Reserve(ticket);
        InventoryItem ammo = Found(ItemTechnicalNames.HeavyAmmo, 20);
        InventoryItem duck = Found(ItemTechnicalNames.RubberDuck, 1);
        InventoryItem pocket = Found(ItemTechnicalNames.RubberDuck, 1);
        Assert.Equal(RaidSettlement.Saved, store.Settle(new RaidResult(ticket, TestDatabase.UserId, reserved.Revision, RaidOutcomes.Extracted,
        [
            new CarriedItem(CarriedPlaces.Backpack, 0, ammo),
            new CarriedItem(CarriedPlaces.Backpack, 3, duck),
            new CarriedItem(CarriedPlaces.SafePockets, 0, pocket),
        ]), DateTimeOffset.UnixEpoch));

        // The client tops up the stacks in the stash and moves the rest there, all at once.
        ServiceReply reply = store.Commit(Request(new MoveItemAmount(ammo.InstanceId, stack, 20), new SetItemParents(duck.InstanceId, [StashSlot(store, 5)]),
            new SetItemParents(pocket.InstanceId, [StashSlot(store, 6)])), DateTimeOffset.UnixEpoch);

        Assert.Equal(200, reply.StatusCode);
        Assert.Empty(store.Inventory.Loadout.Backpack.Items);
        Assert.Empty(store.Inventory.Loadout.SafePockets.Items);
        Assert.Equal(50, Amount(store, stack));
        Assert.Contains(store.Inventory.Stash.Items, item => item.InstanceId == duck.InstanceId);
        Assert.Contains(store.Inventory.Stash.Items, item => item.InstanceId == pocket.InstanceId);
        return;

        static InventoryItem Found(string item, long amount) => new(Guid.NewGuid().ToString("D"), TestCatalog.Asset(item), amount, [], OwnedItem.FullDurability,
            OwnedItem.FullDurability, "", "", 0);
    }

    [Fact]
    public void A_parent_move_of_a_merged_away_stack_is_ignored()
    {
        InventoryStore store = Create();
        string target = AddAmmo(store, 30);
        string source = AddAmmo(store, 20);
        ServiceReply reply = store.Commit(Request(new SetItemParents(source, [BackpackSlot(store)]), new MoveItemAmount(source, target, 20)),
            DateTimeOffset.UnixEpoch);

        Assert.Equal(200, reply.StatusCode);
        Assert.Equal(50, Amount(store, target));
        Assert.Empty(store.Inventory.Loadout.Backpack.Items);
    }

    [Fact]
    public void Invalid_amount_moves_change_nothing()
    {
        InventoryStore store = Create();
        long max = MaxAmmo(store);
        string full = AddAmmo(store, max);
        string partial = AddAmmo(store, 1);
        string duck = store.Inventory.Stash.Items.Single(item => item.Type == ItemTechnicalNames.RubberDuck).InstanceId;
        store.AddItem(ItemTechnicalNames.FerroI, DateTimeOffset.UnixEpoch);
        string ferro = store.Inventory.Stash.Items.Single(item => item.Type == ItemTechnicalNames.FerroI).InstanceId;
        PlayerInventory before = store.Inventory;

        InventoryOperationsRequest[] rejected =
        [
            Request(new MoveItemAmount(partial, full, 1)),
            Request(new MoveItemAmount(partial, full, long.MaxValue)),
            Request(new MoveItemAmount(partial, SplitId, 2), new SetItemParents(SplitId, [StashSlot(store, 5)])),
            Request(new MoveItemAmount(full, SplitId, 1)),
            Request(new MoveItemAmount(full, duck, 1)),
            Request(new MoveItemAmount(full, partial, 0)),
            Request(new MoveItemAmount(full, partial, -1)),
            Request(new MoveItemAmount(full, StashSlot(store, 5), 1), new SetItemParents(StashSlot(store, 5), [StashSlot(store, 6)])),
            Request(new MoveItemAmount(ferro, SplitId, 1), new SetItemParents(SplitId, [StashSlot(store, 5)])),
        ];
        Assert.All(rejected.Select(request => store.Commit(request, DateTimeOffset.UnixEpoch).StatusCode), status => Assert.Equal(400, status));

        Assert.Equal(before.Revision, store.Inventory.Revision);
        Assert.Equal(before.Stash.Items, store.Inventory.Stash.Items);
    }

    [Fact]
    public void Post_raid_partial_merge_and_split_preserve_bounds_without_deleting_items()
    {
        InventoryStore store = Create();
        long max = MaxAmmo(store);
        string stashStack = AddAmmo(store, max - 5);
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout reserved = store.Reserve(ticket);
        InventoryItem ammo = new(Guid.NewGuid().ToString("D"), TestCatalog.Asset(ItemTechnicalNames.HeavyAmmo), 12, [], OwnedItem.FullDurability,
            OwnedItem.FullDurability, "", "", 0);
        Assert.Equal(RaidSettlement.Saved, store.Settle(new RaidResult(ticket, TestDatabase.UserId, reserved.Revision, RaidOutcomes.Extracted,
        [
            new CarriedItem(CarriedPlaces.Backpack, 0, ammo),
        ]), DateTimeOffset.UnixEpoch));

        // Exceeding stash stack capacity is rejected atomically with no item loss.
        Assert.Equal(400, store.Commit(Request(new MoveItemAmount(ammo.InstanceId, stashStack, 6)), DateTimeOffset.UnixEpoch).StatusCode);
        Assert.Equal(max - 5, Amount(store, stashStack));
        Assert.Equal(12, Amount(store, ammo.InstanceId));

        // Topping up the stash stack to max and leaving the remainder in the backpack succeeds.
        ServiceReply reply = store.Commit(Request(new MoveItemAmount(ammo.InstanceId, stashStack, 5)), DateTimeOffset.UnixEpoch);
        Assert.Equal(200, reply.StatusCode);
        Assert.Equal(max, Amount(store, stashStack));
        Assert.Equal(7, Amount(store, ammo.InstanceId));

        // Splitting the remainder into the stash keeps total quantity exact.
        ServiceReply splitReply = store.Commit(Request(new MoveItemAmount(ammo.InstanceId, SplitId, 4), new SetItemParents(SplitId, [StashSlot(store, 5)])),
            DateTimeOffset.UnixEpoch);
        Assert.Equal(200, splitReply.StatusCode);
        Assert.Equal(3, Amount(store, ammo.InstanceId));
        Assert.Equal(4, Amount(store, SplitId));
        Assert.Equal(max + 7, Amount(store, stashStack) + Amount(store, ammo.InstanceId) + Amount(store, SplitId));
    }

    [Fact]
    public void A_repeated_split_request_is_applied_once()
    {
        InventoryStore store = Create();
        string source = AddAmmo(store, 30);
        InventoryOperationsRequest request = Request(new MoveItemAmount(source, SplitId, 10), new SetItemParents(SplitId, [StashSlot(store, 5)])) with
        {
            RequestId = "split",
        };

        Assert.Equal(200, store.Commit(request, DateTimeOffset.UnixEpoch).StatusCode);
        Assert.Equal(200, store.Commit(request, DateTimeOffset.UnixEpoch).StatusCode);
        Assert.Equal(20, Amount(store, source));
        Assert.Equal(10, Amount(store, SplitId));
    }

    private static InventoryOperationsRequest Request(params InventoryOperation[] operations) => new(operations, "");

    private static ItemChanges Changes(ServiceReply reply) => Assert.IsType<InventoryOperationsResponse>(reply.Body).Changeset.Items;

    private static long Amount(InventoryStore store, string itemId) => store.Snapshot.Items.Single(item => item.InstanceId == itemId).Amount;

    private static long MaxAmmo(InventoryStore store) =>
        store.GameData(DateTimeOffset.UnixEpoch).ItemDescriptions.ItemDescriptions.Single(item => item.GameAssetId == TestCatalog.Asset(ItemTechnicalNames.HeavyAmmo)).MaxAmount;

    private static string AddAmmo(InventoryStore store, long quantity)
    {
        HashSet<string> existing = [.. store.Inventory.Stash.Items.Select(item => item.InstanceId)];
        store.AddItem(ItemTechnicalNames.HeavyAmmo, DateTimeOffset.UnixEpoch, quantity);
        return store.Inventory.Stash.Items.Single(item => !existing.Contains(item.InstanceId)).InstanceId;
    }

    private static string StashSlot(InventoryStore store, int index) =>
        store.Snapshot.Items.Single(item => item.GameAssetId == TestCatalog.StashContainer).Slots[index];

    private static string BackpackSlot(InventoryStore store) => store.Snapshot.Items.Single(item => item.GameAssetId == TestCatalog.BackpackContainer).Slots[0];

    private InventoryStore Create()
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }

    public void Dispose() => _database.Dispose();
}
