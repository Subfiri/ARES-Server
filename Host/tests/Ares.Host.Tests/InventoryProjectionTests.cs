using Ares.Common.Game.Inventory;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

public sealed class InventoryProjectionTests
{
    [Fact]
    public void Client_projection_preserves_owned_item_state_and_selects_carried_items_for_raid()
    {
        OwnedItem stash = new("stash-duck", ItemTechnicalNames.RubberDuck, 3, 0.5, 1, "stash-version", 100);
        OwnedItem carried = new("carried-duck", ItemTechnicalNames.RubberDuck, 2, 0.25, 1, "carried-version", 200) { Slot = 0 };
        PlayerInventory inventory = PlayerInventory.Empty with
        {
            Stash = new PlayerStash(TestCatalog.StashContainer, [stash]),
            Loadout = PlayerInventory.Empty.Loadout with { Backpack = new PlayerItemContainer([carried]) },
        };
        InventorySnapshot snapshot = InventoryProjection.Create(TestCatalog.Real, TestDatabase.UserId, inventory).Snapshot;
        InventoryItem projected = Assert.Single(snapshot.Items, item => item.InstanceId == carried.InstanceId);
        Assert.Equal(TestCatalog.Asset(ItemTechnicalNames.RubberDuck), projected.GameAssetId);
        Assert.Equal(carried.Quantity, projected.Amount);
        Assert.Equal(carried.Durability, projected.Durability);
        Assert.Equal(carried.MaxDurability, projected.MaxDurability);
        Assert.Equal(carried.ETag, projected.ETag);
        Assert.Equal(carried.UpdatedAt, projected.UpdatedAt);
        PlayerLoadout loadout = InventorySnapshots.Loadout(snapshot);
        Assert.Contains(loadout.Items, item => item.InstanceId == carried.InstanceId);
        Assert.DoesNotContain(loadout.Items, item => item.InstanceId == stash.InstanceId);
    }

    [Fact]
    public void Stash_slots_keep_items_ordered_by_type_then_instance_id()
    {
        OwnedItem c = new("id-c", ItemTechnicalNames.RubberDuck, 1, 1, 1, "v1", 10);
        OwnedItem b = new("id-b", ItemTechnicalNames.RubberDuck, 1, 1, 1, "v1", 10);
        OwnedItem a = new("id-a", ItemTechnicalNames.AssortedSeeds, 1, 1, 1, "v1", 10);
        PlayerInventory inventory = PlayerInventory.Empty with { Stash = new PlayerStash(TestCatalog.StashContainer, [c, a, b]) };

        InventorySnapshot snapshot = InventoryProjection.Create(TestCatalog.Real, TestDatabase.UserId, inventory).Snapshot;
        InventoryItem stash = Assert.Single(snapshot.Items, item => item.GameAssetId == TestCatalog.StashContainer);
        Dictionary<string, InventoryItem> byId = snapshot.Items.ToDictionary(item => item.InstanceId, StringComparer.Ordinal);
        string[] placed = [.. stash.Slots.Take(3).Select(slotId => Assert.Single(byId[slotId].Slots))];

        Assert.Equal([a.InstanceId, b.InstanceId, c.InstanceId], placed);
    }

    [Fact]
    public void A_larger_stash_tier_keeps_the_container_and_existing_slot_identities()
    {
        PlayerInventory inventory = PlayerInventory.Empty with { Stash = new PlayerStash(TestCatalog.StashContainer, []) };
        long next = TestStash.Next(TestCatalog.StashContainer);
        InventorySnapshot before = InventoryProjection.Create(TestCatalog.Real, TestDatabase.UserId, inventory).Snapshot;
        InventorySnapshot expanded = InventoryProjection.Create(TestCatalog.Real, TestDatabase.UserId, inventory with { Stash = inventory.Stash with { ContainerAssetId = next } }).Snapshot;
        InventoryItem originalStash = Assert.Single(before.Items, item => item.GameAssetId == TestCatalog.StashContainer);
        InventoryItem expandedStash = Assert.Single(expanded.Items, item => item.GameAssetId == next);
        Assert.Equal(originalStash.InstanceId, expandedStash.InstanceId);
        Assert.Equal(88, expandedStash.Slots.Count);
        Assert.Equal(originalStash.Slots, expandedStash.Slots.Take(originalStash.Slots.Count));
        Assert.True(InventorySnapshots.Same(InventorySnapshots.Loadout(before), InventorySnapshots.Loadout(expanded)));
    }

