using Ares.Common.GameData;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// Validation, grant, and equip rules for weapon/item skins (<c>ItemSkin</c> / <c>ItemSkinSlot</c>).
/// Keeps equipped selections validated against <see cref="LegacyItemSkinCatalog"/> and owned skin asset ids.
/// </summary>
public sealed class ItemSkinRules(LegacyItemSkinCatalog catalog)
{
    public LegacyItemSkinCatalog Catalog { get; } = catalog;

    /// <summary>Returns all grantable skin asset ids (21 cooked skins).</summary>
    public IReadOnlyList<long> AllSkinAssetIds() =>
        Catalog.Skins.Select(s => s.AssetId).ToArray();

    /// <summary>Returns all skin unlock persistence asset ids (21 cooked unlocks).</summary>
    public IReadOnlyList<long> AllUnlockAssetIds() =>
        Catalog.Unlocks.Select(u => u.AssetId).ToArray();

    /// <summary>Returns true if the skin is known, the slot is known, the skin is compatible with the slot, and owned.</summary>
    public bool CanEquip(long slotAssetId, long skinAssetId, IReadOnlySet<long> ownedSkinIds)
    {
        ArgumentNullException.ThrowIfNull(ownedSkinIds);
        return slotAssetId > 0
            && skinAssetId > 0
            && ownedSkinIds.Contains(skinAssetId)
            && Catalog.IsCompatible(slotAssetId, skinAssetId);
    }

    /// <summary>Resolves the cooked weapon visuals asset path for an equipped skin on a given skinnable weapon tag.</summary>
    public string? ResolveWeaponVisuals(long skinAssetId, string skinnableItemTag) =>
        Catalog.GetVisualAssetPath(skinAssetId, skinnableItemTag);
}
