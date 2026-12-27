using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game;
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

        const string Excluded = GameNames.Items.Zipline;
        Assert.Equal([ItemSupport.BlizzardKey, Excluded], ItemSupport.NotLoot.Keys.Order(StringComparer.Ordinal));
        GameDataSet data = synthetic.AddItem(Excluded, item => item with { Category = ItemCategory.Deployable, MaxStack = 3 })
            .AddItem("DA_Item_Synthetic_Deployable", item => item with { Category = ItemCategory.Deployable, MaxStack = 3 }).Build();
        BackendItemContent content = new([], [], 0, 0, new Dictionary<long, IReadOnlyList<ItemAssetAmount>>(), new Dictionary<long, long>());
        LoadoutDefinitions definitions = new(data, content);
        ItemTraitsTable traits = new(data, definitions);
        ItemDefinition item = data.Names.Zipline;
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
}
