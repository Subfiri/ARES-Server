using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game;
using Ares.Structs.Game.Inventory;

namespace Ares.Common.Tests;

/// <summary>Real-data tier: the loadout tree of the default ARES content over the loaded game data.</summary>
public sealed class LoadoutTreeTests
{
    private static readonly LoadoutContent s_loadout = ShippedContent.Value.Loadout;
    private static readonly Lazy<LoadoutDefinitions> s_definitions = new(() => ShippedContent.Value.ItemDefinitions(RealGameData.Data));

    private static LoadoutDefinitions Definitions => s_definitions.Value;

    private static GameDataSet Data => RealGameData.Data;

    private static long RubberDuck => Data.Items.ByTechnicalName[ItemTechnicalNames.RubberDuck].AssetId;

    [RealDataTheory]
    [InlineData(null)]
    [InlineData(GameNames.Items.CombatMk1)]
    [InlineData(GameNames.Items.LootingMk1)]
    [InlineData(GameNames.Items.TacticalMk1)]
    public void Typed_slots_survive_the_tree_handed_to_a_raid(string? augmentName)
    {
        long? augment = augmentName is null ? null : Data.Items.ByTechnicalName[augmentName].AssetId;
        LoadoutContents contents = Contents(augment);
        LoadoutTree tree = LoadoutTree.Build(Definitions, contents, Structure);
        PlayerLoadout loadout = InventorySnapshots.Loadout(new InventorySnapshot(1, 0, tree.Items, tree.Roots));

        Assert.Equivalent(contents, LoadoutTree.Parse(Definitions, loadout), strict: true);
        // Every frame stays in the menu tree, but only the selected one is handed to the raid.
        Assert.Equal(Data.Menu.Augments.FrameAssetIds.Count + 1, tree.Items.Count(item => item.GameAssetId == s_loadout.StandardFrameAssetId
            || Data.Menu.Augments.FrameAssetIds.Values.Contains(item.GameAssetId)));
        Assert.Single(loadout.Items, item => item.GameAssetId == contents.FrameAssetId(Definitions));
        // The Ferro carries one empty node per mod slot.
        InventoryItem ferro = Assert.Single(loadout.Items, item => item.GameAssetId == Data.Names.FerroI.AssetId);
        Assert.Equal(((StructuralItemSlots)Definitions.ByAsset[Data.Names.FerroI.AssetId].SlotConfig!).SlotAssetIds,
            ferro.Slots.Select(slot => loadout.Items.Single(item => item.InstanceId == slot).GameAssetId));
        LoadoutSlot armor = tree.Slots.Values.Single(slot => slot.Branch == s_loadout.Branches.Shield && slot.FrameAssetId == contents.FrameAssetId(Definitions));
        Assert.Contains(Data.Names.LightShield.AssetId, armor.AllowedAssetIds);
        Assert.Single(tree.Slots.Values, slot => slot.Branch == Data.Names.AugmentSlotAssetId && slot.FrameAssetId is null);
    }

    [RealDataFact]
    public void An_empty_handoff_has_no_augment_and_no_branches()
    {
        LoadoutContents parsed = LoadoutTree.Parse(Definitions, new PlayerLoadout(1, 0, []));
        Assert.Null(parsed.Augment);
        Assert.Empty(parsed.Branches);
        Assert.Equal(s_loadout.StandardFrameAssetId, parsed.FrameAssetId(Definitions));
    }

    [RealDataFact]
    public void Items_must_fit_their_slots_and_the_tree_must_keep_its_roots()
    {
        Dictionary<long, IReadOnlyList<InventoryItem?>> misplaced = new() { [s_loadout.Branches.MainWeapon] = [Item(RubberDuck, 1)] };
        Assert.Throws<InvalidDataException>(() => LoadoutTree.Build(Definitions, new LoadoutContents(null, misplaced), Structure));

        LoadoutTree tree = LoadoutTree.Build(Definitions, Contents(null), Structure);
        PlayerLoadout loadout = InventorySnapshots.Loadout(new InventorySnapshot(1, 0, tree.Items, [tree.Roots[0]]));
        Assert.NotNull(LoadoutTree.Parse(Definitions, loadout));
        PlayerLoadout augmentOnly = InventorySnapshots.Loadout(new InventorySnapshot(1, 0, tree.Items, [tree.Roots[1]]));
        Assert.Throws<InvalidDataException>(() => LoadoutTree.Parse(Definitions, augmentOnly));
    }

