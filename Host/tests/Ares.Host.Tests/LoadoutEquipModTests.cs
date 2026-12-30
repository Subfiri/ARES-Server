using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game;
using Ares.Structs.Game.Inventory;

namespace Ares.Host.Tests;

/// <summary>
/// Fast deterministic unit tests for loadout equip/unequip, weapon mod install/swap/remove,
/// and stash stack split/merge rules without MongoDB or <c>ARES_GAMEDATA_DIR</c>.
/// </summary>
public sealed class LoadoutEquipModTests : IDisposable
{
    private const long UserId = 42;
    private const string Etag = "after";
    private const long Now = 1_700_000_000;
    private const string SplitId = "split-stack-001";

    private const long ModSlot0AssetId = 7_000_001;
    private const long ModSlot1AssetId = 7_000_002;
    private const string ModWeaponName = "DA_Synthetic_ModdedRifle";
    private const string ModAName = "DA_Synthetic_ModA";
    private const string ModBName = "DA_Synthetic_ModB";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-loadout-mod-" + Guid.NewGuid().ToString("N"));
    private readonly InventoryCatalog _catalog;
    private readonly InventoryRules _rules;

    public LoadoutEquipModTests()
    {
        _ = SyntheticHost.Content(_directory);
        GameDataSet data = BuildModData();
        AllowModItemsInStash(_directory, data);
        AresContent content = AresContent.Load(_directory);
        _catalog = new InventoryCatalog(data, content, StashUpgradePrices.Of(content.Stash));
        _rules = new InventoryRules(_catalog);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void Equip_move_and_swap_between_backpack_and_quick_use_stamp_moved_items()
    {
        PlayerInventory inventory = EmptyInventory([
            Item("duck-1", ItemTechnicalNames.RubberDuck, 1),
            Item("metal-1", ItemTechnicalNames.MetalParts, 5),
        ]);
        InventorySnapshot start = Snapshot(inventory);

        PlayerInventory? equipped = Place(inventory, out bool equipMoved,
            new SetItemParents("duck-1", [Slot(start, InventoryArea.Backpack, 0)]),
            new SetItemParents("metal-1", [Slot(start, InventoryArea.QuickUse, 0)]));
        Assert.NotNull(equipped);
        Assert.True(equipMoved);
        Assert.Equal(0, Assert.Single(equipped.Loadout.Backpack.Items).Slot);
        Assert.Equal(0, Assert.Single(equipped.Loadout.QuickUse.Items).Slot);
        Assert.Equal(Etag, equipped.Loadout.Backpack.Items[0].ETag);

        // Moving an item to its own current slot is a no-op.
        InventorySnapshot afterEquip = Snapshot(equipped);
        PlayerInventory? unchanged = Place(equipped, out bool noopMoved,
            new SetItemParents("duck-1", [Slot(afterEquip, InventoryArea.Backpack, 0)]));
        Assert.NotNull(unchanged);
        Assert.False(noopMoved);

        // Swapping backpack and quick-use items in one batch succeeds.
        PlayerInventory? swapped = Place(equipped, out bool swapMoved,
            new SetItemParents("duck-1", [Slot(afterEquip, InventoryArea.QuickUse, 0)]),
            new SetItemParents("metal-1", [Slot(afterEquip, InventoryArea.Backpack, 0)]));
        Assert.NotNull(swapped);
        Assert.True(swapMoved);
        Assert.Equal("metal-1", Assert.Single(swapped.Loadout.Backpack.Items).InstanceId);
        Assert.Equal("duck-1", Assert.Single(swapped.Loadout.QuickUse.Items).InstanceId);
    }

    [Fact]
    public void Moving_a_second_item_into_an_occupied_loadout_slot_is_rejected()
    {
        PlayerInventory inventory = EmptyInventory(
            [Item("duck-2", ItemTechnicalNames.RubberDuck, 1)],
            backpack: [Item("duck-1", ItemTechnicalNames.RubberDuck, 1) with { Slot = 0 }]);
        InventorySnapshot snap = Snapshot(inventory);

        Assert.Null(Place(inventory, out _, new SetItemParents("duck-2", [Slot(snap, InventoryArea.Backpack, 0)])));
    }

    [Fact]
    public void Stack_split_creates_new_stack_requires_placement_and_full_split_consumes_source()
    {
        PlayerInventory inventory = EmptyInventory([Item("metal-1", ItemTechnicalNames.MetalParts, 20)]);
        InventoryOperationsRequest split = new([new MoveItemAmount("metal-1", SplitId, 8)], "split-1");
        Assert.True(_rules.TryValidate(split, out IReadOnlyList<InventoryOperation>? ops, out _));

        AppliedOperations? applied = _rules.Apply(inventory, ops, new Dictionary<string, InventoryItem>(), Etag, Now, Now, out _);
        Assert.NotNull(applied);
        Assert.Contains(SplitId, applied.Created);
        Assert.DoesNotContain("metal-1", applied.Consumed);
        Assert.Equal(12, Amount(applied.Inventory, "metal-1"));
        Assert.Equal(8, Amount(applied.Inventory, SplitId));

        // Leaving a newly split stack without a parent move is rejected.
        Assert.Null(Place(applied, out _));

        // Placing the split stack into the backpack succeeds and marks it moved.
        InventorySnapshot snap = Snapshot(applied.Inventory);
        PlayerInventory? placed = Place(applied, out bool moved, new SetItemParents(SplitId, [Slot(snap, InventoryArea.Backpack, 0)]));
        Assert.NotNull(placed);
        Assert.True(moved);
        Assert.Contains(placed.Loadout.Backpack.Items, item => item.InstanceId == SplitId);

        // Splitting the full stack consumes the source and creates the new stack id.
        InventoryOperationsRequest fullSplit = new([new MoveItemAmount("metal-1", "full-split", 12)], "split-2");
        Assert.True(_rules.TryValidate(fullSplit, out IReadOnlyList<InventoryOperation>? fullOps, out _));
        AppliedOperations? fullApplied = _rules.Apply(placed, fullOps, new Dictionary<string, InventoryItem>(), Etag, Now, Now, out _);
        Assert.NotNull(fullApplied);
        Assert.Contains("metal-1", fullApplied.Consumed);
        Assert.Contains("full-split", fullApplied.Created);
        Assert.Equal(12, Amount(fullApplied.Inventory, "full-split"));
    }

    [Fact]
    public void Stack_merge_updates_target_consumes_emptied_source_and_ignores_stale_parent_move()
    {
        PlayerInventory inventory = EmptyInventory([
            Item("metal-a", ItemTechnicalNames.MetalParts, 400),
            Item("metal-b", ItemTechnicalNames.MetalParts, 300),
        ]);
        InventoryOperationsRequest merge = new([new MoveItemAmount("metal-b", "metal-a", 300)], "merge-1");
        Assert.True(_rules.TryValidate(merge, out IReadOnlyList<InventoryOperation>? ops, out _));

        AppliedOperations? applied = _rules.Apply(inventory, ops, new Dictionary<string, InventoryItem>(), Etag, Now, Now, out _);
        Assert.NotNull(applied);
        Assert.Contains("metal-b", applied.Consumed);
        Assert.Equal(700, Amount(applied.Inventory, "metal-a"));
        Assert.DoesNotContain(applied.Inventory.Stash.Items, item => item.InstanceId == "metal-b");

        // A parent move targeting the consumed source is skipped cleanly.
        InventorySnapshot snap = Snapshot(inventory);
        PlayerInventory? placed = Place(applied, out bool moved, new SetItemParents("metal-b", [Slot(snap, InventoryArea.Backpack, 0)]));
        Assert.NotNull(placed);
        Assert.False(moved);
        Assert.Empty(placed.Loadout.Backpack.Items);
    }

    [Fact]
    public void Invalid_amount_moves_throw_without_mutating_state()
    {
        PlayerInventory inventory = EmptyInventory([
            Item("metal-full", ItemTechnicalNames.MetalParts, 1000),
            Item("metal-part", ItemTechnicalNames.MetalParts, 10),
            Item("duck-1", ItemTechnicalNames.RubberDuck, 1),
            Item("rifle-1", ModWeaponName, 1),
        ]);
        Dictionary<string, InventoryItem> before = new();

        MoveItemAmount[] invalid =
        [
            new("metal-part", "metal-full", 1),
            new("metal-part", "metal-part", 1),
            new("metal-part", "duck-1", 1),
            new("metal-part", "metal-full", 11),
            new("rifle-1", "rifle-split", 1),
        ];

        foreach (MoveItemAmount move in invalid)
        {
            Assert.Throws<InvalidDataException>(() => _rules.Apply(inventory, [move], before, Etag, Now, Now, out _));
        }
    }

    [Fact]
    public void Weapon_mod_install_swap_and_remove_update_mod_slots_and_etags()
    {
        OwnedItem weapon = Item("rifle-1", ModWeaponName, 1);
        PlayerInventory inventory = EmptyInventory([
            weapon,
            Item("mod-a", ModAName, 1),
            Item("mod-b", ModBName, 1),
        ]);
        InventorySnapshot start = Snapshot(inventory);
        string[] slots = ModSlots(start, "rifle-1");

        // Install mod-a into slot 0 and mod-b into slot 1.
        PlayerInventory? installed = Place(inventory, out bool installMoved,
            new SetItemParents("mod-a", [slots[0]]),
            new SetItemParents("mod-b", [slots[1]]));
        Assert.NotNull(installed);
        Assert.True(installMoved);
        OwnedItem armed = Assert.Single(installed.Stash.Items, item => item.InstanceId == "rifle-1");
        Assert.Equal(2, armed.Mods!.Count);
        Assert.Contains(armed.Mods, mod => mod.InstanceId == "mod-a" && mod.Slot == 0 && mod.ETag == Etag);
        Assert.Contains(armed.Mods, mod => mod.InstanceId == "mod-b" && mod.Slot == 1 && mod.ETag == Etag);

        // Swap mod-a and mod-b between slots 0 and 1 in a single batch.
        InventorySnapshot armedSnap = Snapshot(installed);
        string[] armedSlots = ModSlots(armedSnap, "rifle-1");
        PlayerInventory? swapped = Place(installed, out bool swapMoved,
            new SetItemParents("mod-a", [armedSlots[1]]),
            new SetItemParents("mod-b", [armedSlots[0]]));
        Assert.NotNull(swapped);
        Assert.True(swapMoved);
        OwnedItem swappedWeapon = Assert.Single(swapped.Stash.Items, item => item.InstanceId == "rifle-1");
        Assert.Contains(swappedWeapon.Mods!, mod => mod.InstanceId == "mod-a" && mod.Slot == 1);
        Assert.Contains(swappedWeapon.Mods!, mod => mod.InstanceId == "mod-b" && mod.Slot == 0);

        // Remove mod-a back to stash.
        InventorySnapshot swappedSnap = Snapshot(swapped);
        PlayerInventory? removed = Place(swapped, out bool removeMoved,
            new SetItemParents("mod-a", [StashSlot(swappedSnap, 3)]));
        Assert.NotNull(removed);
        Assert.True(removeMoved);
        OwnedItem returnedMod = Assert.Single(removed.Stash.Items, item => item.InstanceId == "mod-a");
        Assert.Null(returnedMod.Slot);
        Assert.Single(Assert.Single(removed.Stash.Items, item => item.InstanceId == "rifle-1").Mods!);
    }

    [Fact]
    public void Weapon_mod_rejects_occupied_slot_incompatible_item_full_stash_and_self_install()
    {
        OwnedItem modA = Item("mod-a", ModAName, 1) with { Slot = 0 };
        OwnedItem weapon = Item("rifle-1", ModWeaponName, 1) with { Mods = [modA] };
        PlayerInventory inventory = EmptyInventory([
            weapon,
            Item("mod-b", ModBName, 1),
            Item("duck-1", ItemTechnicalNames.RubberDuck, 1),
        ]);
        InventorySnapshot snap = Snapshot(inventory);
        string[] slots = ModSlots(snap, "rifle-1");

        // Occupied mod slot (without moving mod-a out).
        Assert.Null(Place(inventory, out _, new SetItemParents("mod-b", [slots[0]])));

        // Incompatible item type.
        Assert.Null(Place(inventory, out _, new SetItemParents("duck-1", [slots[1]])));

        // Weapon cannot be installed into its own mod slot.
        Assert.Null(Place(inventory, out _, new SetItemParents("rifle-1", [slots[1]])));

        // Removing a mod into a full stash fails.
        PlayerInventory full = EmptyInventory([
            weapon,
            Item("filler-1", ItemTechnicalNames.MetalParts, 1),
            Item("filler-2", ItemTechnicalNames.MetalParts, 1),
            Item("filler-3", ItemTechnicalNames.MetalParts, 1),
        ]);
        InventorySnapshot fullSnap = Snapshot(full);
        Assert.Null(Place(full, out _, new SetItemParents("mod-a", [StashSlot(fullSnap, 3)])));
    }

    private PlayerInventory? Place(PlayerInventory inventory, out bool moved, params SetItemParents[] moves) =>
        Place(new AppliedOperations(inventory, false, new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal)), out moved, moves);

