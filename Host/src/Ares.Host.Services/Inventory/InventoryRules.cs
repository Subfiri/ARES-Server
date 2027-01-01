using System.Diagnostics.CodeAnalysis;
using Ares.Common.Game.Players;
using Ares.Host.Services.Plugins;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// The inventory after a batch's quantity operations, before its parent moves place anything. <paramref name="Created"/>
/// holds the split stacks that still need a parent move and <paramref name="Consumed"/> the items the batch removed.
/// </summary>
internal sealed record AppliedOperations(PlayerInventory Inventory, bool Changed, IReadOnlySet<string> Created, IReadOnlySet<string> Consumed);

/// <summary>
/// Validates menu inventory operation batches and applies their quantity operations (amount moves, purchases, sales,
/// recycling, upgrades and repairs) to an owned-item state, with the definitions, offers and stash upgrade prices of
/// <paramref name="catalog"/>. Parent moves are left to <see cref="ParentMoveLayout"/>. <paramref name="plugins"/> change the ranks of the Trials.
/// </summary>
internal sealed partial class InventoryRules(InventoryCatalog catalog, HostPlugins? plugins = null)
{
    /// <summary>
    /// The most operations one batch may hold. The customization screen sends every equip made while browsing in one
    /// batch when it closes, so a long session reaches hundreds.
    /// </summary>
    internal const int MaximumOperations = 4096;

    /// <summary>
    /// Checks a batch's shape before it touches any state: the request id, the operation count, every operation's
    /// required fields and payments, and that each bought offer exists. Returns false with the error code otherwise.
    /// </summary>
    internal bool TryValidate(InventoryOperationsRequest request, [NotNullWhen(true)] out IReadOnlyList<InventoryOperation>? operations,
        out string rejection)
    {
        rejection = "invalid_inventory_operations";
        if ((!string.IsNullOrEmpty(request.RequestId) && !ValidRequestId(request.RequestId))
            || request.Operations is not { Count: <= MaximumOperations } requested
            || requested.Any(operation => operation is not (SetItemParents { ItemInstanceId.Length: > 0, ParentInstanceIds: [] or [{ Length: > 0 }] }
                or MoveItemAmount { FromInstanceId.Length: > 0, ToInstanceId.Length: > 0, Amount: > 0 }
                or AcceptOffer { Times: > 0 }
                or ScrapItem { InstanceId.Length: > 0, Amount: null or > 0 }
                or RecycleItem { InstanceId.Length: > 0, Amount: null or > 0 }
                or UpgradeItem { ItemInstanceId.Length: > 0 }
                or RepairItem { ItemInstanceId.Length: > 0, Times: > 0 }))
            || requested.OfType<AcceptOffer>().Any(purchase => NamedStacks(purchase).Any(item => item is not { ItemInstanceId.Length: > 0, Amount: > 0 }))
            || requested.Select(operation => operation switch { UpgradeItem upgrade => upgrade.Payment, RepairItem repair => repair.Payment, _ => null })
                .Any(payment => payment?.Items?.Any(item => item is not { ItemInstanceId.Length: > 0, Amount: > 0 }) == true))
        {
            operations = null;
            return false;
        }

        if (requested.OfType<AcceptOffer>().Any(purchase => catalog.Offer(purchase.OfferId) is null))
        {
            rejection = "unknown_offer";
            operations = null;
            return false;
        }

        rejection = "";
        operations = requested;
        return true;
    }

