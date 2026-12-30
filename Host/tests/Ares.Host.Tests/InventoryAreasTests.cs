using Ares.Host.Services.Inventory;

namespace Ares.Host.Tests;

public sealed class InventoryAreasTests
{
    private static OwnedItem Item(string id) =>
        new(id, $"type-{id}", 1, OwnedItem.FullDurability, OwnedItem.FullDurability, $"etag-{id}", 100);

    private static PlayerInventory EmptyInventory() =>
        new(
            Revision: 1,
            Stash: new PlayerStash(10, []),
            Loadout: new PlayerLoadoutState(
                Augment: null,
                Shield: null,
                MainWeapon: null,
                SecondaryWeapon: null,
                Backpack: new PlayerItemContainer([]),
                QuickUse: new PlayerItemContainer([]),
                SafePockets: new PlayerItemContainer([])));

    [Theory]
    [InlineData(nameof(InventoryArea.Backpack), true)]
    [InlineData(nameof(InventoryArea.QuickUse), true)]
    [InlineData(nameof(InventoryArea.SafePockets), true)]
    [InlineData(nameof(InventoryArea.Auxiliary), true)]
    [InlineData(nameof(InventoryArea.Stash), false)]
    [InlineData(nameof(InventoryArea.Augment), false)]
    [InlineData(nameof(InventoryArea.Shield), false)]
    [InlineData(nameof(InventoryArea.MainWeapon), false)]
    [InlineData(nameof(InventoryArea.SecondaryWeapon), false)]
    [InlineData(nameof(InventoryArea.Wallet), false)]
    public void UsesSlots_MatchesCarriedContainersOnly(string areaName, bool expected)
    {
        InventoryArea area = Enum.Parse<InventoryArea>(areaName);
        Assert.Equal(expected, InventoryAreas.UsesSlots(area));
    }

    [Theory]
    [InlineData(nameof(InventoryArea.Stash))]
    [InlineData(nameof(InventoryArea.Backpack))]
    [InlineData(nameof(InventoryArea.QuickUse))]
    [InlineData(nameof(InventoryArea.SafePockets))]
    [InlineData(nameof(InventoryArea.Auxiliary))]
    [InlineData(nameof(InventoryArea.Wallet))]
    public void WithItems_AndItems_RoundTripMultiItemAreas(string areaName)
    {
        InventoryArea area = Enum.Parse<InventoryArea>(areaName);
        OwnedItem first = Item($"{area}-1");
        OwnedItem second = Item($"{area}-2");
        PlayerInventory initial = EmptyInventory();

        PlayerInventory updated = InventoryAreas.WithItems(initial, area, [first, second]);

        Assert.Equal([first, second], InventoryAreas.Items(updated, area));
        Assert.Empty(InventoryAreas.Items(initial, area));
    }

    [Theory]
    [InlineData(nameof(InventoryArea.Augment))]
    [InlineData(nameof(InventoryArea.Shield))]
    [InlineData(nameof(InventoryArea.MainWeapon))]
    [InlineData(nameof(InventoryArea.SecondaryWeapon))]
    public void WithItems_AndItems_RoundTripAndClearSingleSlotAreas(string areaName)
    {
        InventoryArea area = Enum.Parse<InventoryArea>(areaName);
        OwnedItem item = Item($"{area}-1");
        PlayerInventory initial = EmptyInventory();

        Assert.Empty(InventoryAreas.Items(initial, area));

        PlayerInventory equipped = InventoryAreas.WithItems(initial, area, [item]);
        Assert.Equal([item], InventoryAreas.Items(equipped, area));

        PlayerInventory cleared = InventoryAreas.WithItems(equipped, area, []);
        Assert.Empty(InventoryAreas.Items(cleared, area));
    }

    [Theory]
    [InlineData(nameof(InventoryArea.Augment))]
    [InlineData(nameof(InventoryArea.Shield))]
    [InlineData(nameof(InventoryArea.MainWeapon))]
    [InlineData(nameof(InventoryArea.SecondaryWeapon))]
    public void WithItems_ThrowsWhenSingleSlotReceivesMultipleItems(string areaName)
    {
        InventoryArea area = Enum.Parse<InventoryArea>(areaName);
        PlayerInventory inventory = EmptyInventory();
        Assert.Throws<InvalidOperationException>(() =>
            InventoryAreas.WithItems(inventory, area, [Item("a"), Item("b")]));
    }

    [Fact]
    public void Items_AndWithItems_ThrowForInvalidArea()
    {
        PlayerInventory inventory = EmptyInventory();
        const InventoryArea Invalid = (InventoryArea)999;

        Assert.Throws<ArgumentOutOfRangeException>(() => InventoryAreas.Items(inventory, Invalid));
        Assert.Throws<ArgumentOutOfRangeException>(() => InventoryAreas.WithItems(inventory, Invalid, []));
    }
}
