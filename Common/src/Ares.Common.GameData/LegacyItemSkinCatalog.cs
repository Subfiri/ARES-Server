using System.Collections.Immutable;
using System.Text.Json;
using Ares.Structs.Game.Cosmetics;

namespace Ares.Common.GameData;

/// <summary>
/// Read-only catalog of weapon/item skins, slots, recipes, and unlocks loaded from
/// <c>item-skins.json</c>, <c>item-skin-slots.json</c>, <c>item-skin-recipes.json</c>, and <c>item-skin-unlocks.json</c>.
/// </summary>
public sealed class LegacyItemSkinCatalog
{
    private static readonly JsonSerializerOptions s_jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    private readonly Dictionary<long, ItemSkinItem> _skinsById;
    private readonly Dictionary<long, ItemSkinSlotItem> _slotsById;
    private readonly Dictionary<string, ItemSkinSlotItem> _slotsByItemTag;

    public LegacyItemSkinCatalog(
        ImmutableArray<ItemSkinItem> skins,
        ImmutableArray<ItemSkinSlotItem> slots,
        ImmutableArray<ItemSkinRecipeItem> recipes,
        ImmutableArray<ItemSkinUnlockItem> unlocks)
    {
        Skins = skins;
        Slots = slots;
        Recipes = recipes;
        Unlocks = unlocks;
        _skinsById = skins.ToDictionary(s => s.AssetId);
        _slotsById = slots.ToDictionary(s => s.AssetId);
        _slotsByItemTag = slots
            .Where(s => !string.IsNullOrEmpty(s.SkinnableItemTag))
            .ToDictionary(s => s.SkinnableItemTag, StringComparer.Ordinal);
    }

    public ImmutableArray<ItemSkinItem> Skins { get; }

    public ImmutableArray<ItemSkinSlotItem> Slots { get; }

    public ImmutableArray<ItemSkinRecipeItem> Recipes { get; }

    public ImmutableArray<ItemSkinUnlockItem> Unlocks { get; }

    public static LegacyItemSkinCatalog Empty { get; } = new([], [], [], []);

    public static LegacyItemSkinCatalog LoadFromDirectory(string gameDataDir)
    {
        string skinsPath = Path.Combine(gameDataDir, "item-skins.json");
        string slotsPath = Path.Combine(gameDataDir, "item-skin-slots.json");
        if (!File.Exists(skinsPath) || !File.Exists(slotsPath))
        {
            return Empty;
        }

        ImmutableArray<ItemSkinItem> skins = ReadArray<ItemSkinItem>(skinsPath);
        ImmutableArray<ItemSkinSlotItem> slots = ReadArray<ItemSkinSlotItem>(slotsPath);
        string recipesPath = Path.Combine(gameDataDir, "item-skin-recipes.json");
        ImmutableArray<ItemSkinRecipeItem> recipes = File.Exists(recipesPath)
            ? ReadArray<ItemSkinRecipeItem>(recipesPath)
            : [];
        string unlocksPath = Path.Combine(gameDataDir, "item-skin-unlocks.json");
        ImmutableArray<ItemSkinUnlockItem> unlocks = File.Exists(unlocksPath)
            ? ReadArray<ItemSkinUnlockItem>(unlocksPath)
            : [];

        return new LegacyItemSkinCatalog(skins, slots, recipes, unlocks);
    }

    public bool TryGetSkin(long assetId, out ItemSkinItem? skin) => _skinsById.TryGetValue(assetId, out skin);

    public bool TryGetSlot(long assetId, out ItemSkinSlotItem? slot) => _slotsById.TryGetValue(assetId, out slot);

    public bool TryGetSlotForItemTag(string skinnableItemTag, out ItemSkinSlotItem? slot) =>
        _slotsByItemTag.TryGetValue(skinnableItemTag, out slot);

    public bool IsCompatible(long slotAssetId, long skinAssetId) =>
        _slotsById.TryGetValue(slotAssetId, out ItemSkinSlotItem? slot)
        && slot.CompatibleSkinAssetIds.Contains(skinAssetId);

    public string? GetVisualAssetPath(long skinAssetId, string skinnableItemTag) =>
        _skinsById.TryGetValue(skinAssetId, out ItemSkinItem? skin)
        && skin.SkinnableItems.TryGetValue(skinnableItemTag, out string? visualPath)
            ? visualPath
            : null;

    private static ImmutableArray<T> ReadArray<T>(string path)
    {
        string json = File.ReadAllText(path);
        List<T> items = JsonSerializer.Deserialize<List<T>>(json, s_jsonOptions) ?? [];
        return [.. items];
    }
}
