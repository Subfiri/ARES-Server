using System.Text.Json;
using Ares.Common.GameData;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Cosmetics;
using Ares.Structs.Game.Inventory;
using MongoDB.Bson;
using MongoDB.Bson.IO;

namespace Ares.Host.Tests;

/// <summary>Unit tests for ItemSkin catalog loading, descriptions, rules, equip validation, and BsonInt64 persistence encoding.</summary>
public sealed class ItemSkinTests
{
    private const long Smg01SlotId = 67839673L;
    private const long Ar01SlotId = 67839674L;
    private const string Smg01Tag = "ItemSkin.SkinnableItem.SMG01";
    private const string Ar01Tag = "ItemSkin.SkinnableItem.AR01";

    private const long SkinEmpyreanId = 1001L;
    private const long SkinVerdigrisId = 1002L;
    private const long SkinGoldenOliveId = 1003L;
    private const long SkinCeruleanId = 1004L;

    private const long RecipeEmpyreanId = 2001L;
    private const long RecipeVerdigrisId = 2002L;
    private const long RecipeGoldenOliveId = 2003L;
    private const long RecipeCeruleanId = 2004L;

    private const long UnlockEmpyreanId = 3001L;
    private const long UnlockVerdigrisId = 3002L;
    private const long UnlockGoldenOliveId = 3003L;
    private const long UnlockCeruleanId = 3004L;

    private static InventoryItem MakeNode(long assetId, string key, IReadOnlyList<string> children) =>
        new(key, assetId, 1, children, 1.0, 1.0, "", "etag", 0);

