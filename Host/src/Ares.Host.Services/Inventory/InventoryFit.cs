using System.Globalization;

namespace Ares.Host.Services.Inventory;

/// <summary>A saved inventory that fits the content, and what had to change for it.</summary>
/// <param name="Inventory">The inventory; the saved one when it fits as it is.</param>
/// <param name="Moved">How many items went to the stash because their place is gone or no longer takes them.</param>
/// <param name="Split">The items of which a stack was over the limit, by technical name.</param>
/// <param name="SetAside">What was set aside now.</param>
internal sealed record FittedInventory(PlayerInventory Inventory, int Moved, IReadOnlyList<string> Split, PlayerSetAside SetAside);

/// <summary>
/// Makes a saved inventory fit the content and the game data, which may have changed since. An item whose place is gone or no longer takes it goes
/// to the stash, even a full one, a stack over the limit becomes several, a stash size that is none becomes the largest, and what is not known is
/// set aside (<see cref="PlayerSetAside"/>). Nothing is lost. The same save always gives the same result, so it need not be stored at once.
/// What no change of the content explains, such as two items with one id, stays as it is and is refused later (<see cref="InventoryProjection"/>).
/// </summary>
internal sealed partial class InventoryFit
{
    private readonly InventoryCatalog _catalog;
    private readonly long _userId;
    private readonly List<OwnedItem> _moved = [];
    private readonly List<OwnedItem> _surplus = [];
    private readonly List<OwnedItem> _unknown = [];

    private InventoryFit(InventoryCatalog catalog, long userId) => (_catalog, _userId) = (catalog, userId);

    /// <summary>The inventory of player <paramref name="userId"/> as it fits <paramref name="catalog"/>.</summary>
    internal static FittedInventory Of(InventoryCatalog catalog, long userId, PlayerInventory saved) => new InventoryFit(catalog, userId).Fit(saved);

    /// <summary>
    /// The fitting inventory with what was set aside and is known by now, and how much that is; the same inventory when there is nothing to give
    /// back. Items come back to the stash while it has room.
    /// </summary>
    internal static (PlayerInventory Inventory, int Returned) GiveBack(InventoryCatalog catalog, long userId, PlayerInventory inventory) =>
        inventory.SetAside is { } aside ? new InventoryFit(catalog, userId).WithReturned(inventory, aside) : (inventory, 0);

    private (PlayerInventory Inventory, int Returned) WithReturned(PlayerInventory inventory, PlayerSetAside aside)
    {
        HashSet<string> ids = [.. Ids(Areas(inventory))];
        int room = _catalog.StashCapacity(inventory.Stash) - inventory.Stash.Items.Count;
        List<OwnedItem> items = [];
        foreach (OwnedItem item in aside.Items.Where(item => _catalog.Knows(item.Type)))
        {
            // A mod the weapon no longer takes comes off and needs a slot of its own.
            int slots = _catalog.IsCurrency(item.Type) ? 0 : 1 + (item.Mods?.Count(mod => _catalog.Knows(mod.Type) && !_catalog.TakesMod(item, mod)) ?? 0);
            bool fits = slots == 0
                ? inventory.Wallet.All(stack => stack.Type != item.Type || stack.Quantity < _catalog.StackLimit(item.Type))
                : slots <= room && _catalog.StashAccepts(item.Type) && !Ids([item]).Any(ids.Contains);
            if (!fits)
            {
                continue;
            }

            room -= slots;
            items.Add(item);
            ids.UnionWith(Ids([item]));
        }

        long[] unlocks = [.. aside.Unlocks.Where(_catalog.IsUnlock)];
        PlayerStation[] stations = inventory.Workshop is { } workshop ? [.. aside.Stations.Where(station => IsBetter(workshop, station))] : [];
        PlayerOfferTransaction[] offers = [.. aside.OfferTransactions.Where(transaction => _catalog.IsLimited(transaction.OfferId)
            && inventory.OfferTransactions.All(other => other.OfferId != transaction.OfferId))];
        (PlayerScrappy? scrappy, PlayerSetAside ofScrappy) = WithReturned(inventory.Scrappy, aside);
        int returned = items.Count + unlocks.Length + stations.Length + offers.Length + ofScrappy.Count;
        if (returned == 0 && scrappy == inventory.Scrappy)
        {
            return (inventory, 0);
        }

        PlayerSetAside rest = new()
        {
            Items = [.. aside.Items.Where(item => !items.Any(back => ReferenceEquals(back, item)))],
            Unlocks = [.. aside.Unlocks.Except(unlocks)],
            Stations = [.. aside.Stations.Except(stations)],
            OfferTransactions = [.. aside.OfferTransactions.Except(offers)],
            ScrappyLevels = [.. aside.ScrappyLevels.Except(ofScrappy.ScrappyLevels)],
            ScrappyFinds = [.. aside.ScrappyFinds.Except(ofScrappy.ScrappyFinds)],
            ScrappyFood = [.. aside.ScrappyFood.Except(ofScrappy.ScrappyFood)],
        };
        // A weapon can be known again before its mods are.
        OwnedItem[] fitting = [.. items.Select(item => WithFittingMods(InventoryArea.Stash, item))];
        _moved.AddRange(fitting);
        PlayerInventory given = Fit(inventory with
        {
            Unlocks = [.. inventory.Unlocks.Union(unlocks)],
            Workshop = stations.Aggregate(inventory.Workshop, (built, station) => new PlayerWorkshop([.. built!.Stations, InFreeSlot(built, station)])),
            OfferTransactions = [.. inventory.OfferTransactions, .. offers],
            Scrappy = scrappy,
            SetAside = rest.Count == 0 ? null : rest,
        }).Inventory;
        return (given, returned);
    }

