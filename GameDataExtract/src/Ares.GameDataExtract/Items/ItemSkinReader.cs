using Ares.Common.GameData;
using Ares.GameDataExtract.Properties;
using Ares.GameDataExtract.Registry;

namespace Ares.GameDataExtract.Items;

/// <summary>An item data asset that takes part in item skins, as read.</summary>
/// <param name="AssetId">Its asset id.</param>
/// <param name="TechnicalName">Its name.</param>
/// <param name="ObjectPath">Its object path, which orders skins.</param>
/// <param name="Tags">Its gameplay tags.</param>
internal sealed record ItemSkinAsset(long AssetId, string TechnicalName, string ObjectPath, IReadOnlyList<string> Tags);

/// <summary>
/// Reads the item skins (<see cref="ItemSkinTable"/>) the way the game's item subsystem registers them: it walks every item
/// data asset outside <c>/Game/Developers</c> by object path descending, takes the item skin assets with an identity tag, and
/// lists each for the items that hold one of its <c>ItemSkin.SkinnableItem.…</c> tags. A stencil and an unlock belong to the
/// skin whose identity tag they share. A slot belongs to the items whose <c>SkinSlot</c> it is and allows the skins that hold
/// its skinnable-item tag.
/// </summary>
internal static class ItemSkinReader
{
    private const string DeveloperFolder = "/Game/Developers";
    private const string BaseScript = "UItemDataAssetBase";
    private const string SkinScript = "UItemSkinAsset";
    private const string SlotScript = "UItemSkinSlotAsset";
    private const string PersistenceMember = "PersistenceDataAsset";
    private const string SlotMember = "SkinSlot";
    private const string IdentityPrefix = "ItemSkin.Identity.";
    private const string SkinnablePrefix = "ItemSkin.SkinnableItem.";
    private const string SkinnableTag = "ItemSkin.ItemType.SkinnableItem";
    private const string RecipeTag = "ItemSkin.ItemType.Recipe";
    private const string UnlockTag = "ItemSkin.ItemType.Unlock";

