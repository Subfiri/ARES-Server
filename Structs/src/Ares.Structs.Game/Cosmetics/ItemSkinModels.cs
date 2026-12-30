namespace Ares.Structs.Game.Cosmetics;

/// <summary>A cooked weapon/item skin asset (<c>UItemSkinAsset</c>).</summary>
public sealed record ItemSkinItem(
    long AssetId,
    string TechnicalName,
    string IdentifierTag,
    string IdentityTag,
    string ReleaseTag,
    int DevelopmentAvailability,
    string IconMaterial,
    string DisplayName,
    long? RecipeAssetId,
    long? UnlockAssetId,
    IReadOnlyDictionary<string, string> SkinnableItems,
    IReadOnlyList<string> Tags,
    string PackagePath)
{
    public const string ItemType = "ItemSkin";
}

/// <summary>A cooked weapon/item skin slot asset (<c>UItemSkinSlotAsset</c>).</summary>
public sealed record ItemSkinSlotItem(
    long AssetId,
    string TechnicalName,
    string IdentifierTag,
    string SkinnableItemTag,
    string ReleaseTag,
    int DevelopmentAvailability,
    IReadOnlyList<long> CompatibleSkinAssetIds,
    IReadOnlyList<string> Tags,
    string PackagePath)
{
    public const string ItemType = "ItemSkinSlot";
}

/// <summary>A cooked item skin recipe asset (<c>DA_Item_Recipe_ItemSkin_*</c>).</summary>
public sealed record ItemSkinRecipeItem(
    long AssetId,
    string TechnicalName,
    string IdentifierTag,
    string IdentityTag,
    string ReleaseTag,
    int ItemCategory,
    bool CanDrop,
    int DevelopmentAvailability,
    string DefaultPickupMesh,
    string DialogueObjectTag,
    IReadOnlyList<string> DropTags,
    IReadOnlyList<string> Tags,
    string PackagePath);

/// <summary>A cooked item skin unlock persistence asset (<c>DA_Persistence_Unlock_ItemSkin_*</c>).</summary>
public sealed record ItemSkinUnlockItem(
    long AssetId,
    string TechnicalName,
    string IdentifierTag,
    string PackagePath);
