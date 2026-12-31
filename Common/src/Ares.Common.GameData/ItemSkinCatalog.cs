using System.Collections.Immutable;
using Ares.Structs.Game.Inventory;

namespace Ares.Common.GameData;

/// <summary>
/// The item skins (<see cref="ItemSkinTable"/>), checked: distinct non-zero asset ids, items of the usable-item catalogue, at
/// most one slot per item, and slots that allow only skins their items can wear. Items are looked up by any of their menu
/// asset ids, since every quality level of an item wears the same skins.
/// </summary>
public sealed class ItemSkinCatalog
{
    /// <summary>The replicated skin index of an item without a skin.</summary>
    public const byte NoSkinIndex = byte.MaxValue;

    private readonly IReadOnlyDictionary<long, ItemSkin> _byAssetId;
    private readonly IReadOnlyDictionary<string, ItemSkinSlot> _slots;
    private readonly ILookup<string, ItemSkin> _byItem;
    private readonly ItemCatalog _items;

    internal ItemSkinCatalog(ItemSkinTable table, ItemCatalog items)
    {
        _items = items;
        All = [.. table.Skins];
        Slots = [.. table.Slots];
        _byAssetId = GameDataIndex.Unique(All.Select(skin => (skin.AssetId, skin)), "item skin of asset id");
        ByIdentity = GameDataIndex.Unique(All.Select(skin => (skin.Identity, skin)), "item skin", StringComparer.OrdinalIgnoreCase);
        _ = GameDataIndex.Unique(Slots.Select(slot => (slot.AssetId, slot)), "item skin slot of asset id");
        _slots = GameDataIndex.Unique(Slots.SelectMany(slot => slot.Items.Select(item => (item, slot))), "skin slot of item", StringComparer.Ordinal);
        _byItem = All.SelectMany(skin => skin.Items.Select(item => (item, skin))).ToLookup(pair => pair.item, pair => pair.skin, StringComparer.Ordinal);
        if (All.Any(skin => skin.AssetId == 0) || Slots.Any(slot => slot.AssetId == 0)
            || _slots.Keys.Concat(_byItem.Select(worn => worn.Key)).FirstOrDefault(item => !items.ByTechnicalName.ContainsKey(item)) is not null
            || _slots.Any(pair => pair.Value.Skins.Any(skin => _byItem[pair.Key].All(worn => worn.AssetId != skin)))
            || _byItem.Any(worn => worn.Count() >= NoSkinIndex))
        {
            throw new GameDataException($"Game data table {GameTables.ItemSkins} needs skins and slots with asset ids, for usable items, and slots that allow only skins their items can wear. Run the ARES-GameDataExtract of this ARES version again.");
        }
    }

    /// <summary>Every skin, in the order the game registers them.</summary>
    public ImmutableArray<ItemSkin> All { get; }

    /// <summary>Every skin slot, by technical name.</summary>
    public ImmutableArray<ItemSkinSlot> Slots { get; }

    /// <summary>The skins by identity (<see cref="ItemSkin.Identity"/>), ignoring case.</summary>
    public IReadOnlyDictionary<string, ItemSkin> ByIdentity { get; }

    /// <summary>The skin with asset id <paramref name="assetId"/>, or null when there is none.</summary>
    public ItemSkin? Find(long assetId) => _byAssetId.GetValueOrDefault(assetId);

    /// <summary>The slot that holds the skin of item <paramref name="itemAssetId"/>, or null when the item has none.</summary>
    public ItemSkinSlot? SlotOf(long itemAssetId) => Item(itemAssetId) is { } item ? _slots.GetValueOrDefault(item.TechnicalName) : null;

    /// <summary>Whether item <paramref name="itemAssetId"/> has a skin slot that allows skin <paramref name="skinAssetId"/>.</summary>
    public bool Allows(long itemAssetId, long skinAssetId) => SlotOf(itemAssetId)?.Skins.Contains(skinAssetId) == true;

    /// <summary>
    /// The index a client finds skin <paramref name="skinAssetId"/> by on item <paramref name="itemAssetId"/>: its position
    /// among the item's skins. <see cref="NoSkinIndex"/>, which shows the item's own look, without a skin or for one the item
    /// cannot wear, so a client is never sent an index it cannot resolve.
    /// </summary>
    public byte IndexOf(long itemAssetId, long? skinAssetId)
    {
        if (skinAssetId is not { } wanted || Item(itemAssetId) is not { } item)
        {
            return NoSkinIndex;
        }

        int index = _byItem[item.TechnicalName].TakeWhile(skin => skin.AssetId != wanted).Count();
        return index < _byItem[item.TechnicalName].Count() ? (byte)index : NoSkinIndex;
    }

    private ItemDefinition? Item(long assetId) => _items.ByAssetId.GetValueOrDefault(assetId);
}