    private PlayerInventory? Place(AppliedOperations applied, out bool moved, params SetItemParents[] moves)
    {
        InventorySnapshot snap = Snapshot(applied.Inventory);
        string augmentSlot = snap.Items.Single(item => item.GameAssetId == _catalog.AugmentContentSlotAssetId).InstanceId;
        return ParentMoveLayout.Apply(_catalog, UserId, applied, moves, augmentSlot, Etag, Now, out moved);
    }

    private InventorySnapshot Snapshot(PlayerInventory inventory) =>
        InventoryProjection.Create(_catalog, UserId, inventory).Snapshot;

    private static string StashSlot(InventorySnapshot snap, int index) =>
        snap.Items.Single(item => item.GameAssetId == SyntheticHost.FirstTier).Slots[index];

    private static string[] ModSlots(InventorySnapshot snap, string weaponId) =>
        [.. snap.Items.Single(item => item.InstanceId == weaponId).Slots];

    private static string Slot(InventorySnapshot snap, InventoryArea area, int index)
    {
        long standard = SyntheticHost.Data.Names.StandardLoadoutFrame.AssetId;
        int branchType = area switch
        {
            InventoryArea.Backpack => 0,
            InventoryArea.QuickUse => 1,
            InventoryArea.SafePockets => 2,
            InventoryArea.MainWeapon => 3,
            InventoryArea.SecondaryWeapon => 4,
            InventoryArea.Shield => 5,
            _ => throw new ArgumentOutOfRangeException(nameof(area)),
        };
        long containerAsset = ((standard * 10) + branchType) * 10;
        return snap.Items.Single(item => item.GameAssetId == containerAsset).Slots[index];
    }

