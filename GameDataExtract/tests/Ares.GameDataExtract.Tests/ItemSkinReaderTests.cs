using Ares.Common.GameData;
using Ares.GameDataExtract.Items;

namespace Ares.GameDataExtract.Tests;

/// <summary>The order clients register item skins in, and how skins join their stencils, unlocks, weapons and slots.</summary>
public sealed class ItemSkinReaderTests
{
    private const string Rifle = "ItemSkin.SkinnableItem.Rifle";
    private const string Pistol = "ItemSkin.SkinnableItem.Pistol";

    private static readonly (string, IReadOnlyList<string>)[] s_weapons = [("DA_Item_Pistol", [Pistol]), ("DA_Item_Rifle", [Rifle]), ("DA_Item_Rifle_Ascended", [Rifle])];

    [Fact]
    public void Skins_are_ordered_by_object_path_descending_and_joined_by_their_tags()
    {
        ItemSkinTable table = ItemSkinReader.Build(
            [Skin(1, "Ash", Rifle, Pistol), Skin(3, "Zebra", Rifle), Skin(2, "ash2", Pistol)],
            [(Asset(20, "DA_Slot_Rifle", Rifle), ["DA_Item_Rifle", "DA_Item_Rifle_Ascended"]), (Asset(21, "DA_Slot_Other", "ItemSkin.SkinnableItem.Other"), [])],
            [Learned(11, "Zebra", "Recipe"), Learned(12, "Zebra", "Unlock"), Learned(13, "Ash", "Recipe")], s_weapons);

        // Ordinal: lower case after upper case.
        Assert.Equal(["ash2", "Zebra", "Ash"], table.Skins.Select(skin => skin.Identity));
        ItemSkin zebra = table.Skins[1];
        Assert.Equal((3L, "/Game/Skins/Zebra.Zebra", 11L, 12L), (zebra.AssetId, zebra.DataAsset, zebra.RecipeAssetId!.Value, zebra.UnlockAssetId!.Value));
        Assert.Equal(["DA_Item_Rifle", "DA_Item_Rifle_Ascended"], zebra.Items);
        Assert.Equal((13L, null), (table.Skins[2].RecipeAssetId, table.Skins[2].UnlockAssetId));
        Assert.Equal(["DA_Slot_Other", "DA_Slot_Rifle"], table.Slots.Select(slot => slot.TechnicalName));
        Assert.Empty(table.Slots[0].Skins);
        Assert.Equal([3L, 1L], table.Slots[1].Skins);
    }

    [Fact]
    public void A_skin_without_an_id_or_identity_and_shared_ids_or_identities_are_refused()
    {
        Assert.Throws<InvalidDataException>(() => Build([Skin(0, "Ash", Rifle)]));
        Assert.Throws<InvalidDataException>(() => Build([Asset(1, "Ash", Rifle)]));
        Assert.Throws<InvalidDataException>(() => Build([Skin(1, "Ash", Rifle), Skin(1, "Zebra", Rifle)]));
        Assert.Throws<InvalidDataException>(() => Build([Skin(1, "Ash", Rifle)], Learned(11, "Ash", "Recipe"), Learned(12, "Ash", "Recipe")));
    }

    private static ItemSkinTable Build(ItemSkinAsset[] skins, params ItemSkinAsset[] learned) => ItemSkinReader.Build(skins, [], learned, s_weapons);

    private static ItemSkinAsset Skin(long assetId, string identity, params string[] wearers) => Asset(assetId, identity, ["ItemSkin.Identity." + identity, .. wearers]);

    private static ItemSkinAsset Learned(long assetId, string identity, string type) =>
        Asset(assetId, $"{type}_{identity}", "ItemSkin.Identity." + identity, "ItemSkin.ItemType." + type);

    private static ItemSkinAsset Asset(long assetId, string name, params string[] tags) => new(assetId, name, $"/Game/Skins/{name}.{name}", tags);
}
