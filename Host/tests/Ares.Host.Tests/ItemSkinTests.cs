using System.Text.Json;
using Ares.Common.GameData;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Cosmetics;
using MongoDB.Bson;
using MongoDB.Bson.IO;

namespace Ares.Host.Tests;

/// <summary>Unit tests for ItemSkin catalog, equip validation, and BsonInt64 persistence encoding.</summary>
public sealed class ItemSkinTests
{
    private const string GameDataDir = @"C:\Users\EVGENIY\patches-20261228\itemskins-full\gamedata";

    private static InventoryItem MakeNode(long assetId, string key, IReadOnlyList<string> children) =>
        new(key, assetId, 1, children, 1.0, 1.0, "", "etag", 0);

    private static ItemSkinCatalog LoadCatalog()
    {
        ItemSkinCatalog catalog = ItemSkinCatalog.LoadFromDirectory(GameDataDir);
        Assert.SkipWhen(catalog.Skins.IsEmpty, "The game data directory does not contain extracted item skins.");
        return catalog;
    }

    [Fact]
    public void Catalog_loads_21_skins_22_slots_21_unlocks()
    {
        ItemSkinCatalog catalog = LoadCatalog();

        Assert.Equal(21, catalog.Skins.Length);
        Assert.Equal(22, catalog.Slots.Length);
        Assert.Equal(21, catalog.Unlocks.Length);
        Assert.True(catalog.TryGetSlotForItemTag("ItemSkin.SkinnableItem.SMG01", out ItemSkinSlotItem? smgSlot));
        Assert.NotNull(smgSlot);
        Assert.Equal(67839673L, smgSlot.AssetId);
        Assert.Equal(7, smgSlot.CompatibleSkinAssetIds.Count);
    }

    [Fact]
    public void Equip_validates_ownership_and_compatibility_and_displaces_previous()
    {
        ItemSkinCatalog catalog = LoadCatalog();
        Assert.True(catalog.TryGetSlotForItemTag("ItemSkin.SkinnableItem.SMG01", out ItemSkinSlotItem? smgSlot));
        Assert.NotNull(smgSlot);

        long ownedSkin1 = smgSlot.CompatibleSkinAssetIds[0];
        long ownedSkin2 = smgSlot.CompatibleSkinAssetIds[1];
        long unownedSkin = smgSlot.CompatibleSkinAssetIds[2];
        long incompatibleSkin = catalog.Skins.First(s => !smgSlot.CompatibleSkinAssetIds.Contains(s.AssetId)).AssetId;

        ItemSkinBranches branches = new(
            catalog,
            ownedSkins: [ownedSkin1, ownedSkin2, incompatibleSkin],
            equippedSkins: new Dictionary<long, long> { [smgSlot.AssetId] = ownedSkin1 },
            structure: MakeNode);

        string slotInstance = branches.Items.Single(i => i.GameAssetId == smgSlot.AssetId).InstanceId;
        string skin1Instance = branches.Items.Single(i => i.GameAssetId == ownedSkin1).InstanceId;
        string skin2Instance = branches.Items.Single(i => i.GameAssetId == ownedSkin2).InstanceId;
        string incompatibleInstance = branches.Items.Single(i => i.GameAssetId == incompatibleSkin).InstanceId;

        // Compatible owned skin replaces previously equipped skin and records displaced instance.
        List<string> displaced = [];
        IReadOnlyDictionary<long, long>? equipped = branches.Equip(
            new Dictionary<long, long> { [smgSlot.AssetId] = ownedSkin1 },
            [new SetItemParents(skin2Instance, [slotInstance])],
            displaced,
            out bool changed);

        Assert.NotNull(equipped);
        Assert.True(changed);
        Assert.Equal(ownedSkin2, equipped[smgSlot.AssetId]);
        Assert.Contains(skin1Instance, displaced);

        // Incompatible owned skin is rejected.
        List<string> displacedBad = [];
        Assert.Null(branches.Equip(
            equipped,
            [new SetItemParents(incompatibleInstance, [slotInstance])],
            displacedBad,
            out bool changedBad));
        Assert.False(changedBad);

        // Unowned skin is not present in branches and is rejected.
        Assert.DoesNotContain(branches.Items, i => i.GameAssetId == unownedSkin);
        Assert.Null(branches.Equip(
            equipped,
            [new SetItemParents("itemskins/skins/unowned", [slotInstance])],
            displacedBad,
            out _));
    }

