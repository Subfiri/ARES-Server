using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Replication;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Players;

/// <summary>
/// What a player carried into the raid and what comes home, as their client gets it at the end of their round. The client
/// draws an item from its data asset and a weapon's mod slots from theirs, so it needs those named first
/// (<see cref="Exports"/>). It does not change once made.
/// </summary>
internal sealed class EndOfRoundInventory
{
    // Static ids of the assets of the mod slots, skin slots and skins.
    private const ulong FirstExportGuid = 0x3E4001;

    // An empty slot.
    private const int Nothing = -1;

    private readonly RaidWorld _raid;
    private readonly RaidInventory _inventory;
    private readonly LoadoutDefinitions _rules;
    private readonly LoadoutContents _brought;
    private readonly Dictionary<string, InventoryItem> _nodes;
    private readonly NamedExports _slotAssets = new(FirstExportGuid);
    private readonly Dictionary<ulong, string> _objects = [];
    private readonly HashSet<ulong> _itemAssets = [];
    private readonly HashSet<ulong> _slotAssetIds = [];

    private EndOfRoundInventory(RaidWorld raid, RaidPlayer player)
    {
        _raid = raid;
        _inventory = player.Inventory;
        _rules = _inventory.Items.Definitions;
        _brought = LoadoutTree.Parse(_rules, player.Loadout);
        _nodes = player.Loadout.Items.ToDictionary(item => item.InstanceId, StringComparer.Ordinal);
        Dictionary<string, object?> start = Snapshot([.. Brought()], _inventory.StartWeight);
        Data = new Dictionary<string, object?>
        {
            [PropertyNames.LoadoutStartOfRound] = start,
            // A raid without a result leaves the player what they brought.
            [PropertyNames.LoadoutEndOfRound] = player.End is { } end ? Snapshot(end.Items, _inventory.Weight) : start,
        };
    }

    /// <summary>The start and the end of the round, as the call's parameter has them.</summary>
    public IReadOnlyDictionary<string, object?> Data { get; }

    /// <summary>The classes of the assets the data names, by id.</summary>
    public IReadOnlyDictionary<ulong, string> Objects => _objects;

    /// <summary>
    /// The loadout the player came in with, and what comes home (<see cref="RaidPlayer.End"/>): with an extraction everything
    /// they carry, after a defeat at most the Safe Pocket. The ids are those Host knows the items by. After a defeat the places
    /// stay, empty, as does the weight the player carried.
    /// </summary>
    /// <param name="raid">The raid.</param>
    /// <param name="player">The player, whose raid ended.</param>
    /// <returns>The inventory.</returns>
    public static EndOfRoundInventory Of(RaidWorld raid, RaidPlayer player) => new(raid, player);

    /// <summary>Names the data assets of the items and of the mod slots; the client needs them before the inventory.</summary>
    /// <returns>The bunches; none for a player who carried nothing.</returns>
    public IEnumerable<ChannelBunch> Exports()
    {
        if (_itemAssets.Count > 0)
        {
            yield return _raid.Pickups.ExportBunch([.. _itemAssets]);
        }

        if (_slotAssetIds.Count > 0)
        {
            yield return Bunches.Exports(_slotAssets.Build(), [.. _slotAssetIds]);
        }
    }

    // The loadout the player came in with, placed as Host places what comes home.
    private IEnumerable<CarriedItem> Brought()
    {
        if (_brought.Augment is { } augment)
        {
            yield return new CarriedItem(CarriedPlaces.Augment, 0, augment);
        }

        LoadoutBranches places = _inventory.Items.LoadoutBranches;
        List<(string Place, long Branch)> branches =
        [
            (CarriedPlaces.MainWeapon, places.MainWeapon),
            (CarriedPlaces.SecondaryWeapon, places.SecondaryWeapon),
            (CarriedPlaces.Shield, places.Shield),
            (CarriedPlaces.Backpack, places.Backpack),
            (CarriedPlaces.QuickUse, places.QuickUse),
            (CarriedPlaces.SafePockets, places.SafePockets),
        ];
        IReadOnlyList<long> extra = _rules.ExtraBranches(_inventory.FrameAssetId);
        if (extra.Count > 0)
        {
            branches.Add((CarriedPlaces.Auxiliary, extra[0]));
        }

        foreach ((string place, long branch) in branches)
        {
            foreach ((int slot, InventoryItem? item) in (_brought.Branches.GetValueOrDefault(branch) ?? []).Index())
            {
                if (item is null)
                {
                    continue;
                }

                IReadOnlyList<InventoryItem?> mods = _brought.Mods.GetValueOrDefault(item.InstanceId) ?? [];
                yield return new CarriedItem(place, slot, item)
                {
                    Mods = [.. mods.Index().Where(mod => mod.Item is not null).Select(mod => new CarriedMod(mod.Index, mod.Item!))],
                    Skin = _brought.Skins.GetValueOrDefault(item.InstanceId),
                };
            }
        }
    }