    /// <summary>
    /// Applies a validated batch's amount moves, purchases, sales, recycling, upgrades and repairs in order, stamping changed items
    /// with <paramref name="etag"/> and <paramref name="updatedAt"/>; parent moves are skipped. <paramref name="before"/> is
    /// the client view of the inventory before the batch and <paramref name="now"/> the time in Unix seconds, which decides
    /// the stock of limited offers. Returns null with the error code when an operation is refused, and throws
    /// <see cref="InvalidDataException"/> or <see cref="OverflowException"/> when one is malformed.
    /// </summary>
    internal AppliedOperations? Apply(PlayerInventory inventory, IReadOnlyList<InventoryOperation> operations,
        IReadOnlyDictionary<string, InventoryItem> before, string etag, long updatedAt, long now, out string rejection)
    {
        // Amount moves and purchases only change quantities, create split stacks and add bought
        // stacks to the stash; the parent moves then decide the final layout, which also places
        // every newly split stack.
        HashSet<string> created = new(StringComparer.Ordinal);
        HashSet<string> consumed = new(StringComparer.Ordinal);
        bool changed = false;
        rejection = "";
        foreach (InventoryOperation operation in operations)
        {
            switch (operation)
            {
                case MoveItemAmount transfer:
                    inventory = MoveAmount(inventory, transfer, before, created, consumed, etag, updatedAt);
                    changed = true;
                    break;
                case AcceptOffer purchase:
                    if (Accept(inventory, purchase, before, consumed, etag, updatedAt, now, out rejection) is not { } bought)
                    {
                        return null;
                    }

                    inventory = bought;
                    changed = true;
                    break;
                case ScrapItem sale:
                    if (Sell(inventory, sale, created, consumed, etag, updatedAt, out rejection) is not { } sold)
                    {
                        return null;
                    }

                    inventory = sold;
                    changed = true;
                    break;
                case RecycleItem recycling:
                    if (Recycle(inventory, recycling, created, consumed, etag, updatedAt, out rejection) is not { } recycled)
                    {
                        return null;
                    }

                    inventory = recycled;
                    changed = true;
                    break;
                case UpgradeItem upgrade:
                    if (Upgrade(inventory, upgrade, before, consumed, etag, updatedAt, out rejection) is not { } upgraded)
                    {
                        return null;
                    }

                    inventory = upgraded;
                    changed = true;
                    break;
                case RepairItem repair:
                    if (Repair(inventory, repair, consumed, etag, updatedAt, out rejection) is not { } repaired)
                    {
                        return null;
                    }

                    inventory = repaired;
                    changed = true;
                    break;
            }
        }

        rejection = "";
        return new AppliedOperations(inventory, changed, created, consumed);
    }

    /// <summary>Whether <paramref name="id"/> is usable as a request id or a new split stack id.</summary>
    private static bool ValidRequestId(string? id) => id is { Length: > 0 and <= 128 }
        && !id.Any(character => char.IsControl(character) || char.IsWhiteSpace(character));

    /// <summary>
    /// Moves part of a stackable stack into an existing stack of the same item or into a new stack named
    /// by the target id. A source moved in full is removed. New stacks wait in the source's area for
    /// their parent move.
    /// </summary>
    private PlayerInventory MoveAmount(PlayerInventory inventory, MoveItemAmount transfer, IReadOnlyDictionary<string, InventoryItem> before,
        HashSet<string> created, HashSet<string> consumed, string etag, long updatedAt)
    {
        (InventoryArea area, OwnedItem source) = Find(inventory, transfer.FromInstanceId) ?? throw new InvalidDataException("Unknown amount source");
        ItemDescription definition = catalog.ByAsset[catalog.AssetId(source.Type)];
        if (!definition.Stackable || transfer.Amount <= 0 || transfer.Amount > source.Quantity || transfer.FromInstanceId == transfer.ToInstanceId)
        {
            throw new InvalidDataException("Invalid amount move");
        }

        bool emptied = transfer.Amount == source.Quantity;
        PlayerInventory result = Replace(inventory, area, source.InstanceId,
            emptied ? null : source with { Quantity = source.Quantity - transfer.Amount, ETag = etag, UpdatedAt = updatedAt });
        if (Find(result, transfer.ToInstanceId) is var (targetArea, target))
        {
            if (target.Type != source.Type || transfer.Amount > definition.MaxAmount - target.Quantity)
            {
                throw new InvalidDataException("Invalid amount move");
            }

            result = Replace(result, targetArea, target.InstanceId, target with { Quantity = target.Quantity + transfer.Amount, ETag = etag, UpdatedAt = updatedAt });
        }
        else
        {
            if (transfer.Amount > definition.MaxAmount || !ValidRequestId(transfer.ToInstanceId) || before.ContainsKey(transfer.ToInstanceId) || consumed.Contains(transfer.ToInstanceId))
            {
                throw new InvalidDataException("Invalid split stack id");
            }

            OwnedItem split = source with { InstanceId = transfer.ToInstanceId, Quantity = transfer.Amount, Slot = null, ETag = etag, UpdatedAt = updatedAt };
            result = InventoryAreas.WithItems(result, area, [.. InventoryAreas.Items(result, area), split]);
            created.Add(split.InstanceId);
        }

        if (!emptied)
        {
            return result;
        }

        created.Remove(source.InstanceId);
        consumed.Add(source.InstanceId);
        return result;
    }

