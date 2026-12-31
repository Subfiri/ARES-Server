namespace Ares.Common.GameData;

/// <summary>The skins items can wear, which stencils give, and the slots of the items that hold one.</summary>
/// <param name="Skins">
/// Every item skin, in the order the game registers them: object path descending (ordinal). An item's skins in this order are
/// the list that replicated skin indices point into (<see cref="ItemSkinCatalog.IndexOf"/>).
/// </param>
/// <param name="Slots">Every skin slot, by technical name (ordinal).</param>
public sealed record ItemSkinTable(IReadOnlyList<ItemSkin> Skins, IReadOnlyList<ItemSkinSlot> Slots)
{
    /// <summary>No skins: the table of game data extracted before there was one.</summary>
    public static ItemSkinTable Empty { get; } = new([], []);
}

/// <summary>A skin of items: an item skin data asset (<c>UItemSkinAsset</c>), which sits in the skin slot of the item that wears it.</summary>
/// <param name="AssetId">The skin's asset id.</param>
/// <param name="TechnicalName">The data asset's name.</param>
/// <param name="DataAsset">Object path of the data asset.</param>
/// <param name="Identity">
/// The last part of the tag <c>ItemSkin.Identity.…</c> that the skin shares with its stencil and its unlock, for example <c>Yeti</c>.
/// </param>
/// <param name="RecipeAssetId">The stencil that teaches the skin, an item of the usable-item catalogue; null when there is none.</param>
/// <param name="UnlockAssetId">The item a raider owns once the skin is learned; null when there is none.</param>
/// <param name="Items">Technical names of the usable items that can wear the skin, by usable index.</param>
public sealed record ItemSkin(long AssetId, string TechnicalName, string DataAsset, string Identity, long? RecipeAssetId, long? UnlockAssetId,
    IReadOnlyList<string> Items);

/// <summary>A skin slot: the item skin slot data asset (<c>UItemSkinSlotAsset</c>) of the items that hold a skin in it.</summary>
/// <param name="AssetId">The slot's asset id.</param>
/// <param name="TechnicalName">The data asset's name.</param>
/// <param name="DataAsset">Object path of the data asset.</param>
/// <param name="Skins">Asset ids of the skins the slot allows, in the order of <see cref="ItemSkinTable.Skins"/>; a slot may allow none.</param>
/// <param name="Items">Technical names of the usable items with the slot, by usable index.</param>
public sealed record ItemSkinSlot(long AssetId, string TechnicalName, string DataAsset, IReadOnlyList<long> Skins, IReadOnlyList<string> Items);