    // The items, each with its mods as a tree of its own, and for every place of the loadout which of them is in it.
    private Dictionary<string, object?> Snapshot(IReadOnlyList<CarriedItem> items, double weight)
    {
        List<object?> trees = [];
        object? main = Single(CarriedPlaces.MainWeapon);
        object? secondary = Single(CarriedPlaces.SecondaryWeapon);
        object? shield = Single(CarriedPlaces.Shield);
        object?[] backpack = Listed(CarriedPlaces.Backpack, _inventory.Backpack);
        object?[] belt = Listed(CarriedPlaces.QuickUse, _inventory.Belt);
        object?[] auxiliary = Listed(CarriedPlaces.Auxiliary, _inventory.Auxiliary);
        object?[] safePockets = Listed(CarriedPlaces.SafePockets, _inventory.SafePouch);
        return new Dictionary<string, object?>
        {
            [PropertyNames.LoadoutFrameItemAssetId] = _inventory.FrameAssetId,
            [PropertyNames.AugmentItemAssetId] = items.FirstOrDefault(item => item.Place == CarriedPlaces.Augment)?.Item.GameAssetId ?? 0L,
            [PropertyNames.Items] = trees.ToArray(),
            [PropertyNames.Weapon0Index] = main,
            [PropertyNames.Weapon1Index] = secondary,
            [PropertyNames.ArmorIndex] = shield,
            [PropertyNames.BackpackIndices] = backpack,
            [PropertyNames.BeltIndices] = belt,
            [PropertyNames.AuxiliaryIndices] = auxiliary,
            [PropertyNames.SafePocketIndices] = safePockets,
            [PropertyNames.LoadoutWeight] = weight,
            [PropertyNames.MaxLoadoutWeight] = _inventory.MaxWeight,
        };

        object? Single(string place) => Placed(place, 1)[0];

        // The client adds the items built into the augment itself.
        object?[] Listed(string place, int container) => Placed(place, _inventory.Containers[container].Items.Count(item => item is null || !_inventory.IsBuiltIn(item.Id)));

        object?[] Placed(string place, int slots)
        {
            object?[] indices = [.. Enumerable.Repeat<object?>(Nothing, slots)];
            foreach (CarriedItem item in items.Where(item => item.Place == place).OrderBy(item => item.Slot))
            {
                indices[item.Slot] = trees.Count;
                trees.Add(new Dictionary<string, object?> { [PropertyNames.Items] = Tree(item) });
            }

            return indices;
        }
    }

    // An item, then its mods and its skin. The item lists all its mod slots in order, then its skin slot if it has one, each
    // with the place in the tree of what sits in it.
    private object?[] Tree(CarriedItem carried)
    {
        IReadOnlyList<long> modSlots = _rules.ModSlots(carried.Item.GameAssetId);
        ItemSkinSlot? skinSlot = _rules.Skins.SlotOf(carried.Item.GameAssetId);
        ItemSkin? skin = carried.Skin is { } worn && _rules.Skins.Allows(carried.Item.GameAssetId, worn.GameAssetId) ? _rules.Skins.Find(worn.GameAssetId) : null;
        CarriedMod[] mods = [.. carried.Mods.OrderBy(mod => mod.Slot)];
        Dictionary<int, int> places = mods.Index().ToDictionary(mod => mod.Item.Slot, mod => mod.Index + 1);
        IReadOnlyList<string> nodes = _nodes.GetValueOrDefault(carried.Item.InstanceId)?.Slots ?? [];
        List<object?> slots = [.. modSlots.Select((asset, slot) => Slot(ModSlotAsset(asset), slot, places.GetValueOrDefault(slot, Nothing)))];
        if (skinSlot is not null)
        {
            slots.Add(Slot(SkinAsset(skinSlot.DataAsset), modSlots.Count, skin is null ? Nothing : mods.Length + 1));
        }

        List<object?> tree = [Item(carried.Item, ItemAsset(carried.Item.GameAssetId), [.. slots]), .. mods.Select(mod => Item(mod.Item, ItemAsset(mod.Item.GameAssetId), []))];
        if (skin is not null)
        {
            tree.Add(Item(carried.Skin!, SkinAsset(skin.DataAsset), []));
        }

        return [.. tree];

        // The slots of a gun from Host have ids there; those of a gun found in the raid get new ones.
        Dictionary<string, object?> Slot(ulong asset, int slot, int item) => new()
        {
            [PropertyNames.SlotAsset] = asset,
            [PropertyNames.InstanceId] = GuidMembers.Of(Guid.TryParse(nodes.ElementAtOrDefault(slot), out Guid node) ? node : Guid.NewGuid()),
            [PropertyNames.ItemIndex] = item,
        };
    }

    private static Dictionary<string, object?> Item(InventoryItem item, ulong asset, object?[] slots) => new()
    {
        [PropertyNames.ItemDataAssetBase] = asset,
        [PropertyNames.ItemAssetId] = item.GameAssetId,
        [PropertyNames.ItemInstanceId] = GuidMembers.Of(Guid.Parse(item.InstanceId)),
        [PropertyNames.Amount] = item.Amount,
        [PropertyNames.Durability] = RaidInventory.DurabilityFraction(item),
        [PropertyNames.Slots] = slots,
    };

    private ulong ItemAsset(long asset)
    {
        ulong id = _raid.Pickups.DataAsset(checked((ushort)_rules.UsableIndex(asset)));
        _itemAssets.Add(id);
        _objects[id] = Pickups.DataAssetClass;
        return id;
    }

    private ulong ModSlotAsset(long asset)
    {
        string name = _raid.GameData.Data.Menu.Weapons.Items.First(row => row.Description.GameAssetId == asset).TechnicalName;
        return SlotAsset(_slotAssets.AddAsset($"{GameNames.ItemStructures.ModSlotFolder}/{name}"));
    }

    // The data asset of a skin slot or a skin, by its object path.
    private ulong SkinAsset(string path) => SlotAsset(_slotAssets.Add(path));

    private ulong SlotAsset(ulong id)
    {
        _slotAssetIds.Add(id);
        _objects[id] = ClassPaths.ItemDataAssetBase;
        return id;
    }
}
