using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Inventory;

namespace Ares.Common.Tests;

/// <summary>Real-data tier: which catalogue items the item rules of the default ARES content carry.</summary>
public sealed class CarriedItemTests
{
    private static readonly Lazy<LoadoutDefinitions> s_definitions = new(() => ShippedContent.Value.ItemDefinitions(RealGameData.Data));

    private static LoadoutDefinitions Definitions => s_definitions.Value;

    private static GameDataSet Data => RealGameData.Data;

    // The weapons and shields of the menu item tables, as catalogue items.
    private static ItemDefinition[] Equipment =>
    [
        .. Data.Menu.Weapons.Items.Concat(Data.Menu.Shields.Items)
            .Select(row => Data.Items.ByAssetId.GetValueOrDefault(row.Description.GameAssetId))
            .OfType<ItemDefinition>()
            .Where(item => item.Category is ItemCategory.Launcher or ItemCategory.Rifle or ItemCategory.Armor)
            .Distinct(),
    ];

    [RealDataFact]
    public void Every_catalogue_item_without_its_own_gameplay_is_carried_with_its_catalogue_facts()
    {
        ItemDefinition[] plain =
        [
            .. Data.Items.All.Where(item => item is { HasChildSlots: false, Category: ItemCategory.Misc
                or ItemCategory.Recipe or ItemCategory.Throwable or ItemCategory.Modification or ItemCategory.Consumable or ItemCategory.Deployable
                or ItemCategory.Gadget or ItemCategory.RiflePayload }),
        ];
        Assert.NotEmpty(plain);
        Assert.All(plain, item =>
        {
            Assert.True(Definitions.SupportsCarriedItem(item.AssetId));
            Assert.Equal((item.UsableIndex, item.Weight), (Definitions.UsableIndex(item.AssetId), Definitions.ItemWeight(item.AssetId)));
            Assert.Equal(item.AssetId, Definitions.AssetIds[item.TechnicalName]);
            ItemDescription description = Definitions.ByAsset[item.AssetId];
            Assert.Equal((item.ItemType, item.MaxStack, item.Stackable, item.Unique, item.BaseAssetId),
                (description.ItemType, (int)description.MaxAmount, description.Stackable, description.Unique, description.BaseGameAssetId));
            Assert.Equal(item.DescriptionTags, description.Tags);
            Assert.IsType<NoItemSlots>(description.SlotConfig);
        });
        Assert.Equal(plain.Length + Equipment.Length + Data.Items.All.Count(item => item.Category == ItemCategory.Augment), Definitions.CarriedItems.Count);
        Assert.Equal(Definitions.CarriedItems.Count, Definitions.CarriedItems.Select(item => item.UsableIndex).Distinct().Count());
    }

    [RealDataFact]
    public void Weapons_and_shields_are_held_by_their_menu_rows_and_other_ones_are_not()
    {
        ResolvedGameNames names = Data.Names;
        MenuItem[] rows = [.. Data.Menu.Weapons.Items.Concat(Data.Menu.Shields.Items).Where(row => Data.Items.ByAssetId.ContainsKey(row.Description.GameAssetId))];
        Assert.Contains(rows, row => row.Description.GameAssetId == names.FerroI.AssetId);
        Assert.Contains(rows, row => row.Description.GameAssetId == names.LightShield.AssetId);
        Assert.All(rows, row =>
        {
            ItemDefinition item = Data.Items.ByAssetId[row.Description.GameAssetId];
            Assert.True(Definitions.SupportsCarriedItem(row.Description.GameAssetId));
            Assert.Equal(row.Description.GameAssetId, Definitions.AssetIds[row.TechnicalName]);
            Assert.Equal((item.UsableIndex, item.Weight), (Definitions.UsableIndex(row.Description.GameAssetId), Definitions.ItemWeight(row.Description.GameAssetId)));
            ItemDescription served = Definitions.ByAsset[row.Description.GameAssetId];
            Assert.Equal(row.Description, served with { Scrap = null, Recycle = null, SlotConfig = row.Description.SlotConfig });
            // A weapon that can wear skins gets the slot for one after its mod slots.
            IEnumerable<long> modSlots = (row.Description.SlotConfig as StructuralItemSlots)?.SlotAssetIds ?? [];
            Assert.Equal(Definitions.SkinSlot(row.Description.GameAssetId) is { } skinSlot ? modSlots.Append(skinSlot) : modSlots,
                (served.SlotConfig as StructuralItemSlots)?.SlotAssetIds ?? []);
        });
        Assert.IsType<StructuralItemSlots>(Definitions.ByAsset[names.FerroI.AssetId].SlotConfig);
        Assert.Equal(Definitions.CarriedItems.Count, Definitions.CarriedItems.Select(item => item.UsableIndex).Distinct().Count());

        ItemDefinition[] unsupported =
        [
            .. Data.Items.All.Where(item => item.Category is ItemCategory.Rifle or ItemCategory.Armor or ItemCategory.Currency or ItemCategory.Generator
                && !Equipment.Contains(item) && item.TechnicalName != ItemTechnicalNames.Coins),
        ];
        Assert.NotEmpty(unsupported);
        Assert.All(unsupported, item =>
        {
            Assert.False(Definitions.SupportsCarriedItem(item.AssetId));
            Assert.Throws<InvalidDataException>(() => Definitions.UsableIndex(item.AssetId));
        });
        Assert.Equal(names.Coins.AssetId, Definitions.AssetIds[ItemTechnicalNames.Coins]);
    }

