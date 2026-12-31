using Ares.Common.GameData;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Cosmetics;
using Ares.Structs.Game.Inventory;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// Menu item descriptions for weapon/item skins (<c>ItemSkin</c>), slots (<c>ItemSkinSlot</c>),
/// and unlocks (<c>Online.Item.Unlock.ItemSkin.*</c>), projected without duplicating existing game data items.
/// </summary>
internal static class ItemSkinDescriptions
{
    public static IEnumerable<ItemDescription> Of(LegacyItemSkinCatalog catalog, IReadOnlySet<long> existingAssetIds)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(existingAssetIds);
        return Enumerate(catalog, existingAssetIds);
    }

    private static IEnumerable<ItemDescription> Enumerate(LegacyItemSkinCatalog catalog, IReadOnlySet<long> existingAssetIds)
    {
        foreach (ItemSkinItem skin in catalog.Skins)
        {
            if (existingAssetIds.Contains(skin.AssetId))
            {
                continue;
            }

            string[] tags = [.. skin.Tags.Append(ItemDataRules.UniqueTag).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
            yield return new ItemDescription(skin.AssetId, ItemSkinItem.ItemType, 1, Stackable: false, Unique: true, tags, [])
            {
                BaseGameAssetId = skin.AssetId,
                SlotConfig = new StructuralItemSlots([]),
            };
        }

        foreach (ItemSkinSlotItem slot in catalog.Slots)
        {
            if (existingAssetIds.Contains(slot.AssetId))
            {
                continue;
            }

            string[] tags = [.. slot.Tags.Append(ItemDataRules.UniqueTag).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
            yield return new ItemDescription(slot.AssetId, ItemSkinSlotItem.ItemType, 1, Stackable: false, Unique: true, tags, [])
            {
                BaseGameAssetId = slot.AssetId,
                SlotConfig = new SingleItemSlot(slot.CompatibleSkinAssetIds, IsRequired: false, DefaultSlotAssetId: 0),
            };
        }

        foreach (ItemSkinUnlockItem unlock in catalog.Unlocks.Where(unlock => !existingAssetIds.Contains(unlock.AssetId)))
        {
            yield return new ItemDescription(unlock.AssetId, "OnlineItem", 1, Stackable: false, Unique: false,
                ["Item.Flag.Unlock", "Item.Flag.Persistent", "Online.Release.2.0"], [])
            {
                BaseGameAssetId = unlock.AssetId,
            };
        }
    }
}