    /// <summary>
    /// Buys an offer <see cref="AcceptOffer.Times"/> times at <paramref name="now"/> (Unix seconds). The offer must be on
    /// sale (<see cref="InventoryCatalog.OfferOnSale"/>), the player must own its required items, and a limited offer must
    /// have that much stock left in the current period, which the purchases are recorded against (<see cref="OfferStock"/>).
    /// A cost of item amounts comes from the named stacks, or else from the player's stacks of each cost item, stash first and
    /// smaller stacks first; a scrap value cost from the named stacks (<see cref="PayValue"/>). The item rewards go to the
    /// stash, filling stacks of the same item before starting new ones; cosmetic rewards and unlocks become owned; a station
    /// goes to the first free slot of the workshop, and a skin on the item the purchase names. Items a station makes count in
    /// the player statistics. Food for Scrappy joins his queue and gives nothing yet. Returns null with the reason when the offer is not on sale, locked or sold
    /// out, the player cannot pay, the stash or workshop has no room, or the player has the station or unlock already.
    /// </summary>
    private PlayerInventory? Accept(PlayerInventory inventory, AcceptOffer purchase, IReadOnlyDictionary<string, InventoryItem> before, HashSet<string> consumed,
        string etag, long updatedAt, long now, out string rejection)
    {
        rejection = "offer_not_available";
        if (catalog.OfferOnSale(purchase.OfferId, now) is not { } offer)
        {
            return null;
        }

        rejection = "offer_requirements_not_met";
        if (offer.RequiredItems.Any(required => Owned(inventory, required.ItemGameAssetId) < required.Amount))
        {
            return null;
        }

        rejection = "offer_limit_reached";
        if (OfferStock.Buy(inventory.OfferTransactions, offer, purchase.Times, now) is not { } transactions)
        {
            return null;
        }

        if (offer.OfferId == catalog.Outpost.MoveIn.OfferId)
        {
            return MoveIn(inventory, out rejection);
        }

        if (catalog.GivesPiece(offer))
        {
            return Furnish(inventory with { OfferTransactions = transactions }, offer, purchase, before, consumed, etag, updatedAt, out rejection);
        }

        if (PayCost(inventory, offer.Cost, purchase.Times, NamedStacks(purchase), consumed, etag, updatedAt, out bool modReturnStashFull) is not { } paid)
        {
            rejection = modReturnStashFull ? "stash_full" : "offer_cost_not_met";
            return null;
        }

        if (catalog.Scrappy.IsFood(offer.OfferId))
        {
            return Feed(paid, offer.OfferId, purchase.Times, now, out rejection);
        }

        if (catalog.SkinOf(offer) is { } skin)
        {
            return PutOnSkin(paid with { OfferTransactions = transactions }, skin, purchase.Times == 1 ? purchase.SlotInstanceId : null, before, etag, updatedAt, out rejection);
        }

        OfferRewardedItem[] owned = [.. offer.RewardPackage.RewardedItems.Where(reward => catalog.IsUnlock(reward.GameAssetId) || catalog.Workshop.IsStation(reward.GameAssetId))];
        foreach (OfferRewardedItem reward in owned)
        {
            if (GiveOnce(paid, reward, purchase.Times, out rejection) is not { } granted)
            {
                return null;
            }

            paid = granted;
        }

        rejection = "stash_full";
        OfferRewardedItem[] cosmetics = [.. offer.RewardPackage.RewardedItems.Where(reward => catalog.CosmeticReward(reward.GameAssetId) is not null)];
        OfferRewardedItem[] items = [.. offer.RewardPackage.RewardedItems.Except(cosmetics).Except(owned)];
        if (Give(paid, new OfferRewardPackage(items), purchase.Times, etag, updatedAt)
            is not { } given)
        {
            return null;
        }

        CosmeticRules rules = catalog.CosmeticRules;
        return given with
        {
            OfferTransactions = transactions,
            Stats = offer.OfferType == OfferTypes.Crafting ? WithCrafted(given.Stats, items, purchase.Times) : given.Stats,
            Cosmetics = cosmetics.Length == 0 ? given.Cosmetics
                : rules.Grant(given.Cosmetics ?? rules.Initial, cosmetics.Select(reward => catalog.CosmeticReward(reward.GameAssetId)!), out _),
        };
    }

