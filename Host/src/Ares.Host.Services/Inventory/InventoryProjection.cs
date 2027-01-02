using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Skills;
using Ares.Host.Services.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>Builds the game's inventory graph from owned items, the stash container tier and shared loadout definitions.</summary>
internal sealed class InventoryProjection
{
    /// <summary>Version of every unlock item, which never changes once owned.</summary>
    private const string UnlockETag = "ares-unlock";

    private readonly Dictionary<string, InventoryPosition> _positions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<long>> _allowed = new(StringComparer.Ordinal);
    private readonly InventoryCatalog _catalog;

    private InventoryProjection(InventoryCatalog catalog, long userId, PlayerInventory inventory, bool allowOverflow = false, int storedStashItems = 0)
    {
        _catalog = catalog;
        Inventory = Validate(catalog, inventory, allowOverflow, storedStashItems);
        OwnedItem[] stashItems = inventory.Stash.Items.Count <= 1
            ? [.. inventory.Stash.Items]
            : [.. inventory.Stash.Items.OrderBy(item => item.Type, StringComparer.Ordinal).ThenBy(item => item.InstanceId, StringComparer.Ordinal)];
        List<InventoryItem> items = [];
        if (inventory.Stash.ContainerAssetId != 0)
        {
            BuildNode(catalog.StashSlotAssetId, "stash", new InventoryPosition(InventoryArea.Stash, 0));
        }

        // The Bonus stash's slots hold the stash items past the stash container's slots.
        if (inventory.Stash.BonusContainerAssetId != 0)
        {
            BuildNode(catalog.BonusStashSlotAssetId, "bonus-stash", new InventoryPosition(InventoryArea.Stash, catalog.MainStashCapacity(inventory.Stash)));
        }

        // And the Expedition stash's the ones past those.
        if (inventory.Stash.ExpeditionContainerAssetId != 0)
        {
            BuildNode(catalog.ExpeditionStashSlotAssetId, "expedition-stash", new InventoryPosition(InventoryArea.Stash, catalog.BoughtStashCapacity(inventory.Stash)));
        }

        // An item past the slots is in none, which the menu shows with the stash and a warning until the player makes room.
        foreach (OwnedItem overflowing in stashItems.Skip(catalog.StashCapacity(inventory.Stash)))
        {
            AddOwned(overflowing);
        }

        // The stock menu looks up the next frame and migrates items locally before committing
        // operations. The tree keeps every supported frame present, with independent permanent slot IDs.
        long selectedFrame = catalog.FrameAssetId(inventory.Loadout);
        LoadoutContents contents = new(InventoryAreas.Items(inventory, InventoryArea.Augment).SingleOrDefault() is { } augment ? Item(catalog, augment) : null,
            ((StructuralItemSlots)catalog.ByAsset[catalog.Items.StandardFrameAssetId].SlotConfig!).SlotAssetIds
                .Concat(catalog.Items.ExtraBranches(selectedFrame))
                .ToDictionary(branch => branch, branch => catalog.Branch(branch) is { } location ? Contents(location.Area) : []))
        {
            Mods = WeaponMods(),
            Skins = Enum.GetValues<InventoryArea>().SelectMany(area => InventoryAreas.Items(inventory, area)).Select(item => (item.InstanceId, Skin: WornSkin(catalog, item)))
                .Where(worn => worn.Skin is not null).ToDictionary(worn => worn.InstanceId, worn => worn.Skin!, StringComparer.Ordinal),
        };
        LoadoutTree tree = LoadoutTree.Build(catalog.Items, contents, Structure);
        items.AddRange(tree.Items);
        foreach ((string id, LoadoutSlot slot) in tree.Slots)
        {
            // Slots without a position stay empty: the default melee structure.
            InventoryPosition? position = slot.Branch == catalog.Items.AugmentSlotAssetId ? new InventoryPosition(InventoryArea.Augment, slot.Index)
                : catalog.Branch(slot.Branch) is { } location ? location with { Index = location.Index + slot.Index, FrameAssetId = slot.FrameAssetId }
                : null;
            if (position is null)
            {
                continue;
            }

            _positions.Add(id, position);
            _allowed.Add(id, slot.AllowedAssetIds);
        }

        // The mod slots of every owned weapon accept the mods their definition allows.
        foreach (InventoryArea area in Enum.GetValues<InventoryArea>())
        {
            foreach (OwnedItem weapon in InventoryAreas.Items(inventory, area))
            {
                RegisterModSlots(weapon, area);
            }
        }

        items.AddRange(inventory.Wallet.Select(owned => Item(catalog, owned)));
        // Unlock items sit at the top level, like the official inventory's, under an id derived from the player and the item.
        items.AddRange(inventory.Unlocks.Concat(inventory.ItemSkinUnlocks).Distinct().Select(asset => new InventoryItem(UnlockInstanceId(userId, asset), asset, 1, [], OwnedItem.FullDurability,
            OwnedItem.FullDurability, "", UnlockETag, 0)));
        // The experience item, whose amount the client compares with its level state to notice new experience. An inventory
        // holds no item with amount 0; without the item the client keeps its level state, which starts at 0 too.
        if (inventory.Experience > 0)
        {
            items.Add(new InventoryItem(StructuralId(userId, "experience"), catalog.Levels.ExperienceItemAssetId, inventory.Experience, [], OwnedItem.FullDurability,
                OwnedItem.FullDurability, "", "ares-experience-" + inventory.Experience.ToString(CultureInfo.InvariantCulture), 0));
        }

        // The raids played, which the client reads for every party member.
        if (inventory.KnownRaidsPlayed is > 0 and var raids)
        {
            items.Add(new InventoryItem(StructuralId(userId, "raids-played"), SyncedLevelTrackingItems.RoundsPlayed, raids, [], OwnedItem.FullDurability,
                OwnedItem.FullDurability, "", "ares-raids-played-" + raids.ToString(CultureInfo.InvariantCulture), 0));
        }

        // The raids extracted from, an item of the official inventory too.
        if (inventory.KnownRaidsExtracted is > 0 and var extracted)
        {
            items.Add(new InventoryItem(StructuralId(userId, "raids-extracted"), SyncedLevelTrackingItems.RoundsExtracted, extracted, [], OwnedItem.FullDurability,
                OwnedItem.FullDurability, "", "ares-raids-extracted-" + extracted.ToString(CultureInfo.InvariantCulture), 0));
        }

        // The reward of the player level that opens the Trials, without which the client keeps them shut.
        if (catalog.OpensTrials(inventory))
        {
            long trials = catalog.Trials.UnlockItem.GameAssetId;
            items.Add(new InventoryItem(UnlockInstanceId(userId, trials), trials, 1, [], OwnedItem.FullDurability, OwnedItem.FullDurability, "", UnlockETag, 0));
        }

        // The same for the Expeditions.
        if (catalog.OpensExpeditions(inventory))
        {
            long expeditions = catalog.Expeditions.UnlockItem.GameAssetId;
            items.Add(new InventoryItem(UnlockInstanceId(userId, expeditions), expeditions, 1, [], OwnedItem.FullDurability, OwnedItem.FullDurability, "", UnlockETag, 0));
        }

        items.AddRange(catalog.Skills.Items(userId, catalog.SkillPointsEarned(inventory), inventory.Skills));
        Cosmetics = new CosmeticBranches(catalog.CosmeticRules, inventory.Cosmetics, Structure);
        items.AddRange(Cosmetics.Items);
        ItemSkins = new ItemSkinBranches(catalog.ItemSkins, inventory.ItemSkins, inventory.EquippedItemSkins, Structure);
        items.AddRange(ItemSkins.Items);
        Emotes = new EmoteBranches(catalog.EmoteRules, inventory, emote => UnlockInstanceId(userId, emote), Structure);
        items.AddRange(Emotes.Items);
        Workshop = new WorkshopBranch(catalog.Workshop, userId, inventory.Workshop, inventory.Outpost is not null, Structure);
        items.AddRange(Workshop.Items);
        Outpost = new OutpostBranch(catalog.Outpost, userId, inventory.Outpost,
        [
            .. Workshop.Items.Select(station => station.InstanceId),
            .. InventoryAreas.Items(inventory, InventoryArea.Outpost).Select(displayed => displayed.InstanceId),
            .. inventory.Scrappy is null ? (string[])[] : [ScrappyInstanceId(userId)],
        ], Structure);
        items.AddRange(Outpost.Items);
        foreach ((string id, string holder, int index, long asset) in Outpost.StandingSlots())
        {
            _positions.Add(id, new InventoryPosition(InventoryArea.Outpost, index, HolderId: holder));
            _allowed.Add(id, catalog.Outpost.Allowed(asset));
        }

        foreach (OwnedItem displayed in InventoryAreas.Items(inventory, InventoryArea.Outpost))
        {
            AddOwned(displayed);
        }

        // Everybody has who sells the move into the Outpost, moved in or not.
        long seller = catalog.Outpost.MoveIn.OwnerGameAssetId;
        items.Add(new InventoryItem(UnlockInstanceId(userId, seller), seller, 1, [], OwnedItem.FullDurability, OwnedItem.FullDurability, "", UnlockETag, 0));
        // Scrappy sits at the top level too, outside the workshop's slots; his version names the level.
        if (inventory.Scrappy is { } scrappy)
        {
            items.Add(new InventoryItem(ScrappyInstanceId(userId), scrappy.Level, 1, [], OwnedItem.FullDurability, OwnedItem.FullDurability, "",
                "ares-scrappy-" + scrappy.Level.ToString(CultureInfo.InvariantCulture), 0));
        }

        Snapshot = InventorySnapshots.Copy(new InventorySnapshot(userId, inventory.Revision, items.AsReadOnly(), tree.Roots));
        return;

        // The owned items of a loadout area by slot index; a single-item area has one slot.
        IReadOnlyList<InventoryItem?> Contents(InventoryArea area)
        {
            IReadOnlyList<OwnedItem> owned = InventoryAreas.Items(inventory, area);
            return [.. Enumerable.Range(0, catalog.LoadoutCapacity(inventory.Loadout, area)).Select(index =>
                (InventoryAreas.UsesSlots(area) ? owned.SingleOrDefault(stored => stored.Slot == index) : owned.SingleOrDefault()) is { } item ? Item(catalog, item) : null)];
        }

        // The installed mods of every owned weapon that holds any, by weapon instance id and mod-slot index.
        IReadOnlyDictionary<string, IReadOnlyList<InventoryItem?>> WeaponMods() => Enum.GetValues<InventoryArea>()
            .SelectMany(area => InventoryAreas.Items(inventory, area)).Where(weapon => weapon.Mods is [_, ..])
            .ToDictionary(weapon => weapon.InstanceId, IReadOnlyList<InventoryItem?> (weapon) =>
                [.. catalog.Items.ModSlots(catalog.AssetId(weapon.Type)).Select((_, index) => InstalledMod(weapon, index))],
                StringComparer.Ordinal);

        InventoryItem? InstalledMod(OwnedItem weapon, int index) =>
            weapon.Mods?.FirstOrDefault(mod => mod.Slot == index) is { } installed ? Item(catalog, installed) : null;

        // Registers the position and allowed mods of each of a weapon's mod slots, so a move can target them. Its skin slot is
        // none of them: only buying a skin for it fills it.
        void RegisterModSlots(OwnedItem weapon, InventoryArea area)
        {
            IReadOnlyList<long> slots = catalog.Items.ModSlots(catalog.AssetId(weapon.Type));
            for (int index = 0; index < slots.Count; index++)
            {
                if (catalog.ByAsset[slots[index]].SlotConfig is not SingleItemSlot single)
                {
                    continue;
                }

                string id = StructuralId(userId, "items/" + weapon.InstanceId + "/" + index.ToString(CultureInfo.InvariantCulture));
                _positions.Add(id, new InventoryPosition(area, index, WeaponId: weapon.InstanceId));
                _allowed.Add(id, single.AllowedSlotAssetIds);
            }
        }

        // The node of an item in the stash or the Outpost. The menu shows a weapon's mod slots only from its child nodes; an installed mod rides in its slot.
        void AddOwned(OwnedItem owned)
        {
            long asset = catalog.AssetId(owned.Type);
            IReadOnlyList<long> modSlots = catalog.Items.ModSlots(asset);
            List<string> slots = [.. modSlots.Select((slot, index) => OwnedItemSlot(owned, slot, index, InstalledMod(owned, index)))];
            if (catalog.Items.SkinSlot(asset) is { } skinSlot)
            {
                slots.Add(OwnedItemSlot(owned, skinSlot, modSlots.Count, WornSkin(catalog, owned)));
            }

            items.Add(Item(catalog, owned) with { Slots = slots.AsReadOnly() });
        }

        // The node of such a weapon's mod slot or skin slot, with what sits in it.
        string OwnedItemSlot(OwnedItem weapon, long slotAsset, int index, InventoryItem? held)
        {
            if (held is not null)
            {
                items.Add(held);
            }

            InventoryItem node = Structure(slotAsset, "items/" + weapon.InstanceId + "/" + index.ToString(CultureInfo.InvariantCulture), held is null ? [] : [held.InstanceId]);
            items.Add(node);
            return node.InstanceId;
        }

        // A stash slot, its owned container tier and the stored items.
        string BuildNode(long asset, string path, InventoryPosition position)
        {
            ItemDescription definition = catalog.ByAsset[asset];
            string id = StructuralId(userId, path);
            List<string> children = [];
            switch (definition.SlotConfig)
            {
                case SingleItemSlot when asset == catalog.ExpeditionStashSlotAssetId:
                    children.Add(BuildNode(inventory.Stash.ExpeditionContainerAssetId, path + "/container", position));
                    break;
                case SingleItemSlot { DefaultSlotAssetId: not 0, IsRequired: true } single:
                    // A stash slot holds the owned container tier; its structural id stays the same across upgrades.
                    children.Add(BuildNode(asset == catalog.StashSlotAssetId ? inventory.Stash.ContainerAssetId
                        : asset == catalog.BonusStashSlotAssetId ? inventory.Stash.BonusContainerAssetId
                        : single.DefaultSlotAssetId, path + "/container", position));
                    break;
                case ItemSlotArray array:
                    int count = checked((int)array.NumberOfSlots);
                    for (int index = 0; index < count; index++)
                    {
                        children.Add(BuildNode(array.SlotAssetId, path + "/" + index.ToString(CultureInfo.InvariantCulture),
                            position with { Index = position.Index + index }));
                    }

                    break;
                case SingleItemSlot { IsRequired: false } single:
                    _positions.Add(id, position);
                    _allowed.Add(id, single.AllowedSlotAssetIds);
                    OwnedItem? owned = position.Area == InventoryArea.Stash
                        ? (position.Index >= 0 && position.Index < stashItems.Length ? stashItems[position.Index] : null)
                        : InventoryAreas.Items(inventory, position.Area)
                            .OrderBy(item => item.Type, StringComparer.Ordinal).ThenBy(item => item.InstanceId, StringComparer.Ordinal).ElementAtOrDefault(position.Index);
                    if (owned is not null)
                    {
                        if (!single.AllowedSlotAssetIds.Contains(catalog.AssetId(owned.Type)))
                        {
                            throw new InvalidDataException("Item is incompatible with its equipment slot");
                        }

                        AddOwned(owned);
                        children.Add(owned.InstanceId);
                    }

                    break;
                default:
                    throw new InvalidDataException("Unsupported inventory structure");
            }

            InventoryItem node = Structure(asset, path, children.AsReadOnly());
            items.Add(node);
            return node.InstanceId;
        }

        InventoryItem Structure(long asset, string path, IReadOnlyList<string> children)
        {
            string etag = "ares-structure-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|', children))));
            return new InventoryItem(StructuralId(userId, path), asset, 1, children, OwnedItem.FullDurability, OwnedItem.FullDurability, "", etag, 0);
        }
    }