    [RealDataFact]
    public void A_higher_quality_weapon_is_held_under_its_own_name_as_the_same_catalogue_item()
    {
        ItemDefinition ferro = Data.Names.FerroI;
        Assert.True(ferro.QualityAssetIds.Count > 1);
        for (int level = 1; level < ferro.QualityAssetIds.Count; level++)
        {
            long asset = ferro.QualityAssetIds[level];
            ItemDescription description = Definitions.ByAsset[asset];
            string name = Assert.Single(Definitions.AssetIds, pair => pair.Value == asset).Key;
            Assert.NotEqual(ferro.TechnicalName, name);
            Assert.Equal((ferro.AssetId, (long)level), (description.BaseGameAssetId, description.QualityLevel));
            Assert.Equal(((StructuralItemSlots)Definitions.ByAsset[ferro.AssetId].SlotConfig!).SlotAssetIds, Assert.IsType<StructuralItemSlots>(description.SlotConfig).SlotAssetIds);
            Assert.True(Definitions.SupportsCarriedItem(asset));
            Assert.Equal(ferro.UsableIndex, Definitions.UsableIndex(asset));
        }

        Assert.Single(Definitions.CarriedItems, item => item.UsableIndex == ferro.UsableIndex);
    }

    [RealDataFact]
    public void Every_augment_is_held_and_selects_the_frame_of_its_menu_row()
    {
        ItemDefinition[] augments = [.. Data.Items.All.Where(item => item.Category == ItemCategory.Augment)];
        Assert.All(augments, item =>
        {
            Assert.True(Definitions.SupportsCarriedItem(item.AssetId));
            Assert.Equal(item.AssetId, Definitions.AssetIds[item.TechnicalName]);
            Assert.IsType<NoItemSlots>(Definitions.ByAsset[item.AssetId].SlotConfig);
            bool menu = Data.Menu.Augments.UsableIndices.ContainsKey(item.AssetId);
            Assert.Equal(menu, Definitions.SupportsAugment(item.AssetId));
            if (menu)
            {
                Assert.Equal(Data.Items.AugmentsByTechnicalName[item.TechnicalName].FrameAssetId, Definitions.FrameAssetId(item.AssetId));
            }
            else
            {
                Assert.Throws<InvalidDataException>(() => Definitions.FrameAssetId(item.AssetId));
            }
        });
        Assert.DoesNotContain(Definitions.PlainItems, item => item.Category == ItemCategory.Augment);
    }

    [RealDataFact]
    public void The_zipline_is_a_carried_plain_item_loot_may_give()
    {
        ItemDefinition zipline = Data.Names.Zipline;

        Assert.True(Definitions.SupportsCarriedItem(zipline.AssetId));
        Assert.Contains(zipline, Definitions.PlainItems);
        Assert.Contains(zipline, Definitions.LootItems);
        Assert.Contains(zipline, Definitions.ContainerItems);
        Assert.Equal(Definitions.PlainItems.Count(item => ItemSupport.IsLoot(item.TechnicalName)), Definitions.LootItems.Count);
    }

    [RealDataFact]
    public void Recycling_a_plain_item_is_described_once_every_output_is_supported()
    {
        ItemDescription[] recyclable = [.. Definitions.All.Where(item => item.Recycle is not null)];
        Assert.Contains(recyclable, item => Data.Items.ByAssetId.TryGetValue(item.GameAssetId, out ItemDefinition? usable) && usable.Category == ItemCategory.Misc
            && !Data.Menu.Salvage.UsableIndices.ContainsKey(item.GameAssetId));
        Assert.All(recyclable.SelectMany(item => item.Recycle!.RewardedItems), output => Assert.True(Definitions.ByAsset.ContainsKey(output.GameAssetId)));
    }
}