    // The player statistics after crafting items that many times over. Research points are made at a station too, but are no items.
    private IReadOnlyList<PlayerStat> WithCrafted(IReadOnlyList<PlayerStat> stats, IEnumerable<OfferRewardedItem> items, long times) =>
        PlayerStatLists.Sum(stats, [.. items.Where(item => !catalog.IsCurrency(catalog.TechnicalName(item.GameAssetId)))
            .Select(item => new PlayerStat(PlayerStatEvents.CraftedItem, item.GameAssetId, checked(item.Amount * times)))]);

    // The stacks the player pays a purchase with; empty when the server chooses them.
    private static IReadOnlyList<ItemAmountToConsume> NamedStacks(AcceptOffer purchase) => [.. purchase.Payment ?? [], .. purchase.PaymentByAmounts ?? []];

    /// <summary>
    /// How many of item <paramref name="assetId"/> the player owns: its stacks in every area, and the unlock item, station
    /// level or Scrappy's level itself.
    /// </summary>
    private long Owned(PlayerInventory inventory, long assetId) =>
        Enum.GetValues<InventoryArea>().SelectMany(area => InventoryAreas.Items(inventory, area)).Where(item => catalog.AssetId(item.Type) == assetId)
            .Sum(item => item.Quantity) + (inventory.Unlocks.Contains(assetId) || inventory.ItemSkinUnlocks.Contains(assetId) || inventory.ItemSkins.Contains(assetId) ? 1 : 0)
        + (inventory.Workshop is { } workshop && workshop.Stations.Any(station => station.AssetId == assetId) ? 1 : 0)
        + (inventory.Scrappy?.Level == assetId ? 1 : 0);

    /// <summary>
    /// Takes <paramref name="cost"/> <paramref name="times"/> over: item amounts with <see cref="Pay(PlayerInventory, IReadOnlyList{ItemAssetAmount}, long, IReadOnlyList{ItemAmountToConsume}?, HashSet{string}, string, long, out bool)"/>, a scrap value with
    /// <see cref="PayValue"/>. The mods installed in a weapon paid with go to the stash. Returns null when the player cannot
    /// pay or the stash has no room for those mods.
    /// </summary>
    private PlayerInventory? PayCost(PlayerInventory inventory, OfferCost cost, long times, IReadOnlyList<ItemAmountToConsume>? chosen,
        HashSet<string> consumed, string etag, long updatedAt, out bool stashFull)
    {
        stashFull = false;
        return cost switch
        {
            ItemAmountsOfferCost amounts => Pay(inventory, amounts.ItemAmounts, times, chosen, consumed, etag, updatedAt, out stashFull),
            ItemScrapValueOfferCost scrap => PayValue(inventory, scrap, times, chosen, consumed, etag, updatedAt, out stashFull),
            _ => null,
        };
    }

    /// <summary>Takes <paramref name="coins"/> coins from the wallet. Returns null when <paramref name="coins"/> is negative or the player has fewer.</summary>
    internal PlayerInventory? PayCoins(PlayerInventory inventory, long coins, string etag, long updatedAt) =>
        coins < 0 ? null : coins == 0 ? inventory : Pay(inventory, [new ItemAssetAmount(catalog.CoinsAssetId, coins)], 1, null, [], etag, updatedAt, out _);