    private static LegacyItemSkinCatalog CreateTestCatalog() => new(
        skins:
        [
            new ItemSkinItem(
                SkinEmpyreanId,
                "DA_ItemSkin_Empyrean",
                "ItemSkin.Empyrean",
                "Identity.ItemSkin.Empyrean",
                "Online.Release.2.0",
                0,
                "/Game/UI/Icons/ItemSkin_Empyrean",
                "Empyrean",
                RecipeEmpyreanId,
                UnlockEmpyreanId,
                new Dictionary<string, string> { [Smg01Tag] = "/Game/Weapons/SMG01/Skins/Empyrean" },
                ["ItemSkin.Empyrean", "Online.Release.2.0"],
                "/Game/Pioneer/Items/ItemSkins/DA_ItemSkin_Empyrean"),
            new ItemSkinItem(
                SkinVerdigrisId,
                "DA_ItemSkin_Verdigris",
                "ItemSkin.Verdigris",
                "Identity.ItemSkin.Verdigris",
                "Online.Release.2.0",
                0,
                "/Game/UI/Icons/ItemSkin_Verdigris",
                "Verdigris",
                RecipeVerdigrisId,
                UnlockVerdigrisId,
                new Dictionary<string, string> { [Smg01Tag] = "/Game/Weapons/SMG01/Skins/Verdigris" },
                ["ItemSkin.Verdigris", "Online.Release.2.0"],
                "/Game/Pioneer/Items/ItemSkins/DA_ItemSkin_Verdigris"),
            new ItemSkinItem(
                SkinGoldenOliveId,
                "DA_ItemSkin_GoldenOlive",
                "ItemSkin.GoldenOlive",
                "Identity.ItemSkin.GoldenOlive",
                "Online.Release.2.0",
                0,
                "/Game/UI/Icons/ItemSkin_GoldenOlive",
                "Golden Olive",
                RecipeGoldenOliveId,
                UnlockGoldenOliveId,
                new Dictionary<string, string> { [Smg01Tag] = "/Game/Weapons/SMG01/Skins/GoldenOlive" },
                ["ItemSkin.GoldenOlive", "Online.Release.2.0"],
                "/Game/Pioneer/Items/ItemSkins/DA_ItemSkin_GoldenOlive"),
            new ItemSkinItem(
                SkinCeruleanId,
                "DA_ItemSkin_Cerulean",
                "ItemSkin.Cerulean",
                "Identity.ItemSkin.Cerulean",
                "Online.Release.2.0",
                0,
                "/Game/UI/Icons/ItemSkin_Cerulean",
                "Cerulean",
                RecipeCeruleanId,
                UnlockCeruleanId,
                new Dictionary<string, string> { [Ar01Tag] = "/Game/Weapons/AR01/Skins/Cerulean" },
                ["ItemSkin.Cerulean", "Online.Release.2.0"],
                "/Game/Pioneer/Items/ItemSkins/DA_ItemSkin_Cerulean"),
        ],
        slots:
        [
            new ItemSkinSlotItem(
                Smg01SlotId,
                "DA_ItemSkinSlot_SMG01",
                "ItemSkinSlot.SMG01",
                Smg01Tag,
                "Online.Release.2.0",
                0,
                [SkinEmpyreanId, SkinVerdigrisId, SkinGoldenOliveId],
                ["ItemSkinSlot.SMG01", "Online.Release.2.0"],
                "/Game/Pioneer/Items/ItemSkins/DA_ItemSkinSlot_SMG01"),
            new ItemSkinSlotItem(
                Ar01SlotId,
                "DA_ItemSkinSlot_AR01",
                "ItemSkinSlot.AR01",
                Ar01Tag,
                "Online.Release.2.0",
                0,
                [SkinCeruleanId],
                ["ItemSkinSlot.AR01", "Online.Release.2.0"],
                "/Game/Pioneer/Items/ItemSkins/DA_ItemSkinSlot_AR01"),
        ],
        recipes:
        [
            new ItemSkinRecipeItem(
                RecipeEmpyreanId,
                "DA_Item_Recipe_ItemSkin_Empyrean",
                "Item.Recipe.ItemSkin.Empyrean",
                "Identity.Recipe.Empyrean",
                "Online.Release.2.0",
                0,
                true,
                0,
                "/Game/Items/Pickup/Blueprint",
                "Dialogue.Blueprint",
                [],
                ["Item.Flag.Recipe"],
                "/Game/Pioneer/Items/Recipes/DA_Item_Recipe_ItemSkin_Empyrean"),
        ],
        unlocks:
        [
            new ItemSkinUnlockItem(UnlockEmpyreanId, "DA_Persistence_Unlock_ItemSkin_Empyrean", "Online.Item.Unlock.ItemSkin.Empyrean", "/Game/Persistence/Unlock_Empyrean"),
            new ItemSkinUnlockItem(UnlockVerdigrisId, "DA_Persistence_Unlock_ItemSkin_Verdigris", "Online.Item.Unlock.ItemSkin.Verdigris", "/Game/Persistence/Unlock_Verdigris"),
            new ItemSkinUnlockItem(UnlockGoldenOliveId, "DA_Persistence_Unlock_ItemSkin_GoldenOlive", "Online.Item.Unlock.ItemSkin.GoldenOlive", "/Game/Persistence/Unlock_GoldenOlive"),
            new ItemSkinUnlockItem(UnlockCeruleanId, "DA_Persistence_Unlock_ItemSkin_Cerulean", "Online.Item.Unlock.ItemSkin.Cerulean", "/Game/Persistence/Unlock_Cerulean"),
        ]);

    [Fact]
    public void LoadFromDirectory_reads_all_tables_and_handles_missing_files()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"ares-itemskin-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            // Missing required files return Empty.
            Assert.Empty(LegacyItemSkinCatalog.LoadFromDirectory(tempDir).Skins);
            Assert.Empty(LegacyItemSkinCatalog.LoadFromDirectory(tempDir).Slots);

            LegacyItemSkinCatalog source = CreateTestCatalog();
            File.WriteAllText(Path.Combine(tempDir, "item-skins.json"), JsonSerializer.Serialize(source.Skins));
            File.WriteAllText(Path.Combine(tempDir, "item-skin-slots.json"), JsonSerializer.Serialize(source.Slots));

            // Optional recipes/unlocks missing defaults to empty arrays.
            LegacyItemSkinCatalog partial = LegacyItemSkinCatalog.LoadFromDirectory(tempDir);
            Assert.Equal(4, partial.Skins.Length);
            Assert.Equal(2, partial.Slots.Length);
            Assert.Empty(partial.Recipes);
            Assert.Empty(partial.Unlocks);