    [Fact]
    public void Inventory_roundtrips_itemSkins_itemSkinUnlocks_equippedItemSkins_as_BsonInt64()
    {
        ItemSkinCatalog catalog = LoadCatalog();
        long skinId = catalog.Skins[0].AssetId;
        long unlockId = catalog.Unlocks[0].AssetId;
        long slotId = catalog.Slots[0].AssetId;

        PlayerInventory original = PlayerInventory.Empty with
        {
            ItemSkins = [skinId],
            ItemSkinUnlocks = [unlockId],
            EquippedItemSkins = new Dictionary<long, long> { [slotId] = skinId },
        };

        JsonElement json = JsonSerializer.SerializeToElement(original, InventoryStore.SerializationOptions);
        BsonDocument doc = EncodeValue(json).AsBsonDocument;

        Assert.True(doc["itemSkins"][0].IsInt64);
        Assert.Equal(skinId, doc["itemSkins"][0].AsInt64);
        Assert.True(doc["itemSkinUnlocks"][0].IsInt64);
        Assert.Equal(unlockId, doc["itemSkinUnlocks"][0].AsInt64);
        string slotKey = slotId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(doc["equippedItemSkins"][slotKey].IsInt64);
        Assert.Equal(skinId, doc["equippedItemSkins"][slotKey].AsInt64);

        string roundtripJson = doc.ToJson(new JsonWriterSettings { OutputMode = JsonOutputMode.RelaxedExtendedJson });
        PlayerInventory? decoded = JsonSerializer.Deserialize<PlayerInventory>(roundtripJson, InventoryStore.SerializationOptions);

        Assert.NotNull(decoded);
        Assert.Equal([skinId], decoded.ItemSkins);
        Assert.Equal([unlockId], decoded.ItemSkinUnlocks);
        Assert.Equal(skinId, decoded.EquippedItemSkins[slotId]);
    }

    [Fact]
    public void WeaponVisualIndex_returns_non_negative_index_for_Bobcat_with_compatible_skin()
    {
        ItemSkinCatalog catalog = LoadCatalog();
        Assert.True(catalog.TryGetSlotForItemTag("ItemSkin.SkinnableItem.SMG01", out ItemSkinSlotItem? smgSlot));
        Assert.NotNull(smgSlot);

        long expectedSkinId = smgSlot.CompatibleSkinAssetIds[0];
        string[] bobcatTags = ["Online.Release.Base", "ItemSkin.ItemType.SkinnableItem", "ItemSkin.SkinnableItem.SMG01"];
        IReadOnlyDictionary<long, long> equipped = new Dictionary<long, long> { [smgSlot.AssetId] = expectedSkinId };

        int index = ResolveVisualIndex(catalog, bobcatTags, equipped);

        Assert.Equal(0, index);
        Assert.NotEqual(-1, index);
    }

    [Fact]
    public void WeaponVisualIndex_returns_minus_one_when_unequipped_or_incompatible()
    {
        ItemSkinCatalog catalog = LoadCatalog();
        Assert.True(catalog.TryGetSlotForItemTag("ItemSkin.SkinnableItem.SMG01", out ItemSkinSlotItem? smgSlot));
        Assert.NotNull(smgSlot);

        long incompatibleSkinId = catalog.Skins.First(s => !smgSlot.CompatibleSkinAssetIds.Contains(s.AssetId)).AssetId;
        string[] bobcatTags = ["Online.Release.Base", "ItemSkin.ItemType.SkinnableItem", "ItemSkin.SkinnableItem.SMG01"];

        Assert.Equal(-1, ResolveVisualIndex(catalog, bobcatTags, new Dictionary<long, long>()));
        Assert.Equal(-1, ResolveVisualIndex(catalog, bobcatTags, new Dictionary<long, long> { [smgSlot.AssetId] = incompatibleSkinId }));
    }

    private static int ResolveVisualIndex(ItemSkinCatalog catalog, IReadOnlyList<string> tags, IReadOnlyDictionary<long, long> equipped)
    {
        if (equipped.Count == 0 || catalog.Slots.IsEmpty)
        {
            return -1;
        }

        string? skinnableTag = tags.FirstOrDefault(tag => tag.StartsWith("ItemSkin.SkinnableItem.", StringComparison.Ordinal));
        if (skinnableTag is null
            || !catalog.TryGetSlotForItemTag(skinnableTag, out ItemSkinSlotItem? slot)
            || slot is null
            || !equipped.TryGetValue(slot.AssetId, out long skinAssetId)
            || catalog.GetVisualAssetPath(skinAssetId, skinnableTag) is not { Length: > 0 })
        {
            return -1;
        }

        for (int index = 0; index < slot.CompatibleSkinAssetIds.Count; index++)
        {
            if (slot.CompatibleSkinAssetIds[index] == skinAssetId)
            {
                return index;
            }
        }

        return -1;
    }

    private static BsonValue EncodeValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => new BsonDocument(value.EnumerateObject().Select(p => new BsonElement(p.Name, EncodeValue(p.Value)))),
        JsonValueKind.Array => new BsonArray(value.EnumerateArray().Select(EncodeValue)),
        JsonValueKind.String => new BsonString(value.GetString()!),
        JsonValueKind.Number when value.TryGetInt64(out long i) => new BsonInt64(i),
        JsonValueKind.Number => new BsonDouble(value.GetDouble()),
        JsonValueKind.True => BsonBoolean.True,
        JsonValueKind.False => BsonBoolean.False,
        JsonValueKind.Null => BsonNull.Value,
        _ => throw new InvalidDataException("Unsupported value"),
    };
}
