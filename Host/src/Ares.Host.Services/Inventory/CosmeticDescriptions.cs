using Ares.Common.GameData;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Cosmetics;
using Ares.Structs.Game.Inventory;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// The menu descriptions of the cosmetic items: each item is unique and its own base, with no group, sale, recycling or
/// upgrade. A slot requires one of its children, its default child unless another is equipped; an archetype, skin or part
/// holds its slots in a fixed structure, a part none.
/// </summary>
internal static class CosmeticDescriptions
{
    /// <summary>The description of every cosmetic item of <paramref name="cosmetics"/>, by net index.</summary>
    public static IEnumerable<ItemDescription> Of(CosmeticCatalog cosmetics) => cosmetics.All.Select(Description);

    private static ItemDescription Description(CosmeticItem item) => new(item.AssetId, CosmeticItem.ItemType, 1, Stackable: false, Unique: true,
        [.. item.Tags.Append(ItemDataRules.UniqueTag).Distinct().Order(StringComparer.Ordinal)], [])
    {
        BaseGameAssetId = item.AssetId,
        SlotConfig = item.Kind == CosmeticKind.Slot
            ? new SingleItemSlot(CosmeticCatalog.ListedChildren(item), IsRequired: true,
                item.DefaultChild ?? throw new InvalidOperationException($"Cosmetic slot {item.TechnicalName} has no default child."))
            : new StructuralItemSlots(CosmeticCatalog.ListedChildren(item)),
    };
}
