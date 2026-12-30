using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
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
    // Static ids of the mod slot assets.
    private const ulong FirstExportGuid = 0x3E4001;

    // An empty slot.
    private const int Nothing = -1;

    private readonly RaidWorld _raid;
    private readonly RaidInventory _inventory;
    private readonly LoadoutDefinitions _rules;
    private readonly LoadoutContents _brought;
    private readonly Dictionary<string, InventoryItem> _nodes;
    private readonly NamedExports _modSlots = new(FirstExportGuid);
    private readonly Dictionary<ulong, string> _objects = [];
    private readonly HashSet<ulong> _itemAssets = [];
    private readonly HashSet<ulong> _modSlotAssets = [];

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

        if (_modSlotAssets.Count > 0)
        {
            yield return Bunches.Exports(_modSlots.Build(), [.. _modSlotAssets]);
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

        object?[] Listed(string place, int container) => Placed(place, _inventory.Containers[container].Items.Count);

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

    // An item, then its mods. The item lists all its mod slots in order, each with the place of its mod in the tree.
    private object?[] Tree(CarriedItem carried)
    {
        IReadOnlyList<long> slotAssets = _rules.ByAsset[carried.Item.GameAssetId].SlotConfig is StructuralItemSlots modSlots ? modSlots.SlotAssetIds : [];
        CarriedMod[] mods = [.. carried.Mods.OrderBy(mod => mod.Slot)];
        Dictionary<int, int> places = mods.Index().ToDictionary(mod => mod.Item.Slot, mod => mod.Index + 1);
        IReadOnlyList<string> nodes = _nodes.GetValueOrDefault(carried.Item.InstanceId)?.Slots ?? [];
        object?[] slots =
        [
            .. slotAssets.Select((asset, slot) => new Dictionary<string, object?>
            {
                [PropertyNames.SlotAsset] = ModSlotAsset(asset),
                // The slots of a gun from Host have ids there; those of a gun found in the raid get new ones.
                [PropertyNames.InstanceId] = GuidMembers.Of(Guid.TryParse(nodes.ElementAtOrDefault(slot), out Guid node) ? node : Guid.NewGuid()),
                [PropertyNames.ItemIndex] = places.GetValueOrDefault(slot, Nothing),
            }),
        ];
        return [Item(carried.Item, slots), .. mods.Select(mod => Item(mod.Item, []))];
    }

    private Dictionary<string, object?> Item(InventoryItem item, object?[] slots) => new()
    {
        [PropertyNames.ItemDataAssetBase] = ItemAsset(item.GameAssetId),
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
        ulong id = _modSlots.AddAsset($"{GameNames.ItemStructures.ModSlotFolder}/{name}");
        _modSlotAssets.Add(id);
        _objects[id] = ClassPaths.ItemDataAssetBase;
        return id;
    }
}