    private static PlayerInventory EmptyInventory(OwnedItem[] stash, OwnedItem[]? backpack = null) =>
        new(
            Revision: 1,
            Stash: new PlayerStash(SyntheticHost.FirstTier, stash),
            Loadout: new PlayerLoadoutState(
                Augment: null,
                Shield: null,
                MainWeapon: null,
                SecondaryWeapon: null,
                Backpack: new PlayerItemContainer(backpack ?? []),
                QuickUse: new PlayerItemContainer([]),
                SafePockets: new PlayerItemContainer([])))
        {
            Wallet = [],
            Unlocks = [],
        };

    private static OwnedItem Item(string id, string type, long quantity) =>
        new(id, type, quantity, OwnedItem.FullDurability, OwnedItem.FullDurability, "initial", 0);

    private static long Amount(PlayerInventory inventory, string id) =>
        inventory.Stash.Items.Single(item => item.InstanceId == id).Quantity;

    private static void AllowModItemsInStash(string directory, GameDataSet data)
    {
        string path = Path.Combine(directory, AresContent.StashFile);
        JsonObject doc = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        JsonArray definitions = doc["definitions"]!.AsArray();
        JsonArray allowed = definitions.Select(node => node!.AsObject()).Single(node => node["gameAssetId"]!.GetValue<long>() == 4_000_004)["slotConfig"]!["allowedSlotAssetIds"]!.AsArray();
        foreach (string name in (string[])[ModWeaponName, ModAName, ModBName])
        {
            allowed.Add(data.Items.ByTechnicalName[name].AssetId);
        }

        File.WriteAllText(path, doc.ToJsonString());
    }

