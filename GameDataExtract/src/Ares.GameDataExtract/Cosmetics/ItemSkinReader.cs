using System.Collections.Immutable;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Properties;
using Ares.GameDataExtract.Registry;
using Ares.GameDataExtract.Scripts;
using Ares.Structs.Game.Cosmetics;

namespace Ares.GameDataExtract.Cosmetics;

/// <summary>
/// Reads weapon/item skins (<c>/Script/Angelscript.ItemSkinAsset</c>), skin slots
/// (<c>/Script/Angelscript.ItemSkinSlotAsset</c>), recipes (<c>DA_Item_Recipe_ItemSkin_*</c>),
/// unlocks (<c>DA_Persistence_Unlock_ItemSkin_*</c>), and UI metadata (<c>UIItemSkinMetaDataItem</c>)
/// outside <c>/Game/Developers</c>.
/// </summary>
internal static class ItemSkinReader
{
    private const string DeveloperFolder = "/Game/Developers";
    private const string ItemSkinClass = ScriptLayouts.ScriptPackage + "ItemSkinAsset";
    private const string ItemSkinSlotClass = ScriptLayouts.ScriptPackage + "ItemSkinSlotAsset";
    private const string PersistenceMember = "PersistenceDataAsset";
    private const string TagsMember = "Tags";
    private const string DevAvailabilityMember = "DevelopmentAvailability";

    public static (
        ImmutableArray<ItemSkinItem> Skins,
        ImmutableArray<ItemSkinSlotItem> Slots) Read(ItemSources sources)
    {
        ImmutableArray<ItemSkinItem>.Builder skins = ImmutableArray.CreateBuilder<ItemSkinItem>();
        ImmutableArray<ItemSkinSlotItem>.Builder slots = ImmutableArray.CreateBuilder<ItemSkinSlotItem>();
        Dictionary<string, List<long>> skinIdsByItemTag = new(StringComparer.Ordinal);

        foreach (RegistryAsset asset in sources.Registry.Assets)
        {
            if (asset.ObjectPath.StartsWith(DeveloperFolder, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (string.Equals(asset.ClassPath, ItemSkinClass, StringComparison.Ordinal))
            {
                PropertyBag values = sources.ReadMainExport(asset);
                if (!values.Contains(PersistenceMember))
                {
                    continue;
                }

                long assetId = sources.PersistenceId(sources.Package(asset), values);
                if (assetId == 0)
                {
                    continue;
                }

                string[] tags = values.Get(TagsMember, Array.Empty<string>());
                string identityTag = tags.FirstOrDefault(t => t.StartsWith("ItemSkin.Identity.", StringComparison.Ordinal)) ?? "";
                string releaseTag = tags.FirstOrDefault(t => t.StartsWith("Online.Release.", StringComparison.Ordinal)) ?? "";
                int devAvail = values.Get(DevAvailabilityMember, 0);
                Dictionary<string, string> skinnable = new(StringComparer.Ordinal);

                // Parse SkinnableItemTagToVisualAssetLookup pairs (TagName -> soft object path)
                foreach (string tag in tags.Where(t => t.StartsWith("ItemSkin.SkinnableItem.", StringComparison.Ordinal)))
                {
                    if (!skinIdsByItemTag.TryGetValue(tag, out List<long>? list))
                    {
                        list = [];
                        skinIdsByItemTag[tag] = list;
                    }
                    if (!list.Contains(assetId))
                    {
                        list.Add(assetId);
                    }
                }

                skins.Add(new ItemSkinItem(
                    AssetId: assetId,
                    TechnicalName: asset.AssetName,
                    IdentifierTag: $"Online.Item.ItemSkin.{asset.AssetName.Replace("DA_ItemSkin_", "", StringComparison.Ordinal)}",
                    IdentityTag: identityTag,
                    ReleaseTag: releaseTag,
                    DevelopmentAvailability: devAvail,
                    IconMaterial: "",
                    DisplayName: "",
                    RecipeAssetId: null,
                    UnlockAssetId: null,
                    SkinnableItems: skinnable,
                    Tags: tags,
                    PackagePath: asset.PackageName));
            }
        }

        foreach (RegistryAsset asset in sources.Registry.Assets)
        {
            if (asset.ObjectPath.StartsWith(DeveloperFolder, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(asset.ClassPath, ItemSkinSlotClass, StringComparison.Ordinal))
            {
                continue;
            }

            PropertyBag values = sources.ReadMainExport(asset);
            if (!values.Contains(PersistenceMember))
            {
                continue;
            }

            long assetId = sources.PersistenceId(sources.Package(asset), values);
            if (assetId == 0)
            {
                continue;
            }

            string[] tags = values.Get(TagsMember, Array.Empty<string>());
            string itemTag = tags.FirstOrDefault(t => t.StartsWith("ItemSkin.SkinnableItem.", StringComparison.Ordinal)) ?? "";
            string releaseTag = tags.FirstOrDefault(t => t.StartsWith("Online.Release.", StringComparison.Ordinal)) ?? "";
            int devAvail = values.Get(DevAvailabilityMember, 0);
            IReadOnlyList<long> compat = skinIdsByItemTag.TryGetValue(itemTag, out List<long>? list)
                ? [.. list.Order()]
                : [];

            slots.Add(new ItemSkinSlotItem(
                AssetId: assetId,
                TechnicalName: asset.AssetName,
                IdentifierTag: $"Online.Item.ItemSkinSlot.{asset.AssetName.Replace("DA_ItemSkinSlot_", "", StringComparison.Ordinal)}",
                SkinnableItemTag: itemTag,
                ReleaseTag: releaseTag,
                DevelopmentAvailability: devAvail,
                CompatibleSkinAssetIds: compat,
                Tags: tags,
                PackagePath: asset.PackageName));
        }

        return (
            skins.OrderBy(s => s.TechnicalName, StringComparer.Ordinal).ToImmutableArray(),
            slots.OrderBy(s => s.TechnicalName, StringComparer.Ordinal).ToImmutableArray());
    }
}