            // Full load with recipes and unlocks.
            File.WriteAllText(Path.Combine(tempDir, "item-skin-recipes.json"), JsonSerializer.Serialize(source.Recipes));
            File.WriteAllText(Path.Combine(tempDir, "item-skin-unlocks.json"), JsonSerializer.Serialize(source.Unlocks));

            LegacyItemSkinCatalog full = LegacyItemSkinCatalog.LoadFromDirectory(tempDir);
            Assert.Equal(4, full.Skins.Length);
            Assert.Equal(2, full.Slots.Length);
            Assert.Single(full.Recipes);
            Assert.Equal(4, full.Unlocks.Length);

            Assert.True(full.TryGetSkin(SkinEmpyreanId, out ItemSkinItem? empyrean));
            Assert.Equal("Empyrean", empyrean!.DisplayName);
            Assert.True(full.TryGetSlot(Smg01SlotId, out ItemSkinSlotItem? smgSlot));
            Assert.Equal(3, smgSlot!.CompatibleSkinAssetIds.Count);
            Assert.True(full.TryGetSlotForItemTag(Smg01Tag, out ItemSkinSlotItem? byTag));
            Assert.Equal(Smg01SlotId, byTag!.AssetId);
            Assert.True(full.IsCompatible(Smg01SlotId, SkinEmpyreanId));
            Assert.False(full.IsCompatible(Smg01SlotId, SkinCeruleanId));
            Assert.Equal("/Game/Weapons/SMG01/Skins/Empyrean", full.GetVisualAssetPath(SkinEmpyreanId, Smg01Tag));
            Assert.Null(full.GetVisualAssetPath(SkinCeruleanId, Smg01Tag));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void Descriptions_project_skins_slots_and_unlocks_without_duplicating_existing_assets()
    {
        LegacyItemSkinCatalog catalog = CreateTestCatalog();
        HashSet<long> existing = [SkinGoldenOliveId];

        ItemDescription[] descriptions = [.. ItemSkinDescriptions.Of(catalog, existing)];

        Assert.DoesNotContain(descriptions, d => d.GameAssetId == SkinGoldenOliveId);
        Assert.Equal(3 + 2 + 4, descriptions.Length);

        ItemDescription skinDesc = descriptions.Single(d => d.GameAssetId == SkinEmpyreanId);
        Assert.Equal(ItemSkinItem.ItemType, skinDesc.ItemType);
        Assert.False(skinDesc.Stackable);
        Assert.True(skinDesc.Unique);
        Assert.Equal(SkinEmpyreanId, skinDesc.BaseGameAssetId);
        Assert.Contains(ItemDataRules.UniqueTag, skinDesc.Tags);
        Assert.Equal(skinDesc.Tags.Distinct().Order(StringComparer.Ordinal), skinDesc.Tags);

        ItemDescription slotDesc = descriptions.Single(d => d.GameAssetId == Smg01SlotId);
        Assert.Equal(ItemSkinSlotItem.ItemType, slotDesc.ItemType);
        SingleItemSlot slotConfig = Assert.IsType<SingleItemSlot>(slotDesc.SlotConfig);
        Assert.Equal([SkinEmpyreanId, SkinVerdigrisId, SkinGoldenOliveId], slotConfig.AllowedSlotAssetIds);

        ItemDescription unlockDesc = descriptions.Single(d => d.GameAssetId == UnlockEmpyreanId);
        Assert.Equal("OnlineItem", unlockDesc.ItemType);
        Assert.False(unlockDesc.Unique);
        Assert.Contains("Item.Flag.Unlock", unlockDesc.Tags);

        Assert.Throws<ArgumentNullException>(() => ItemSkinDescriptions.Of(null!, existing));
        Assert.Throws<ArgumentNullException>(() => ItemSkinDescriptions.Of(catalog, null!));
    }