    private static GameDataSet BuildModData()
    {
        SyntheticGameData data = new();
        foreach (string name in ItemTechnicalNames.All)
        {
            _ = data.AddItem(name, item => item with { MaxStack = 1000 });
        }

        _ = data.AddItem(ModWeaponName, item => item with { Category = ItemCategory.Rifle, MaxStack = 1 });
        _ = data.AddItem(ModAName, item => item with { Category = ItemCategory.Misc, MaxStack = 1 });
        _ = data.AddItem(ModBName, item => item with { Category = ItemCategory.Misc, MaxStack = 1 });

        return data.With(content =>
        {
            long weaponId = content.UsableItems.Single(item => item.TechnicalName == ModWeaponName).AssetId;
            long modAId = content.UsableItems.Single(item => item.TechnicalName == ModAName).AssetId;
            long modBId = content.UsableItems.Single(item => item.TechnicalName == ModBName).AssetId;
            LoadoutFrameDefinition[] frames =
            [
                .. content.LoadoutFrames.Select(frame => frame with { Containers = [.. Enumerable.Range(0, 7).Select(type => new LoadoutFrameContainer(type, (frame.AssetId * 10) + type))] }),
            ];
            long[] items = [.. content.UsableItems.Select(item => item.AssetId)];
            long[] augments = [.. content.Augments.Select(augment => augment.AssetId)];
            MenuItem[] structures = [.. content.MenuAugments.Where(row => !content.Augments.Any(augment => augment.TechnicalName == row.TechnicalName))];
            long slot = structures.Single(row => row.TechnicalName == GameNames.ItemStructures.AugmentSlot).Description.GameAssetId;
            long container = structures.Single(row => row.TechnicalName == GameNames.ItemStructures.AugmentContainer).Description.GameAssetId;
            long contentSlot = structures.Single(row => row.TechnicalName == GameNames.ItemStructures.AugmentContentSlot).Description.GameAssetId;

            ItemDescription modSlot0 = new(ModSlot0AssetId, "InventoryStructure", 1, false, true, [], [])
            {
                SlotConfig = new SingleItemSlot([modAId, modBId], false, 0),
            };
            ItemDescription modSlot1 = new(ModSlot1AssetId, "InventoryStructure", 1, false, true, [], [])
            {
                SlotConfig = new SingleItemSlot([modAId, modBId], false, 0),
            };
            ItemDescription weaponDesc = new(weaponId, "Rifle", 1, false, true, [], [])
            {
                SlotConfig = new StructuralItemSlots([ModSlot0AssetId, ModSlot1AssetId]),
            };
            ItemDescription modADesc = new(modAId, "Misc", 1, false, true, [], []);
            ItemDescription modBDesc = new(modBId, "Misc", 1, false, true, [], []);

            return content with
            {
                LoadoutFrames = [.. frames],
                MenuAugments =
                [
                    .. content.MenuAugments.Where(row => content.Augments.Any(augment => augment.TechnicalName == row.TechnicalName)),
                    new MenuItem(GameNames.ItemStructures.AugmentSlot, Structure(slot, new SingleItemSlot([container], true, container))),
                    new MenuItem(GameNames.ItemStructures.AugmentContainer, Structure(container, new ItemSlotArray(contentSlot, 1))),
                    new MenuItem(GameNames.ItemStructures.AugmentContentSlot, Structure(contentSlot, new SingleItemSlot(augments, false, 0))),
                    .. content.Augments.SelectMany(augment => Frame(augment.FrameAssetId, items)),
                ],
                MenuWeapons =
                [
                    .. content.MenuWeapons,
                    new MenuItem("Synthetic_ModSlot_0", modSlot0),
                    new MenuItem("Synthetic_ModSlot_1", modSlot1),
                    new MenuItem(ModWeaponName, weaponDesc),
                ],
                MenuSalvage =
                [
                    .. content.MenuSalvage,
                    new MenuItem(ModAName, modADesc),
                    new MenuItem(ModBName, modBDesc),
                ],
            };
        }).Build();

        static ItemDescription Structure(long assetId, ItemSlotConfiguration slots) =>
            new(assetId, "InventoryStructure", 1, false, true, [], []) { SlotConfig = slots };

        static IEnumerable<MenuItem> Frame(long frame, long[] items)
        {
            long[] branches = [.. Enumerable.Range(0, 7).Select(type => (frame * 10) + type)];
            yield return new MenuItem($"Synthetic_Frame_{frame}", Structure(frame, new StructuralItemSlots(branches)));
            foreach ((long branch, int type) in branches.Select((branch, type) => (branch, type)))
            {
                long container = branch * 10;
                yield return new MenuItem($"Synthetic_Branch_{branch}", Structure(branch, new SingleItemSlot([container], true, container)));
                yield return new MenuItem($"Synthetic_Container_{container}", Structure(container, new ItemSlotArray(container + 1, type < 2 ? 2 : 1)));
                yield return new MenuItem($"Synthetic_Slot_{container + 1}", Structure(container + 1, new SingleItemSlot(items, false, 0)));
            }
        }
    }
}
