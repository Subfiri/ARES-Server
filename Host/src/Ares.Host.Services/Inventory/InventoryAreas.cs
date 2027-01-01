namespace Ares.Host.Services.Inventory;

/// <summary>The owned items of each inventory area of a player's state.</summary>
internal static class InventoryAreas
{
    internal static bool UsesSlots(InventoryArea area) => area is InventoryArea.Backpack or InventoryArea.QuickUse or InventoryArea.SafePockets or InventoryArea.Auxiliary;

    internal static IReadOnlyList<OwnedItem> Items(PlayerInventory inventory, InventoryArea area) => area switch
    {
        InventoryArea.Stash => inventory.Stash.Items,
        InventoryArea.Backpack => inventory.Loadout.Backpack.Items,
        InventoryArea.QuickUse => inventory.Loadout.QuickUse.Items,
        InventoryArea.SafePockets => inventory.Loadout.SafePockets.Items,
        InventoryArea.Auxiliary => inventory.Loadout.Auxiliary.Items,
        InventoryArea.Augment => Single(inventory.Loadout.Augment),
        InventoryArea.Shield => Single(inventory.Loadout.Shield),
        InventoryArea.MainWeapon => Single(inventory.Loadout.MainWeapon),
        InventoryArea.SecondaryWeapon => Single(inventory.Loadout.SecondaryWeapon),
        InventoryArea.Wallet => inventory.Wallet,
        InventoryArea.Outpost => inventory.Outpost?.Items ?? [],
        _ => throw new ArgumentOutOfRangeException(nameof(area)),
    };

    internal static PlayerInventory WithItems(PlayerInventory inventory, InventoryArea area, IReadOnlyList<OwnedItem> items)
    {
        PlayerLoadoutState loadout = inventory.Loadout;
        return area switch
        {
            InventoryArea.Stash => inventory with { Stash = inventory.Stash with { Items = items } },
            InventoryArea.Backpack => inventory with { Loadout = loadout with { Backpack = new PlayerItemContainer(items) } },
            InventoryArea.QuickUse => inventory with { Loadout = loadout with { QuickUse = new PlayerItemContainer(items) } },
            InventoryArea.SafePockets => inventory with { Loadout = loadout with { SafePockets = new PlayerItemContainer(items) } },
            InventoryArea.Auxiliary => inventory with { Loadout = loadout with { Auxiliary = new PlayerItemContainer(items) } },
            InventoryArea.Augment => inventory with { Loadout = loadout with { Augment = items.SingleOrDefault() } },
            InventoryArea.Shield => inventory with { Loadout = loadout with { Shield = items.SingleOrDefault() } },
            InventoryArea.MainWeapon => inventory with { Loadout = loadout with { MainWeapon = items.SingleOrDefault() } },
            InventoryArea.SecondaryWeapon => inventory with { Loadout = loadout with { SecondaryWeapon = items.SingleOrDefault() } },
            InventoryArea.Wallet => inventory with { Wallet = items },
            InventoryArea.Outpost => WithDisplayed(inventory, items),
            _ => throw new ArgumentOutOfRangeException(nameof(area)),
        };
    }

    // An item that leaves the Outpost leaves its place too. One that comes gets its place from who puts it there.
    private static PlayerInventory WithDisplayed(PlayerInventory inventory, IReadOnlyList<OwnedItem> items)
    {
        if (inventory.Outpost is not { } outpost)
        {
            return items.Count == 0 ? inventory : throw new InvalidDataException("The player has no Outpost");
        }

        HashSet<string> gone = [.. outpost.Items.Select(item => item.InstanceId).Except(items.Select(item => item.InstanceId))];
        return inventory with { Outpost = outpost with { Items = items, Places = [.. outpost.Places.Where(place => !gone.Contains(place.InstanceId))] } };
    }

    private static IReadOnlyList<OwnedItem> Single(OwnedItem? item) => item is null ? [] : [item];
}