    [RealDataFact]
    public void Installed_mods_and_a_worn_skin_survive_the_tree_handed_to_a_raid()
    {
        LoadoutContents contents = Contents(null);
        InventoryItem ferro = contents.Branches[s_loadout.Branches.MainWeapon][0]!;
        IReadOnlyList<long> slots = Definitions.ModSlots(ferro.GameAssetId);
        SingleItemSlot first = (SingleItemSlot)Definitions.ByAsset[slots[0]].SlotConfig!;
        InventoryItem mod = Item(first.AllowedSlotAssetIds[0], 1);
        InventoryItem skin = Item(Definitions.Skins.SlotOf(ferro.GameAssetId)!.Skins[0], 1);
        InventoryItem?[] bySlot = new InventoryItem?[slots.Count];
        bySlot[0] = mod;
        contents = contents with
        {
            Mods = new Dictionary<string, IReadOnlyList<InventoryItem?>> { [ferro.InstanceId] = bySlot },
            Skins = new Dictionary<string, InventoryItem> { [ferro.InstanceId] = skin },
        };

        LoadoutTree tree = LoadoutTree.Build(Definitions, contents, Structure);
        PlayerLoadout loadout = InventorySnapshots.Loadout(new InventorySnapshot(1, 0, tree.Items, tree.Roots));
        Assert.Equivalent(contents, LoadoutTree.Parse(Definitions, loadout), strict: true);

        // A mod slot refuses an item its definition does not allow.
        PlayerLoadout misplaced = loadout with
        {
            Items = [.. loadout.Items.Select(item => item.InstanceId == mod.InstanceId ? item with { GameAssetId = RubberDuck } : item)],
        };
        Assert.Throws<InvalidDataException>(() => LoadoutTree.Parse(Definitions, misplaced));

        // The skin slot refuses everything but the skins it allows.
        PlayerLoadout unfitting = loadout with
        {
            Items = [.. loadout.Items.Select(item => item.InstanceId == skin.InstanceId ? item with { GameAssetId = mod.GameAssetId } : item)],
        };
        Assert.Throws<InvalidDataException>(() => LoadoutTree.Parse(Definitions, unfitting));
    }

    [RealDataFact]
    public void A_loadout_full_of_fully_modded_and_skinned_weapons_can_be_handed_to_a_raid()
    {
        ItemDescription weapon = Definitions.All.Where(item => Definitions.SupportsCarriedItem(item.GameAssetId)).MaxBy(item => Definitions.ModSlots(item.GameAssetId).Count)!;
        IReadOnlyList<long> modSlots = Definitions.ModSlots(weapon.GameAssetId);
        foreach (long? augment in Data.Menu.Augments.FrameAssetIds.Keys.Select(asset => (long?)asset).Prepend(null))
        {
            Dictionary<long, IReadOnlyList<InventoryItem?>> branches = [];
            Dictionary<string, IReadOnlyList<InventoryItem?>> mods = [];
            foreach (long branch in ((StructuralItemSlots)Definitions.ByAsset[s_loadout.StandardFrameAssetId].SlotConfig!).SlotAssetIds)
            {
                long frame = Definitions.FrameAssetId(augment);
                if (Definitions.TryBranch(frame, branch) is null)
                {
                    continue;
                }

                ItemSlotArray container = Definitions.Container(frame, branch);
                if (!((SingleItemSlot)Definitions.ByAsset[container.SlotAssetId].SlotConfig!).AllowedSlotAssetIds.Contains(weapon.GameAssetId))
                {
                    continue;
                }

                InventoryItem[] weapons = [.. Enumerable.Range(0, checked((int)container.NumberOfSlots)).Select(_ => Item(weapon.GameAssetId, 1))];
                branches[branch] = weapons;
                foreach (InventoryItem item in weapons)
                {
                    mods[item.InstanceId] = [.. modSlots.Select(slot => Item(((SingleItemSlot)Definitions.ByAsset[slot].SlotConfig!).AllowedSlotAssetIds[0], 1))];
                }
            }

            Dictionary<string, InventoryItem> skins = mods.Keys.ToDictionary(id => id, _ => Item(Definitions.Skins.SlotOf(weapon.GameAssetId)!.Skins[0], 1), StringComparer.Ordinal);
            LoadoutTree tree = LoadoutTree.Build(Definitions, new LoadoutContents(augment is { } equipped ? Item(equipped, 1) : null, branches) { Mods = mods, Skins = skins }, Structure);
            PlayerLoadout loadout = InventorySnapshots.Loadout(new InventorySnapshot(1, 0, tree.Items, tree.Roots));
            LoadoutContents parsed = LoadoutTree.Parse(Definitions, loadout);
            Assert.Equal((mods.Count, skins.Count), (parsed.Mods.Count, parsed.Skins.Count));
        }
    }