    /// <summary>
    /// Takes the stacks named by <paramref name="chosen"/> as a scrap value payment of <paramref name="cost"/>
    /// <paramref name="times"/> over. Each named stack must be a different owned stack outside the wallet, accepted by the
    /// cost (<see cref="InventoryCatalog.Accepts"/>), and the amount taken at most its quantity. Together they must be worth
    /// at least the value (<see cref="InventoryCatalog.ScrapValue"/>); the player keeps no change for value beyond it. Returns
    /// null when the payment does not fit.
    /// </summary>
    private PlayerInventory? PayValue(PlayerInventory inventory, ItemScrapValueOfferCost cost, long times, IReadOnlyList<ItemAmountToConsume>? chosen,
        HashSet<string> consumed, string etag, long updatedAt, out bool stashFull)
    {
        stashFull = false;
        Dictionary<string, (InventoryArea Area, OwnedItem Item)> owned = Enum.GetValues<InventoryArea>().Where(area => area != InventoryArea.Wallet)
            .SelectMany(area => InventoryAreas.Items(inventory, area).Select(item => (Area: area, Item: item)))
            .ToDictionary(entry => entry.Item.InstanceId, StringComparer.Ordinal);
        Dictionary<string, long> taken = new(StringComparer.Ordinal);
        long value = 0;
        foreach (ItemAmountToConsume payment in chosen ?? [])
        {
            if (!owned.TryGetValue(payment.ItemInstanceId, out (InventoryArea Area, OwnedItem Item) entry) || payment.Amount > entry.Item.Quantity
                || !taken.TryAdd(payment.ItemInstanceId, payment.Amount) || !catalog.Accepts(cost, catalog.AssetId(entry.Item.Type)))
            {
                return null;
            }

            value = checked(value + catalog.ScrapValue(catalog.AssetId(entry.Item.Type), entry.Item.Durability, payment.Amount));
        }

        return taken.Count > 0 && value >= checked(cost.Value * times) ? TakeStacks(inventory, owned, taken, consumed, etag, updatedAt, out stashFull) : null;
    }

    /// <summary>
    /// Takes <paramref name="price"/> <paramref name="times"/> over from the stacks named by <paramref name="chosen"/>, or,
    /// when none are named, from the player's stacks of each cost item, stash first and smaller stacks first. Returns
    /// null when the named stacks do not match the price or the player cannot pay.
    /// </summary>
    private PlayerInventory? Pay(PlayerInventory inventory, IReadOnlyList<ItemAssetAmount> price, long times,
        IReadOnlyList<ItemAmountToConsume>? chosen, HashSet<string> consumed, string etag, long updatedAt) =>
        Pay(inventory, price, times, chosen, consumed, etag, updatedAt, out _);

    private PlayerInventory? Pay(PlayerInventory inventory, IReadOnlyList<ItemAssetAmount> price, long times,
        IReadOnlyList<ItemAmountToConsume>? chosen, HashSet<string> consumed, string etag, long updatedAt, out bool stashFull)
    {
        stashFull = false;
        Dictionary<long, long> due = price.GroupBy(cost => cost.GameAssetId)
            .ToDictionary(group => group.Key, group => checked(group.Sum(cost => cost.Amount) * times));
        Dictionary<string, (InventoryArea Area, OwnedItem Item)> owned = Enum.GetValues<InventoryArea>()
            .SelectMany(area => InventoryAreas.Items(inventory, area).Select(item => (Area: area, Item: item)))
            .ToDictionary(entry => entry.Item.InstanceId, StringComparer.Ordinal);
        Dictionary<string, long> taken = new(StringComparer.Ordinal);
        if (chosen is [_, ..])
        {
            if (chosen.Any(item => !taken.TryAdd(item.ItemInstanceId, item.Amount)))
            {
                return null;
            }
        }
        else
        {
            foreach ((long asset, long amount) in due)
            {
                long remaining = amount;
                foreach ((_, OwnedItem stack) in owned.Values.Where(entry => catalog.AssetId(entry.Item.Type) == asset)
                             .OrderBy(entry => entry.Area).ThenBy(entry => entry.Item.Quantity).TakeWhile(_ => remaining > 0))
                {
                    long take = Math.Min(remaining, stack.Quantity);
                    taken[stack.InstanceId] = take;
                    remaining -= take;
                }
            }
        }

        if (taken.Any(pair => !owned.TryGetValue(pair.Key, out (InventoryArea Area, OwnedItem Item) entry) || pair.Value > entry.Item.Quantity
                || !due.ContainsKey(catalog.AssetId(entry.Item.Type)))
            || due.Any(pair => taken.Where(entry => catalog.AssetId(owned[entry.Key].Item.Type) == pair.Key).Sum(entry => entry.Value) != pair.Value))
        {
            return null;
        }

        return TakeStacks(inventory, owned, taken, consumed, etag, updatedAt, out stashFull);
    }