    internal PlayerInventory Inventory { get; }

    /// <summary>The customization branches, which hold no owned item stacks.</summary>
    internal CosmeticBranches Cosmetics { get; }

    /// <summary>The weapon/item skin branches of this snapshot.</summary>
    internal ItemSkinBranches ItemSkins { get; }

    /// <summary>The emote wheels, which hold no owned item stacks.</summary>
    internal EmoteBranches Emotes { get; }

    /// <summary>The workshop branch, which holds no owned item stacks.</summary>
    internal WorkshopBranch Workshop { get; }

    /// <summary>The Outpost, without the nodes of the items on its furniture.</summary>
    internal OutpostBranch Outpost { get; }

    internal InventorySnapshot Snapshot { get; }

    /// <summary>
    /// The projection of an inventory that is stored or about to be. Its stash may hold more items than it has slots, up to the
    /// <paramref name="storedStashItems"/> it holds already: what a player owns stays when the stash gets smaller. Those past the slots are in none.
    /// </summary>
    /// <exception cref="InvalidDataException">The inventory cannot be stored.</exception>
    internal static InventoryProjection Create(InventoryCatalog catalog, long userId, PlayerInventory inventory, int storedStashItems = 0) =>
        new(catalog, userId, inventory, storedStashItems: storedStashItems);