    [Fact]
    public void Rules_validate_ownership_compatibility_and_visual_paths()
    {
        LegacyItemSkinCatalog catalog = CreateTestCatalog();
        ItemSkinRules rules = new(catalog);
        HashSet<long> owned = [SkinEmpyreanId, SkinCeruleanId];

        Assert.Equal([SkinEmpyreanId, SkinVerdigrisId, SkinGoldenOliveId, SkinCeruleanId], rules.AllSkinAssetIds());
        Assert.Equal([UnlockEmpyreanId, UnlockVerdigrisId, UnlockGoldenOliveId, UnlockCeruleanId], rules.AllUnlockAssetIds());

        Assert.True(rules.CanEquip(Smg01SlotId, SkinEmpyreanId, owned));
        Assert.False(rules.CanEquip(Smg01SlotId, SkinVerdigrisId, owned)); // unowned
        Assert.False(rules.CanEquip(Smg01SlotId, SkinCeruleanId, owned));  // incompatible slot
        Assert.Equal("/Game/Weapons/SMG01/Skins/Empyrean", rules.ResolveWeaponVisuals(SkinEmpyreanId, Smg01Tag));
        Assert.Null(rules.ResolveWeaponVisuals(SkinCeruleanId, Smg01Tag));
    }

    [Fact]
    public void Equip_validates_ownership_and_compatibility_and_displaces_previous()
    {
        LegacyItemSkinCatalog catalog = CreateTestCatalog();
        Assert.True(catalog.TryGetSlotForItemTag(Smg01Tag, out ItemSkinSlotItem? smgSlot));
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

        // Null move, null/multi parent lists, and partial-failure batches are rejected without mutating displaced.
        Assert.Null(branches.Equip(equipped, [null!], displacedBad, out _));
        Assert.Null(branches.Equip(equipped, [new SetItemParents(skin1Instance, null!)], displacedBad, out _));
        Assert.Null(branches.Equip(equipped, [new SetItemParents(skin1Instance, [slotInstance, slotInstance])], displacedBad, out _));
        Assert.Null(branches.Equip(
            equipped,
            [new SetItemParents(skin1Instance, [slotInstance]), new SetItemParents(incompatibleInstance, [slotInstance])],
            displacedBad,
            out bool batchChanged));
        Assert.False(batchChanged);
        Assert.Empty(displacedBad);

        // Null owned set on rules throws ArgumentNullException.
        ItemSkinRules rules = new(catalog);
        Assert.Throws<ArgumentNullException>(() => rules.CanEquip(smgSlot.AssetId, ownedSkin1, null!));
    }

    [Fact]
    public void Inventory_roundtrips_itemSkins_itemSkinUnlocks_equippedItemSkins_as_BsonInt64()
    {
        LegacyItemSkinCatalog catalog = CreateTestCatalog();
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
        LegacyItemSkinCatalog catalog = CreateTestCatalog();
        Assert.True(catalog.TryGetSlotForItemTag(Smg01Tag, out ItemSkinSlotItem? smgSlot));
        Assert.NotNull(smgSlot);

        long expectedSkinId = smgSlot.CompatibleSkinAssetIds[0];
        string[] bobcatTags = ["Online.Release.Base", "ItemSkin.ItemType.SkinnableItem", Smg01Tag];
        IReadOnlyDictionary<long, long> equipped = new Dictionary<long, long> { [smgSlot.AssetId] = expectedSkinId };

        int index = ResolveVisualIndex(catalog, bobcatTags, equipped);

        Assert.Equal(0, index);
        Assert.NotEqual(-1, index);
    }

    [Fact]
    public void WeaponVisualIndex_returns_minus_one_when_unequipped_or_incompatible()
    {
        LegacyItemSkinCatalog catalog = CreateTestCatalog();
        Assert.True(catalog.TryGetSlotForItemTag(Smg01Tag, out ItemSkinSlotItem? smgSlot));
        Assert.NotNull(smgSlot);

        long incompatibleSkinId = catalog.Skins.First(s => !smgSlot.CompatibleSkinAssetIds.Contains(s.AssetId)).AssetId;
        string[] bobcatTags = ["Online.Release.Base", "ItemSkin.ItemType.SkinnableItem", Smg01Tag];

        Assert.Equal(-1, ResolveVisualIndex(catalog, bobcatTags, new Dictionary<long, long>()));
        Assert.Equal(-1, ResolveVisualIndex(catalog, bobcatTags, new Dictionary<long, long> { [smgSlot.AssetId] = incompatibleSkinId }));
    }

    private static int ResolveVisualIndex(LegacyItemSkinCatalog catalog, IReadOnlyList<string> tags, IReadOnlyDictionary<long, long> equipped)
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