    // Removes the amount taken of each owned stack named in taken; a stack taken in full is consumed and its installed mods
    // go to the stash. Returns null when the stash has no room for them.
    private PlayerInventory? TakeStacks(PlayerInventory inventory, Dictionary<string, (InventoryArea Area, OwnedItem Item)> owned,
        Dictionary<string, long> taken, HashSet<string> consumed, string etag, long updatedAt, out bool stashFull)
    {
        List<OwnedItem> mods = [];
        foreach ((string instanceId, long amount) in taken)
        {
            (InventoryArea area, OwnedItem stack) = owned[instanceId];
            bool emptied = amount == stack.Quantity;
            inventory = Replace(inventory, area, instanceId, emptied ? null : stack with { Quantity = stack.Quantity - amount, ETag = etag, UpdatedAt = updatedAt });
            if (!emptied)
            {
                continue;
            }

            consumed.Add(instanceId);
            mods.AddRange(stack.Mods ?? []);
        }

        PlayerInventory? stored = StoreMods(inventory, mods, etag, updatedAt);
        stashFull = stored is null;
        return stored;
    }

    /// <summary>
    /// Adds a reward package <paramref name="times"/> over to the stash, filling stacks of the same item before
    /// starting new ones; currencies join the wallet. Returns null when the stash or the wallet's stack has no room.
    /// </summary>
    private PlayerInventory? Give(PlayerInventory inventory, OfferRewardPackage package, long times, string etag, long updatedAt)
    {
        if (times <= 0)
        {
            return null;
        }

        foreach (IGrouping<long, OfferRewardedItem> reward in package.RewardedItems.GroupBy(item => item.GameAssetId))
        {
            string type = catalog.TechnicalName(reward.Key);
            ItemDescription definition = catalog.ByAsset[reward.Key];
            long stackLimit = definition.Stackable ? definition.MaxAmount : 1;
            long remaining = checked(reward.Sum(item => item.Amount) * times);
            if (catalog.IsCurrency(type))
            {
                if (GiveCurrency(inventory, reward.Key, remaining, etag, updatedAt) is not { } credited)
                {
                    return null;
                }

                inventory = credited;
                continue;
            }

            List<OwnedItem> stash = [.. inventory.Stash.Items];
            for (int index = 0; index < stash.Count && remaining > 0; index++)
            {
                OwnedItem stack = stash[index];
                if (stack.Type != type || stack.Quantity >= stackLimit)
                {
                    continue;
                }

                long added = Math.Min(remaining, stackLimit - stack.Quantity);
                stash[index] = stack with { Quantity = stack.Quantity + added, ETag = etag, UpdatedAt = updatedAt };
                remaining -= added;
            }

            while (remaining > 0)
            {
                if (stash.Count >= catalog.StashCapacity(inventory.Stash))
                {
                    return null;
                }

                long added = Math.Min(remaining, stackLimit);
                stash.Add(new OwnedItem(Guid.NewGuid().ToString("D"), type, added, OwnedItem.FullDurability, OwnedItem.FullDurability, etag, updatedAt));
                remaining -= added;
            }

            inventory = inventory with { Stash = inventory.Stash with { Items = stash } };
        }

        return inventory;
    }