    [Fact]
    public void Empty_inventory_without_stash_container_projects_cleanly()
    {
        InventorySnapshot snapshot = InventoryProjection.Create(TestCatalog.Real, TestDatabase.UserId, PlayerInventory.Empty).Snapshot;
        Assert.DoesNotContain(snapshot.Items, item => item.GameAssetId == TestCatalog.StashContainer);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Non_positive_item_quantity_is_rejected(long quantity)
    {
        OwnedItem item = new("bad-qty", ItemTechnicalNames.RubberDuck, quantity, 1, 1, "v1", 10);
        PlayerInventory inventory = PlayerInventory.Empty with { Stash = new PlayerStash(TestCatalog.StashContainer, [item]) };

        Assert.Throws<InvalidDataException>(() => InventoryProjection.Create(TestCatalog.Real, TestDatabase.UserId, inventory));
    }

    [Fact]
    public void Quantity_above_stack_limit_and_duplicate_ids_are_rejected()
    {
        long maxAmount = TestCatalog.Real.ByAsset[TestCatalog.Asset(ItemTechnicalNames.RubberDuck)].MaxAmount;
        OwnedItem overMax = new("over-max", ItemTechnicalNames.RubberDuck, maxAmount + 1, 1, 1, "v1", 10);
        PlayerInventory overMaxInventory = PlayerInventory.Empty with { Stash = new PlayerStash(TestCatalog.StashContainer, [overMax]) };
        Assert.Throws<InvalidDataException>(() => InventoryProjection.Create(TestCatalog.Real, TestDatabase.UserId, overMaxInventory));

        OwnedItem dup = new("dup-id", ItemTechnicalNames.RubberDuck, 1, 1, 1, "v1", 10);
        PlayerInventory dupInventory = PlayerInventory.Empty with { Stash = new PlayerStash(TestCatalog.StashContainer, [dup, dup]) };
        Assert.Throws<InvalidDataException>(() => InventoryProjection.Create(TestCatalog.Real, TestDatabase.UserId, dupInventory));
    }

    [Fact]
    public void Stash_overflow_and_duplicate_loadout_slots_are_rejected()
    {
        PlayerInventory noContainerWithItem = PlayerInventory.Empty with
        {
            Stash = new PlayerStash(0, [new OwnedItem("no-stash", ItemTechnicalNames.RubberDuck, 1, 1, 1, "v1", 10)]),
        };
        Assert.Throws<InvalidDataException>(() => InventoryProjection.Create(TestCatalog.Real, TestDatabase.UserId, noContainerWithItem));

        OwnedItem first = new("slot-a", ItemTechnicalNames.RubberDuck, 1, 1, 1, "v1", 10) { Slot = 0 };
        OwnedItem second = new("slot-b", ItemTechnicalNames.RubberDuck, 1, 1, 1, "v1", 10) { Slot = 0 };
        PlayerInventory duplicateSlots = PlayerInventory.Empty with
        {
            Loadout = PlayerInventory.Empty.Loadout with { Backpack = new PlayerItemContainer([first, second]) },
        };
        Assert.Throws<InvalidDataException>(() => InventoryProjection.Create(TestCatalog.Real, TestDatabase.UserId, duplicateSlots));
    }

    [Theory]
    [InlineData(-0.1, 1.0)]
    [InlineData(1.5, 1.0)]
    [InlineData(double.NaN, 1.0)]
    [InlineData(0.0, double.PositiveInfinity)]
    public void Invalid_durability_is_rejected(double durability, double maxDurability)
    {
        OwnedItem item = new("bad-dur", ItemTechnicalNames.RubberDuck, 1, durability, maxDurability, "v1", 10);
        PlayerInventory inventory = PlayerInventory.Empty with { Stash = new PlayerStash(TestCatalog.StashContainer, [item]) };

        Assert.Throws<InvalidDataException>(() => InventoryProjection.Create(TestCatalog.Real, TestDatabase.UserId, inventory));
    }

    [Fact]
    public void Non_canonical_raid_ticket_id_is_rejected()
    {
        PlayerInventory upper = PlayerInventory.Empty with { RaidTicketId = Guid.NewGuid().ToString("N") };
        Assert.Throws<InvalidDataException>(() => InventoryProjection.Create(TestCatalog.Real, TestDatabase.UserId, upper));
    }
}
