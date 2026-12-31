using Ares.Common.GameData;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Game.Inventory;

/// <summary>
/// The menu descriptions of item skins: every skin, every skin slot, which may stay empty, and the slot at the end of the
/// layout of each item that has one, where the menus look for it.
/// </summary>
internal static class ItemSkinDescriptions
{
    private const string SkinItemType = "ItemSkin";
    private const string SlotItemType = "ItemSkinSlot";

    /// <summary>The descriptions of every skin of <paramref name="skins"/>, then of every slot.</summary>
    public static IEnumerable<ItemDescription> Of(ItemSkinCatalog skins) =>
        skins.All.Select(skin => Description(skin.AssetId, SkinItemType, new NoItemSlots()))
            .Concat(skins.Slots.Select(slot => Description(slot.AssetId, SlotItemType, new SingleItemSlot(slot.Skins, IsRequired: false, DefaultSlotAssetId: 0))));

    /// <summary>The description of an item with its skin slot after its own slots; unchanged for an item without one.</summary>
    public static ItemDescription WithSlot(ItemSkinCatalog skins, ItemDescription item) => skins.SlotOf(item.GameAssetId) is not { } slot
        ? item
        : item with
        {
            SlotConfig = new StructuralItemSlots([.. item.SlotConfig is StructuralItemSlots own ? own.SlotAssetIds : [], slot.AssetId]),
        };

    private static ItemDescription Description(long assetId, string itemType, ItemSlotConfiguration slots) =>
        new(assetId, itemType, MaxAmount: 1, Stackable: false, Unique: false, [], [])
        {
            SlotConfig = slots,
        };
}