    /// <summary>
    /// Sells the whole item, or <see cref="ScrapItem.Amount"/> of its stack, for its scrap package scaled by the item's
    /// durability (<see cref="ItemRewardPackages.SaleUnitPrice"/>). The mods installed in a sold weapon go to the stash. The
    /// coins join the wallet's stack of each currency, which a sale may not fill beyond its maximum. A stack split off earlier
    /// in the batch and sold whole needs no parent move. Returns null with the reason when the item cannot be sold or the stash
    /// has no room for its mods.
    /// </summary>
    private PlayerInventory? Sell(PlayerInventory inventory, ScrapItem sale, HashSet<string> created, HashSet<string> consumed, string etag,
        long updatedAt, out string rejection)
    {
        rejection = "item_not_sellable";
        if (Find(inventory, sale.InstanceId) is not var (area, item) || area == InventoryArea.Wallet
            || catalog.ByAsset[catalog.AssetId(item.Type)].Scrap is not { } scrap)
        {
            return null;
        }

        long amount = sale.Amount ?? item.Quantity;
        if (amount <= 0 || amount > item.Quantity)
        {
            rejection = "invalid_scrap_amount";
            return null;
        }

        rejection = "stash_full";
        if (Take(inventory, area, item, amount, created, consumed, etag, updatedAt) is not { } taken)
        {
            return null;
        }

        inventory = taken;
        foreach (IGrouping<long, OfferRewardedItem> reward in scrap.RewardPackage.RewardedItems.GroupBy(rewarded => rewarded.GameAssetId))
        {
            string currency = catalog.TechnicalName(reward.Key);
            long coins = checked(reward.Sum(rewarded => ItemRewardPackages.SaleUnitPrice(rewarded.Amount, item.Durability)) * amount);
            if (!catalog.IsCurrency(currency))
            {
                throw new InvalidDataException("Unsupported scrap reward");
            }

            if (coins == 0)
            {
                continue;
            }

            if (GiveCurrency(inventory, reward.Key, coins, etag, updatedAt) is not { } credited)
            {
                rejection = "currency_full";
                return null;
            }

            inventory = credited;
        }

        return inventory;
    }

    /// <summary>Adds an amount of a currency to its wallet stack. Returns null when the amount is negative or the stack would exceed its maximum.</summary>
    private PlayerInventory? GiveCurrency(PlayerInventory inventory, long assetId, long amount, string etag, long updatedAt)
    {
        if (amount < 0)
        {
            return null;
        }

        if (amount == 0)
        {
            return inventory;
        }

        string currency = catalog.TechnicalName(assetId);
        OwnedItem? stack = inventory.Wallet.SingleOrDefault(owned => owned.Type == currency);
        long current = stack?.Quantity ?? 0;
        long max = catalog.ByAsset[assetId].MaxAmount;
        if (current >= max || amount > max - current)
        {
            return null;
        }

        OwnedItem credited = stack is null
            ? new OwnedItem(Guid.NewGuid().ToString("D"), currency, amount, OwnedItem.FullDurability, OwnedItem.FullDurability, etag, updatedAt)
            : stack with { Quantity = current + amount, ETag = etag, UpdatedAt = updatedAt };
        return inventory with { Wallet = [.. inventory.Wallet.Where(owned => owned.Type != currency), credited] };
    }

    /// <summary>
    /// Recycles the whole item, or <see cref="RecycleItem.Amount"/> of its stack, into its recycle package times the
    /// amount. The mods installed in a recycled weapon go to the stash, then the recycled items like offer rewards
    /// (<see cref="Give"/>). A stack split off earlier in the batch and recycled whole needs no parent move. Returns null
    /// with the reason when the item cannot be recycled or the stash has no room.
    /// </summary>
    private PlayerInventory? Recycle(PlayerInventory inventory, RecycleItem recycling, HashSet<string> created, HashSet<string> consumed,
        string etag, long updatedAt, out string rejection)
    {
        if (inventory.Outpost?.Piece(recycling.InstanceId) is { } piece)
        {
            return TakeApart(inventory, piece, etag, updatedAt, out rejection);
        }

        rejection = "item_not_recyclable";
        if (Find(inventory, recycling.InstanceId) is not var (area, item) || area == InventoryArea.Wallet)
        {
            return null;
        }

        long itemAssetId = catalog.AssetId(item.Type);
        if (catalog.ByAsset[itemAssetId].Recycle is not { } package)
        {
            // Learn weapon/item skin recipe blueprint (DA_Item_Recipe_ItemSkin_* -> ItemSkin + Unlock.ItemSkin).
            Ares.Structs.Game.Cosmetics.ItemSkinItem? skinForRecipe = catalog.ItemSkins.Skins.FirstOrDefault(s => s.RecipeAssetId == itemAssetId);
            if (skinForRecipe is null)
            {
                return null;
            }

            PlayerInventory? consumedRecipe = Take(inventory, area, item, 1, created, consumed, etag, updatedAt);
            if (consumedRecipe is null)
            {
                rejection = "stash_full";
                return null;
            }

            IReadOnlyList<long> nextSkins = consumedRecipe.ItemSkins.Contains(skinForRecipe.AssetId)
                ? consumedRecipe.ItemSkins
                : [.. consumedRecipe.ItemSkins, skinForRecipe.AssetId];
            IReadOnlyList<long> nextUnlocks = skinForRecipe.UnlockAssetId is { } unlockId && !consumedRecipe.ItemSkinUnlocks.Contains(unlockId)
                ? [.. consumedRecipe.ItemSkinUnlocks, unlockId]
                : consumedRecipe.ItemSkinUnlocks;
            return consumedRecipe with { ItemSkins = nextSkins, ItemSkinUnlocks = nextUnlocks };
        }

        long amount = recycling.Amount ?? item.Quantity;
        if (amount > item.Quantity)
        {
            rejection = "invalid_recycle_amount";
            return null;
        }

        rejection = "stash_full";
        return Take(inventory, area, item, amount, created, consumed, etag, updatedAt) is { } taken ? Give(taken, package, amount, etag, updatedAt) : null;
    }

