using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Inventory;

namespace Ares.Common.Tests;

public sealed class ItemSupportTests
{
    [Fact]
    public void An_item_loot_never_gives_is_served_held_and_carried_but_left_out_of_loot()
    {
        SyntheticGameData synthetic = new();
        foreach (string name in ItemTechnicalNames.All)
        {
            _ = synthetic.AddItem(name);
        }

        const string Excluded = ItemSupport.BlizzardKey;
        Assert.Equal([Excluded], ItemSupport.NotLoot.Keys);
        GameDataSet data = synthetic.AddItem(Excluded, item => item with { Category = ItemCategory.Deployable, MaxStack = 3 })
            .AddItem("DA_Item_Synthetic_Deployable", item => item with { Category = ItemCategory.Deployable, MaxStack = 3 }).Build();
        BackendItemContent content = new([], [], 0, 0, new Dictionary<long, IReadOnlyList<ItemAssetAmount>>(), new Dictionary<long, long>());
        LoadoutDefinitions definitions = new(data, content);
        ItemTraitsTable traits = new(data, definitions);
        ItemDefinition item = data.Items.ByTechnicalName[Excluded];
        ItemDefinition loot = data.Items.ByTechnicalName["DA_Item_Synthetic_Deployable"];

        Assert.Equal(3L, definitions.ByAsset[item.AssetId].MaxAmount);
        Assert.True(definitions.SupportsCarriedItem(item.AssetId));
        Assert.Equal(item.AssetId, definitions.AssetIds[Excluded]);
        Assert.Contains(definitions.PlainItems, plain => plain.AssetId == item.AssetId);
        Assert.Contains(definitions.CarriedItems, carried => carried.AssetId == item.AssetId);
        Assert.Contains(traits.All, entry => entry.UsableIndex == item.UsableIndex);
        Assert.DoesNotContain(definitions.LootItems, entry => entry.AssetId == item.AssetId);
        Assert.DoesNotContain(definitions.ContainerItems, entry => entry.AssetId == item.AssetId);

        Assert.Contains(definitions.LootItems, entry => entry.AssetId == loot.AssetId);
        Assert.Contains(definitions.ContainerItems, entry => entry.AssetId == loot.AssetId);
    }

    [Fact]
    public void Invalid_or_unknown_loadout_frames_throw_invalid_data_exception()
    {
        SyntheticGameData synthetic = new();
        foreach (string name in ItemTechnicalNames.All)
        {
            _ = synthetic.AddItem(name);
        }

        GameDataSet data = synthetic.Build();
        BackendItemContent content = new([], [], 0, 0, new Dictionary<long, IReadOnlyList<ItemAssetAmount>>(), new Dictionary<long, long>());
        LoadoutDefinitions definitions = new(data, content);

        const long MissingFrame = 999999;
        InvalidDataException tryBranch = Assert.Throws<InvalidDataException>(() => definitions.TryBranch(MissingFrame, 1));
        Assert.Contains(MissingFrame.ToString(), tryBranch.Message);
        Assert.Throws<InvalidDataException>(() => definitions.ContainerSlots(MissingFrame, 1));
        Assert.Throws<InvalidDataException>(() => definitions.ExtraBranches(MissingFrame));
        Assert.Throws<InvalidDataException>(() => definitions.Container(MissingFrame, 1));
    }
}