    [RealDataFact]
    public void Every_augment_selects_a_frame_and_its_extra_place_is_served_empty()
    {
        foreach (AugmentDefinition augment in Data.Items.Augments)
        {
            Assert.True(Definitions.SupportsAugment(augment.AssetId), augment.TechnicalName);
            long frame = Definitions.FrameAssetId(augment.AssetId);
            Assert.Equal(augment.FrameAssetId, frame);
            Assert.Equal(augment.MaxWeight, Definitions.MaximumWeight(augment.AssetId));

            // A place the standard frame has no branch for keeps its own asset id as its branch: the Auxiliary grenade
            // slots of the tiers above 1. They are served with the items the game allows in them, and stay empty.
            IReadOnlyList<long> extra = Definitions.ExtraBranches(frame);
            LoadoutTree tree = LoadoutTree.Build(Definitions, Contents(augment.AssetId), Structure);
            PlayerLoadout loadout = InventorySnapshots.Loadout(new InventorySnapshot(1, 0, tree.Items, tree.Roots));
            LoadoutContents parsed = LoadoutTree.Parse(Definitions, loadout);
            foreach (long branch in extra)
            {
                Assert.Equal(branch, Definitions.StandardBranch(branch));
                LoadoutSlot[] slots = [.. tree.Slots.Values.Where(candidate => candidate.Branch == branch && candidate.FrameAssetId == frame)];
                Assert.NotEmpty(slots);
                Assert.All(slots, slot => Assert.NotEmpty(slot.AllowedAssetIds));
                Assert.All(parsed.Branches[branch], Assert.Null);
            }
        }
    }

    // A loadout filling a slot of every kind: augment, firearm, armor, backpack, quick-use and safe pocket.
    private static LoadoutContents Contents(long? augment)
    {
        long frame = Definitions.FrameAssetId(augment);
        long[] frameBranches = [.. ((StructuralItemSlots)Definitions.ByAsset[s_loadout.StandardFrameAssetId].SlotConfig!).SlotAssetIds];
        // A place the frame has none of holds nothing: the Free Loadout frame has no safe pocket.
        Dictionary<long, IReadOnlyList<InventoryItem?>> branches = frameBranches.Where(branch => Definitions.TryBranch(frame, branch) is not null)
            .ToDictionary(branch => branch,
                IReadOnlyList<InventoryItem?> (branch) => new InventoryItem?[Definitions.Container(frame, branch).NumberOfSlots]);
        Place(s_loadout.Branches.MainWeapon, 0, Item(Data.Names.FerroI.AssetId, 1));
        Place(s_loadout.Branches.Shield, 0, Item(Data.Names.LightShield.AssetId, 1));
        Place(s_loadout.Branches.Backpack, 1, Item(Data.Names.HeavyAmmo.AssetId, 40));
        Place(s_loadout.Branches.Backpack, 3, Item(RubberDuck, 2));
        Place(s_loadout.Branches.QuickUse, 0, Item(Data.Names.SnapHook.AssetId, 1));
        Place(s_loadout.Branches.SafePockets, 0, Item(RubberDuck, 1));
        return new LoadoutContents(augment is { } equipped ? Item(equipped, 1) : null, branches);

        void Place(long branch, int index, InventoryItem item)
        {
            if (branches.TryGetValue(branch, out IReadOnlyList<InventoryItem?>? slots))
            {
                ((InventoryItem?[])slots)[index] = item;
            }
        }
    }

    private static InventoryItem Item(long asset, long amount) => new(Guid.NewGuid().ToString("D"), asset, amount, [], 0.5, 1, "", "v1", 3);

    private static InventoryItem Structure(long asset, string path, IReadOnlyList<string> children) => new(path, asset, 1, children, 1, 1, "", "structure", 0);
}