    // A batch may temporarily remove an augment before moving items out of its larger containers.
    // Only the final projection is validated and saved; provisional over-capacity items stay owned.
    internal static InventoryProjection ForOperations(InventoryCatalog catalog, long userId, PlayerInventory inventory)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(inventory);
        return new(catalog, userId, inventory, allowOverflow: true);
    }

    /// <summary>The position of a slot; null for a slot this inventory does not have.</summary>
    internal InventoryPosition? FindPosition(string slotId) =>
        string.IsNullOrEmpty(slotId) ? null : _positions.GetValueOrDefault(slotId);

    /// <summary>A slot of the stash: whatever moves to any of them goes to the stash. Null before the stash is initialized.</summary>
    internal string? StashSlotId => _positions.FirstOrDefault(slot => slot.Value is { Area: InventoryArea.Stash, WeaponId: null }).Key;

    internal bool Allows(string slotId, string itemType) => _allowed.TryGetValue(slotId, out IReadOnlyList<long>? assets)
        && assets.Contains(_catalog.AssetId(itemType));

    private static void ThrowIfUnknown(string what, IEnumerable<long> unknown)
    {
        if (string.Join(", ", unknown) is { Length: > 0 } ids)
        {
            throw new InvalidDataException($"Unknown {what}: {ids}");
        }
    }

    private static PlayerInventory Validate(InventoryCatalog catalog, PlayerInventory inventory, bool allowOverflow, int storedStashItems)
    {
        if (inventory is not
            {
                Revision: >= 0,
                Loadout:
                {
                    Backpack.Items.Count: <= InventorySnapshots.MaximumItems,
                    QuickUse.Items.Count: <= InventorySnapshots.MaximumItems,
                    SafePockets.Items.Count: <= InventorySnapshots.MaximumItems,
                    Auxiliary.Items.Count: <= InventorySnapshots.MaximumItems,
                },
            })
        {
            throw new InvalidDataException("Invalid revision or too many carried items");
        }

        if (inventory.RaidTicketId is { } ticket && (!Guid.TryParseExact(ticket, "D", out Guid id) || id.ToString("D") != ticket))
        {
            throw new InvalidDataException("Invalid raid ticket id");
        }

        if (inventory.OperationReceipts.Count > 32
            || inventory.OperationReceipts.Any(receipt => receipt is not { RequestId.Length: > 0 and <= 128, Sha256.Length: 64 }
                || receipt.RequestId.Any(character => char.IsControl(character) || char.IsWhiteSpace(character))
                || receipt.Sha256.Any(character => !char.IsAsciiHexDigitLower(character))
                // One request can remove everything the player has, and that is never more than a snapshot holds.
                || receipt.DeletedItemIds is not { Count: <= InventorySnapshots.MaximumSnapshotItems }
                || receipt.DeletedItemIds.Any(deletedId => deletedId is not { Length: > 0 and <= 128 } || deletedId.Any(char.IsControl))
                || receipt.DeletedItemIds.Distinct(StringComparer.Ordinal).Count() != receipt.DeletedItemIds.Count)
            || inventory.OperationReceipts.Select(receipt => receipt.RequestId).Distinct(StringComparer.Ordinal).Count() != inventory.OperationReceipts.Count)
        {
            throw new InvalidDataException("Invalid operation receipts");
        }

        // What a save holds of these was set aside before (InventoryFit); an import is refused.
        ThrowIfUnknown("unlock items", inventory.Unlocks.Where(asset => !catalog.IsUnlock(asset)));
        ThrowIfUnknown("workshop stations", inventory.Workshop?.Stations.Select(station => station.AssetId).Where(asset => !catalog.Workshop.IsStation(asset)) ?? []);
        ThrowIfUnknown("limited offers", inventory.OfferTransactions.Select(transaction => transaction.OfferId).Where(offerId => !catalog.IsLimited(offerId)));
        if (inventory.Unlocks.Distinct().Count() != inventory.Unlocks.Count)
        {
            throw new InvalidDataException("Invalid unlock items");
        }

        // An emote the content no longer has keeps its slot, so that it is there again when the emote is.
        if (inventory.EmoteWheel?.OfType<long>().GroupBy(emote => emote).Any(slots => slots.Skip(1).Any()) == true)
        {
            throw new InvalidDataException("An emote is in two slots of the wheel");
        }

        if (inventory.Workshop is { } workshop && (workshop.Stations.Any(station => station.Slot < 0)
            || workshop.Stations.DistinctBy(station => station.Slot).Count() != workshop.Stations.Count
            || workshop.Stations.DistinctBy(station => catalog.Workshop.FirstLevel(station.AssetId)).Count() != workshop.Stations.Count))
        {
            throw new InvalidDataException("Invalid workshop");
        }

        if (inventory.Outpost is { } outpost && (outpost.Rooms < 1 || outpost.Pieces.DistinctBy(piece => piece.InstanceId).Count() != outpost.Pieces.Count
            || outpost.Places.DistinctBy(place => place.InstanceId).Count() != outpost.Places.Count || outpost.Places.DistinctBy(place => (place.HolderId, place.Slot)).Count() != outpost.Places.Count
            || outpost.Places.Any(place => outpost.Piece(place.HolderId) is null)
            || !allowOverflow && outpost.Items.Any(item => !OutpostBranch.Displays(catalog.Outpost, outpost, item.InstanceId, catalog.AssetId(item.Type)))))
        {
            throw new InvalidDataException("Invalid Outpost");
        }

        if (inventory.Scrappy is { } scrappy && (!catalog.Scrappy.Levels.Contains(scrappy.Level)
            || !scrappy.Finds.All(find => ValidFind(find) && catalog.Scrappy.IsFind(find.OfferId))
            || scrappy.Finds.DistinctBy(find => find.OfferId).Count() != scrappy.Finds.Count
            || !scrappy.Food.All(food => ValidFood(food) && catalog.Scrappy.IsFood(food.OfferId))
            || scrappy.Food.DistinctBy(food => food.Id).Count() != scrappy.Food.Count))
        {
            throw new InvalidDataException("Invalid Scrappy");
        }

        if (inventory.SetAside is { } aside && !(aside.ScrappyFinds.All(ValidFind) && aside.ScrappyFood.All(ValidFood)))
        {
            throw new InvalidDataException("What is set aside of Scrappy is malformed");
        }

        if (inventory.Experience is < 0 or > LevelTracks.MaximumAmount)
        {
            throw new InvalidDataException($"Experience must be 0 to {LevelTracks.MaximumAmount}");
        }

        if (inventory.RaidsPlayed is < 0 or > LevelTracks.MaximumAmount)
        {
            throw new InvalidDataException($"The raids played must be 0 to {LevelTracks.MaximumAmount}");
        }

        if (inventory.RaidsExtracted is < 0 or > LevelTracks.MaximumAmount)
        {
            throw new InvalidDataException($"The raids extracted from must be 0 to {LevelTracks.MaximumAmount}");
        }

        // Quests and goals the content no longer has are left out when they are shown, not refused here.
        if (!ValidQuests(inventory.Quests))
        {
            throw new InvalidDataException("Invalid quests");
        }

        if (inventory.Feats is { } feats && (feats is not { DayEnds: >= 0, WeekEnds: >= 0, Rerolls: >= 0 }
            || !ValidQuests(feats.Daily) || !ValidQuests(feats.Milestones)))
        {
            throw new InvalidDataException("Invalid feats");
        }

        // Items the content no longer has can't be claimed, and are not refused here.
        if (inventory.Messages.Any(message => message is not { Id: > 0 } || message.Items.Any(item => item is not { Amount: > 0 }))
            || inventory.Messages.DistinctBy(message => message.Id).Count() != inventory.Messages.Count)
        {
            throw new InvalidDataException("Invalid messages");
        }

        if (inventory.RewardPasses is { } passes && passes.Claimed.Distinct().Count() != passes.Claimed.Count)
        {
            throw new InvalidDataException("Invalid Reward Passes");
        }

        if (inventory.Projects is { } projects && (!ValidQuests(projects.Quests) || projects.Projects.DistinctBy(project => project.ProjectId).Count() != projects.Projects.Count
            || projects.Projects.Any(project => project.Goals.Any(goal => goal.Amount <= 0) || project.Goals.DistinctBy(goal => goal.GoalId).Count() != project.Goals.Count
                || project.Steps.Distinct().Count() != project.Steps.Count)))
        {
            throw new InvalidDataException("Invalid projects");
        }

        if (inventory.Expeditions is { } expeditions and not { Departed: >= 0, Tier: >= 0, SkillPoints: >= 0, DepartedAt: >= 0 })
        {
            throw new InvalidDataException($"Invalid Expeditions: {expeditions}");
        }

        // Ranks the tree no longer has are dropped when the inventory is opened for the player, not refused here.
        _ = SkillRanks.Copy(inventory.Skills);

        if (inventory.OfferTransactions.DistinctBy(transaction => transaction.OfferId).Count() != inventory.OfferTransactions.Count
            || inventory.OfferTransactions.Any(transaction => transaction is not { StartTime: >= 0, Amount: > 0 }))
        {
            throw new InvalidDataException("Invalid offer transactions");
        }

        foreach (OwnedItem item in inventory.SetAside?.Items ?? [])
        {
            if (!ValidItem(item) || item.Mods?.All(ValidItem) == false)
            {
                throw new InvalidDataException($"An item that is set aside is malformed: {TypeOf(item)}");
            }
        }

        HashSet<string> ids = [];
        foreach (InventoryArea area in Enum.GetValues<InventoryArea>())
        {
            IReadOnlyList<OwnedItem> contents = InventoryAreas.Items(inventory, area)
                ?? throw new InvalidDataException("Missing inventory item array");
            int capacity = catalog.Capacity(inventory, area);
            HashSet<int> slots = [];
            if (!allowOverflow && contents.Count > (area == InventoryArea.Stash ? Math.Max(capacity, storedStashItems) : capacity))
            {
                throw new InvalidDataException($"Inventory capacity exceeded: {contents.Count} items in {capacity} slots of {area}");
            }

            foreach (OwnedItem item in contents)
            {
                string? problem = !ValidItem(item) ? "is malformed"
                    : !ids.Add(item.InstanceId) ? "has the id of another item"
                    : !InventoryAreas.UsesSlots(area) ? item.Slot is null ? null : "has a slot where there are none"
                    : item.Slot is not { } slot ? "has no slot"
                    : slot < 0 || slot >= InventorySnapshots.MaximumItems || !allowOverflow && slot >= capacity ? "is in a slot that is not there"
                    : slots.Add(slot) ? null : "is in the slot of another item";
                if (problem is not null)
                {
                    throw new InvalidDataException($"An item of {area} {problem}: {item.Type} (slot={item.Slot}, capacity={capacity})");
                }

                ItemDescription definition = catalog.ByAsset[catalog.AssetId(item.Type)];
                if (item.Quantity > definition.MaxAmount || !definition.Stackable && item.Quantity != 1)
                {
                    throw new InvalidDataException($"Invalid item quantity: {item.Quantity} of {item.Type} in {area}, at most {catalog.StackLimit(item.Type)}");
                }

                if ((area == InventoryArea.Wallet) != catalog.IsCurrency(item.Type)
                    || area == InventoryArea.Wallet && contents.Count(other => other.Type == item.Type) != 1)
                {
                    throw new InvalidDataException($"Currencies belong in the wallet, one stack each: {item.Type} in {area}");
                }

                // Installed mods: one per mod slot, an item the slot allows, with a unique identity.
                IReadOnlyList<long> modSlots = catalog.Items.ModSlots(definition.GameAssetId);
                HashSet<int> occupied = [];
                foreach (OwnedItem mod in item.Mods ?? [])
                {
                    if (!ValidItem(mod) || !ids.Add(mod.InstanceId) || mod is not { Quantity: 1, Mods: null, Slot: { } modSlot and >= 0 }
                        || modSlot >= modSlots.Count || !occupied.Add(modSlot)
                        || catalog.ByAsset[modSlots[modSlot]].SlotConfig is not SingleItemSlot single
                        || !single.AllowedSlotAssetIds.Contains(catalog.AssetId(mod.Type)))
                    {
                        throw new InvalidDataException($"Invalid installed weapon mod: {mod.Type} in slot {mod.Slot} of {item.Type} in {area}");
                    }
                }

                // Which skins an item can wear follows from the game data, which may lose one; then it is not shown (WornSkin).
                if (item.Skin is { } skin && (skin is not { AssetId: not 0, ETag.Length: <= 128, UpdatedAt: >= 0 }
                        || !Guid.TryParseExact(skin.InstanceId, "D", out _) || !ids.Add(skin.InstanceId)))
                {
                    throw new InvalidDataException($"Invalid item skin: {skin.AssetId} on {item.Type} in {area}");
                }
            }
        }

        return inventory;
    }

    // Whether saved quests are all accepted or completed, each there once, with goals that can be shown.
    private static bool ValidQuests(IReadOnlyList<PlayerQuestState> quests) =>
        quests.DistinctBy(quest => quest.QuestId).Count() == quests.Count
        && quests.All(quest => quest.State is QuestStatuses.Accepted or QuestStatuses.Completed
            && quest.Goals.All(goal => goal.Amount >= 0) && quest.Goals.DistinctBy(goal => goal.GoalId).Count() == quest.Goals.Count);

    private static string TypeOf(OwnedItem? item) => item?.Type ?? "nothing";

    private static bool ValidFind(ScrappyFind? find) => find is { Rounds: > 0, FoundAt: >= 0 };

    private static bool ValidFood(ScrappyFood? food) => food is { FedAt: >= 0 } && Guid.TryParseExact(food.Id, "D", out _);

    // Whether an owned item, installed or not, is well formed by itself.
    private static bool ValidItem([NotNullWhen(true)] OwnedItem? item) =>
        item is { InstanceId.Length: > 0 and <= 128, Type.Length: > 0 and <= 256, Quantity: > 0, ETag.Length: <= 128, UpdatedAt: >= 0 }
        && !item.InstanceId.Any(char.IsControl) && double.IsFinite(item.Durability) && double.IsFinite(item.MaxDurability)
        && item.Durability >= 0 && item.MaxDurability >= item.Durability;

    private static InventoryItem Item(InventoryCatalog catalog, OwnedItem owned) => new(owned.InstanceId, catalog.AssetId(owned.Type), owned.Quantity, [],
        owned.Durability, owned.MaxDurability, "", owned.ETag, owned.UpdatedAt);

    // The skin an item wears as its slot holds it; null without one, and for one its slot does not allow.
    private static InventoryItem? WornSkin(InventoryCatalog catalog, OwnedItem item) =>
        item.Skin is { } skin && catalog.Items.Skins.Allows(catalog.AssetId(item.Type), skin.AssetId)
            ? new InventoryItem(skin.InstanceId, skin.AssetId, 1, [], OwnedItem.FullDurability, OwnedItem.FullDurability, "", skin.ETag, skin.UpdatedAt)
            : null;

    /// <summary>The instance id of the player's unlock item <paramref name="assetId"/>.</summary>
    private static string UnlockInstanceId(long userId, long assetId) => StructuralId(userId, "unlocks/" + assetId.ToString(CultureInfo.InvariantCulture));

    /// <summary>The instance id of the player's Scrappy, whatever his level.</summary>
    internal static string ScrappyInstanceId(long userId) => StructuralId(userId, "scrappy");

    /// <summary>A stable instance id (a GUID) for <paramref name="path"/> of the player's inventory.</summary>
    internal static string StructuralId(long userId, string path)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(userId.ToString(CultureInfo.InvariantCulture) + "/" + path));
        return new Guid(hash.AsSpan(0, 16)).ToString("D");
    }
}
