using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Game;

namespace Ares.Common.Tests;

/// <summary>Where a client finds a skin, and the tables the catalogue refuses.</summary>
public sealed class ItemSkinCatalogTests
{
    private const long Zebra = 71;
    private const long Moss = 72;
    private const long Ember = 73;
    private const long SlotId = 80;

    [Fact]
    public void A_skin_is_found_by_its_position_among_the_items_skins_and_no_index_is_given_for_any_other()
    {
        GameDataSet data = Data(Table());
        long ferro = data.Names.FerroI.AssetId;
        ItemSkinCatalog skins = data.ItemSkins;

        // Moss is not for the Ferro, so it takes no place in the order.
        Assert.Equal((0, 1), (skins.IndexOf(ferro, Zebra), skins.IndexOf(ferro, Ember)));
        Assert.All(new long?[] { null, 0, Moss, SlotId, 999 }, skin => Assert.Equal(ItemSkinCatalog.NoSkinIndex, skins.IndexOf(ferro, skin)));
        Assert.Equal(ItemSkinCatalog.NoSkinIndex, skins.IndexOf(999, Zebra));
        Assert.Equal((true, false), (skins.Allows(ferro, Zebra), skins.Allows(ferro, Moss)));
        Assert.Equal(SlotId, skins.SlotOf(ferro)!.AssetId);
        Assert.Null(skins.SlotOf(data.Names.LightShield.AssetId));
        Assert.Equal(Ember, skins.ByIdentity["ember"].AssetId);
    }

    [Fact]
    public void Game_data_without_the_table_has_no_skins()
    {
        ItemSkinCatalog skins = SyntheticGameData.Create().ItemSkins;

        Assert.Empty(skins.All);
        Assert.Empty(skins.Slots);
    }

    [Theory]
    [InlineData("shared id")]
    [InlineData("no id")]
    [InlineData("unknown item")]
    [InlineData("two slots")]
    [InlineData("slot allows an unfitting skin")]
    public void A_table_a_client_could_not_follow_is_refused(string problem)
    {
        ItemSkinTable table = Table();
        ItemSkinTable broken = problem switch
        {
            "shared id" => table with { Skins = [table.Skins[0], table.Skins[1] with { AssetId = Zebra }] },
            "no id" => table with { Slots = [table.Slots[0] with { AssetId = 0 }] },
            "unknown item" => table with { Skins = [table.Skins[0] with { Items = [GameNames.Items.FerroI, "DA_Item_Nothing"] }, .. table.Skins.Skip(1)] },
            "two slots" => table with { Slots = [table.Slots[0], table.Slots[0] with { AssetId = SlotId + 1 }] },
            _ => table with { Slots = [table.Slots[0] with { Skins = [Zebra, Moss] }] },
        };

        Assert.Throws<GameDataException>(() => Data(broken));
    }

    private static ItemSkinTable Table() => new(
        [Skin(Zebra, "Zebra", GameNames.Items.FerroI), Skin(Moss, "Moss", GameNames.Items.RaiderTool), Skin(Ember, "Ember", GameNames.Items.FerroI, GameNames.Items.RaiderTool)],
        [new ItemSkinSlot(SlotId, "DA_ItemSkinSlot_Ferro", "/Game/Synthetic/DA_ItemSkinSlot_Ferro.DA_ItemSkinSlot_Ferro", [Zebra, Ember], [GameNames.Items.FerroI])]);

    private static ItemSkin Skin(long assetId, string identity, params string[] items) =>
        new(assetId, $"DA_ItemSkin_{identity}", $"/Game/Synthetic/DA_ItemSkin_{identity}.DA_ItemSkin_{identity}", identity, assetId + 100, assetId + 200, items);

    private static GameDataSet Data(ItemSkinTable table) => new SyntheticGameData().With(content => content with { ItemSkins = table }).Build();
}