    private FittedInventory Fit(PlayerInventory saved)
    {
        PlayerInventory fitted = _catalog.WithKnownContainers(saved);

        // The augment comes before the containers whose slots follow from it.
        foreach (InventoryArea area in Enum.GetValues<InventoryArea>())
        {
            PlayerInventory current = fitted;
            IReadOnlyList<OwnedItem> items = InventoryAreas.Items(current, area);
            OwnedItem[] staying = [.. items.Select(item => Staying(current, area, item)).OfType<OwnedItem>()];
            if (!staying.SequenceEqual(items, ReferenceEqualityComparer.Instance))
            {
                fitted = InventoryAreas.WithItems(fitted, area, staying);
            }
        }

        int moved = 0;
        foreach (OwnedItem item in _moved.Select(WithinLimit).ToArray())
        {
            if (_catalog.IsCurrency(item.Type))
            {
                fitted = fitted with { Wallet = WithCurrency(fitted.Wallet, item) };
                moved++;
            }
            else if (_catalog.StashAccepts(item.Type))
            {
                fitted = InventoryAreas.WithItems(fitted, InventoryArea.Stash, [.. fitted.Stash.Items, item with { Slot = null }]);
                moved++;
            }
            else
            {
                _unknown.Add(item with { Slot = null });
            }
        }

        fitted = WithSurplus(fitted);
        PlayerSetAside unknown = Unknown(fitted.Scrappy) with
        {
            Items = [.. _unknown],
            Unlocks = [.. fitted.Unlocks.Where(asset => !_catalog.IsUnlock(asset))],
            Stations = [.. fitted.Workshop?.Stations.Where(station => !IsKept(fitted.Workshop, station)) ?? []],
            OfferTransactions = [.. fitted.OfferTransactions.Where(transaction => !_catalog.IsLimited(transaction.OfferId))],
        };
        return new FittedInventory(unknown.Count == 0 ? fitted : Without(fitted, unknown), moved, [.. _surplus.Select(item => item.Type).Distinct()], unknown);
    }

    // The inventory with what the content does not know set aside. Its items are out already.
    private PlayerInventory Without(PlayerInventory inventory, PlayerSetAside unknown) => inventory with
    {
        Unlocks = [.. inventory.Unlocks.Where(asset => !unknown.Unlocks.Contains(asset))],
        Workshop = inventory.Workshop is { } workshop ? new PlayerWorkshop([.. workshop.Stations.Where(station => !unknown.Stations.Contains(station))]) : null,
        OfferTransactions = [.. inventory.OfferTransactions.Where(transaction => !unknown.OfferTransactions.Contains(transaction))],
        Scrappy = inventory.Scrappy is { } scrappy ? Known(scrappy) : null,
        SetAside = (inventory.SetAside ?? new PlayerSetAside()).With(unknown),
    };

    // What of an item stays where it is; null when it has to go.
    private OwnedItem? Staying(PlayerInventory inventory, InventoryArea area, OwnedItem? item)
    {
        if (item is null)
        {
            throw new InvalidDataException($"An item of {area} is missing");
        }

        if (!_catalog.Knows(item.Type))
        {
            _unknown.Add(item with { Slot = null });
            return null;
        }

        OwnedItem fitting = WithFittingMods(area, item);
        if (_catalog.Takes(inventory, area, fitting))
        {
            return WithinLimit(fitting);
        }

        _moved.Add(fitting);
        return null;
    }

    private OwnedItem WithFittingMods(InventoryArea area, OwnedItem item)
    {
        if (item.Mods is not { } mods)
        {
            return item;
        }

        if (mods.Contains(null!))
        {
            throw new InvalidDataException($"A mod of {item.Type} in {area} is missing");
        }

        ILookup<bool, OwnedItem> known = mods.ToLookup(mod => _catalog.Knows(mod.Type));
        ILookup<bool, OwnedItem> fitting = known[true].ToLookup(mod => _catalog.TakesMod(item, mod));
        _unknown.AddRange(known[false].Select(mod => mod with { Slot = null }));
        _moved.AddRange(fitting[false]);
        return fitting[true].Count() == mods.Count ? item : item.WithMods(fitting[true]);
    }