    /// <summary>
    /// Removes <paramref name="amount"/> of an owned stack, or the whole item when that is all of it; a removed item no
    /// longer needs the parent move a split would, and its installed mods go to the stash. Returns null when the stash has
    /// no room for them.
    /// </summary>
    private PlayerInventory? Take(PlayerInventory inventory, InventoryArea area, OwnedItem item, long amount, HashSet<string> created,
        HashSet<string> consumed, string etag, long updatedAt)
    {
        bool emptied = amount == item.Quantity;
        inventory = Replace(inventory, area, item.InstanceId, emptied ? null : item with { Quantity = item.Quantity - amount, ETag = etag, UpdatedAt = updatedAt });
        if (!emptied)
        {
            return inventory;
        }

        created.Remove(item.InstanceId);
        consumed.Add(item.InstanceId);
        return StoreMods(inventory, item.Mods ?? [], etag, updatedAt);
    }

    /// <summary>
    /// Puts the mods of removed weapons in the stash, one slot each, with their identity and condition. Returns null when
    /// the stash has no room for all of them.
    /// </summary>
    private PlayerInventory? StoreMods(PlayerInventory inventory, IReadOnlyList<OwnedItem> mods, string etag, long updatedAt)
    {
        if (mods.Count == 0)
        {
            return inventory;
        }

        IReadOnlyList<OwnedItem> stash = inventory.Stash.Items;
        return stash.Count + mods.Count > catalog.StashCapacity(inventory.Stash) ? null
            : inventory with
            {
                Stash = inventory.Stash with { Items = [.. stash, .. mods.Select(mod => mod with { Slot = null, ETag = etag, UpdatedAt = updatedAt })] },
            };
    }

    // Finds an owned item, including a mod installed in a weapon: the mod's area is its weapon's.
    private static (InventoryArea Area, OwnedItem Item)? Find(PlayerInventory inventory, string instanceId)
    {
        foreach (InventoryArea area in Enum.GetValues<InventoryArea>())
        {
            foreach (OwnedItem item in InventoryAreas.Items(inventory, area))
            {
                if (item.InstanceId == instanceId)
                {
                    return (area, item);
                }

                if (item.Mods?.FirstOrDefault(mod => mod.InstanceId == instanceId) is { } installed)
                {
                    return (area, installed);
                }
            }
        }

        return null;
    }

    private static PlayerInventory Replace(PlayerInventory inventory, InventoryArea area, string instanceId, OwnedItem? replacement)
    {
        IReadOnlyList<OwnedItem> items = InventoryAreas.Items(inventory, area);
        if (items.Any(item => item.InstanceId == instanceId))
        {
            return InventoryAreas.WithItems(inventory, area,
                [.. items.Select(item => item.InstanceId == instanceId ? replacement : item).OfType<OwnedItem>()]);
        }

        // An installed mod: replace it inside its weapon, or take it out when the replacement is null.
        return InventoryAreas.WithItems(inventory, area,
            [.. items.Select(item => item.Mods is { } mods && mods.Any(mod => mod.InstanceId == instanceId)
                ? item.WithMods(mods.Select(mod => mod.InstanceId == instanceId ? replacement : mod).OfType<OwnedItem>()) : item)]);
    }
}