    /// <summary>Reads the skins and slots.</summary>
    /// <param name="sources">The game's assets.</param>
    /// <param name="items">The usable-item catalogue.</param>
    /// <exception cref="InvalidDataException">An asset does not decode, or the assets break a rule of <see cref="Build"/>.</exception>
    public static ItemSkinTable Read(ItemSources sources, IReadOnlyList<ItemAsset> items)
    {
        if (sources.Layouts.ReflectedChain("UItemDataAsset", out _).All(member => member.Name != SlotMember))
        {
            throw new InvalidDataException($"The script class chain of UItemDataAsset has no member {SlotMember}");
        }

        List<ItemSkinAsset> skins = [];
        List<(string Package, ItemSkinAsset Asset)> slots = [];
        List<ItemSkinAsset> others = [];
        HashSet<string> known = [.. items.Select(item => item.Asset.PackageName)];
        Dictionary<string, string?> scripts = sources.Registry.Assets.Select(asset => asset.ClassPath).Distinct(StringComparer.Ordinal)
            .ToDictionary(classPath => classPath, classPath => ScriptOf(sources, classPath), StringComparer.Ordinal);
        foreach (RegistryAsset asset in sources.Registry.Assets)
        {
            if (scripts[asset.ClassPath] is not { } script || known.Contains(asset.PackageName)
                || asset.ObjectPath.StartsWith(DeveloperFolder, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            PropertyBag values = sources.ReadMainExport(asset);
            string[] tags = values.Get<string[]>("Tags", []);
            if (script == BaseScript && !tags.Contains(UnlockTag))
            {
                continue;
            }

            long assetId = values.Get("bOverrideItemAssetId", false) ? values.Get("OverrideItemAssetId", 0L)
                : values.Contains(PersistenceMember) ? sources.PersistenceId(sources.Package(asset), values) : 0;
            ItemSkinAsset read = new(assetId, asset.AssetName, asset.ObjectPath, tags);
            switch (script)
            {
                case SkinScript:
                    skins.Add(read);
                    break;
                case SlotScript:
                    slots.Add((asset.PackageName, read));
                    break;
                default:
                    others.Add(read);
                    break;
            }
        }

        others.AddRange(items.Where(item => item.Row.Tags.Contains(RecipeTag))
            .Select(item => new ItemSkinAsset(item.Row.AssetId, item.Row.TechnicalName, item.Row.DataAsset, item.Row.Tags)));
        ILookup<string, string> wearers = items.Where(item => !item.Values.Get(SlotMember, new ObjectReference(0)).IsNull)
            .ToLookup(item => ItemSources.ImportedPackage(item.Package, item.Values.Get<ObjectReference>(SlotMember)), item => item.Row.TechnicalName, StringComparer.Ordinal);
        if (wearers.FirstOrDefault(slot => slots.All(read => read.Package != slot.Key)) is { } unknown)
        {
            throw new InvalidDataException($"{unknown.First()}: {SlotMember} names {unknown.Key}, which is not a skin slot");
        }

        return Build(skins, [.. slots.Select(slot => (slot.Asset, wearers[slot.Package].ToArray()))], others,
            [.. items.Where(item => item.Row.Tags.Contains(SkinnableTag)).Select(item => (item.Row.TechnicalName, item.Row.Tags))]);
    }

    /// <summary>Orders the skins as the game registers them and joins them with their stencils, unlocks, items and slots.</summary>
    /// <param name="skins">The skin assets.</param>
    /// <param name="slots">The slot assets, each with the names of the items it belongs to, by usable index.</param>
    /// <param name="learned">The stencils and unlocks.</param>
    /// <param name="skinnable">The names and tags of the items that can wear skins, by usable index.</param>
    /// <exception cref="InvalidDataException">
    /// A skin or slot has no asset id, a skin has no identity, two skins share an id, or two stencils or two unlocks share an identity.
    /// </exception>
    internal static ItemSkinTable Build(IReadOnlyCollection<ItemSkinAsset> skins, IReadOnlyCollection<(ItemSkinAsset Slot, string[] Items)> slots,
        IReadOnlyCollection<ItemSkinAsset> learned, IReadOnlyList<(string TechnicalName, IReadOnlyList<string> Tags)> skinnable)
    {
        Dictionary<string, long> recipes = ByIdentity(learned, RecipeTag);
        Dictionary<string, long> unlocks = ByIdentity(learned, UnlockTag);
        (ItemSkin Skin, string[] Wearers)[] read =
        [
            .. skins.OrderByDescending(skin => skin.ObjectPath, StringComparer.Ordinal).Select(skin =>
            {
                string identity = Identity(skin);
                string[] wearers = [.. skin.Tags.Where(tag => tag.StartsWith(SkinnablePrefix, StringComparison.Ordinal))];
                return (new ItemSkin(Id(skin), skin.TechnicalName, skin.ObjectPath, identity,
                    recipes.TryGetValue(identity, out long recipe) ? recipe : null, unlocks.TryGetValue(identity, out long unlock) ? unlock : null,
                    [.. skinnable.Where(item => item.Tags.Any(wearers.Contains)).Select(item => item.TechnicalName)]), wearers);
            }),
        ];
        if (read.GroupBy(entry => entry.Skin.AssetId).FirstOrDefault(group => group.Skip(1).Any()) is { } shared)
        {
            throw new InvalidDataException($"The item skins {string.Join(" and ", shared.Select(entry => entry.Skin.TechnicalName))} share asset id {shared.Key}");
        }

        return new ItemSkinTable([.. read.Select(entry => entry.Skin)],
        [
            .. slots.OrderBy(slot => slot.Slot.TechnicalName, StringComparer.Ordinal).Select(slot => new ItemSkinSlot(Id(slot.Slot), slot.Slot.TechnicalName, slot.Slot.ObjectPath,
                [.. read.Where(entry => entry.Wearers.Any(slot.Slot.Tags.Contains)).Select(entry => entry.Skin.AssetId)], slot.Items)),
        ]);
    }

    // The most derived script class of interest an asset class is or derives from: a skin, a slot, or any other item data asset.
    private static string? ScriptOf(ItemSources sources, string classPath) => sources.Layouts.NameOf(classPath, "U") is { } name
        ? new[] { SkinScript, SlotScript, BaseScript }.FirstOrDefault(script => sources.Derives(name, script)) : null;

    private static Dictionary<string, long> ByIdentity(IEnumerable<ItemSkinAsset> assets, string type)
    {
        Dictionary<string, long> result = new(StringComparer.Ordinal);
        foreach (ItemSkinAsset asset in assets.Where(asset => asset.Tags.Contains(type)))
        {
            if (!result.TryAdd(Identity(asset), Id(asset)))
            {
                throw new InvalidDataException($"{asset.TechnicalName}: another {type} has the identity {Identity(asset)}");
            }
        }

        return result;
    }

    private static string Identity(ItemSkinAsset asset) =>
        asset.Tags.FirstOrDefault(tag => tag.StartsWith(IdentityPrefix, StringComparison.Ordinal))?[IdentityPrefix.Length..]
        ?? throw new InvalidDataException($"{asset.TechnicalName} has no {IdentityPrefix} tag");

    private static long Id(ItemSkinAsset asset) => asset.AssetId != 0 ? asset.AssetId : throw new InvalidDataException($"{asset.TechnicalName} has no asset id");
}