    private OwnedItem WithinLimit(OwnedItem item)
    {
        long limit = _catalog.StackLimit(item.Type);
        if (item.Quantity <= limit)
        {
            return item;
        }

        _surplus.Add(item with { Quantity = item.Quantity - limit, Slot = null, Mods = null, Skin = null });
        return item with { Quantity = limit };
    }

    // Adds a currency to its stack, as far as that goes.
    private IReadOnlyList<OwnedItem> WithCurrency(IReadOnlyList<OwnedItem> wallet, OwnedItem item)
    {
        if (wallet.FirstOrDefault(stack => stack.Type == item.Type) is not { } owned)
        {
            return [.. wallet, item with { Slot = null }];
        }

        long added = Math.Min(item.Quantity, _catalog.StackLimit(item.Type) - owned.Quantity);
        if (added < item.Quantity)
        {
            _surplus.Add(item with { Quantity = item.Quantity - added, Slot = null });
        }

        return [.. wallet.Select(stack => stack == owned ? stack with { Quantity = stack.Quantity + added } : stack)];
    }

    // Puts what was over the limit into the stash as stacks of its own, as far as there is room. The rest is set aside in one piece.
    private PlayerInventory WithSurplus(PlayerInventory inventory)
    {
        if (_surplus.Count == 0)
        {
            return inventory;
        }

        HashSet<string> ids = [.. Ids([.. Areas(inventory), .. inventory.SetAside?.Items ?? [], .. _unknown])];
        List<OwnedItem> stash = [.. inventory.Stash.Items];
        int slots = _catalog.StashCapacity(inventory.Stash);
        foreach (OwnedItem surplus in _surplus)
        {
            long left = surplus.Quantity;
            while (left > 0 && stash.Count < slots && _catalog.StashAccepts(surplus.Type))
            {
                long quantity = Math.Min(left, _catalog.StackLimit(surplus.Type));
                stash.Add(surplus with { InstanceId = NewId(ids, surplus), Quantity = quantity });
                left -= quantity;
            }

            if (left > 0)
            {
                _unknown.Add(surplus with { InstanceId = NewId(ids, surplus), Quantity = left });
            }
        }

        return stash.Count == inventory.Stash.Items.Count ? inventory : InventoryAreas.WithItems(inventory, InventoryArea.Stash, stash);
    }

    private static IEnumerable<OwnedItem> Areas(PlayerInventory inventory) => Enum.GetValues<InventoryArea>().SelectMany(area => InventoryAreas.Items(inventory, area));

    // Every id of items with their mods and skins: no two may be the same.
    private static IEnumerable<string> Ids(IEnumerable<OwnedItem> items) => items.SelectMany(item => (IEnumerable<OwnedItem>)[item, .. item.Mods ?? []])
        .SelectMany(item => (IEnumerable<string>)(item.Skin is { } skin ? [item.InstanceId, skin.InstanceId] : [item.InstanceId]));

    // An id nothing has, the same one each time the save is opened.
    private string NewId(HashSet<string> ids, OwnedItem item)
    {
        int number = 0;
        string id;
        do
        {
            id = InventoryProjection.StructuralId(_userId, $"stacks/{item.InstanceId}/{number.ToString(CultureInfo.InvariantCulture)}");
            number++;
        }
        while (!ids.Add(id));
        return id;
    }

    // Whether a station stays in the workshop: a known one, and only the highest level where two are levels of the same station by now.
    private bool IsKept(PlayerWorkshop workshop, PlayerStation station) => _catalog.Workshop.IsStation(station.AssetId)
        && !SameStation(workshop, station).Any(other => other.AssetId != station.AssetId && LevelsLeft(other) < LevelsLeft(station));

    // Whether a station is known and higher than what the workshop has of it.
    private bool IsBetter(PlayerWorkshop workshop, PlayerStation station) => _catalog.Workshop.IsStation(station.AssetId)
        && SameStation(workshop, station).All(owned => LevelsLeft(station) < LevelsLeft(owned));

    private IEnumerable<PlayerStation> SameStation(PlayerWorkshop workshop, PlayerStation station) => workshop.Stations
        .Where(other => _catalog.Workshop.IsStation(other.AssetId) && _catalog.Workshop.FirstLevel(other.AssetId) == _catalog.Workshop.FirstLevel(station.AssetId));

    private int LevelsLeft(PlayerStation station)
    {
        int levels = 0;
        long asset = station.AssetId;
        while (_catalog.Workshop.Definitions.First(level => level.GameAssetId == asset).Upgrade is { NextItemGameAssetId: not 0 and var next })
        {
            asset = next;
            levels++;
        }

        return levels;
    }

    private static PlayerStation InFreeSlot(PlayerWorkshop workshop, PlayerStation station)
    {
        HashSet<int> used = [.. workshop.Stations.Select(owned => owned.Slot)];
        return used.Contains(station.Slot) ? station with { Slot = Enumerable.Range(0, used.Count + 1).First(slot => !used.Contains(slot)) } : station;
    }
}
