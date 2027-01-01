using Ares.Common.GameData;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.GameDataExtract.Registry;

namespace Ares.GameDataExtract.Characters;

/// <summary>An asset of the character expression tree, as read.</summary>
/// <param name="AssetId">Its asset id.</param>
/// <param name="TechnicalName">Its name.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Tags">Its gameplay tags.</param>
/// <param name="Slots">Asset ids of the slots it has, in order: a root's wheel slots or a wheel's action slots.</param>
/// <param name="DefaultChild">Asset id of the item a slot holds by default; null for none.</param>
/// <param name="Allowed">Which items a slot can hold, by their tags; null for an item that is not a slot.</param>
internal sealed record ExpressionAsset(
    long AssetId,
    string TechnicalName,
    ExpressionItemKind Kind,
    IReadOnlyList<string> Tags,
    IReadOnlyList<long> Slots,
    long? DefaultChild,
    GameplayTagQuery? Allowed);

/// <summary>Reads the items of the character expression tree (<see cref="ExpressionItem"/>): every asset of its four script classes.</summary>
internal static class ExpressionReader
{
    private const string PersistenceMember = "PersistenceDataAsset";
    private const string ActionSlotsMember = "EmoteSlots";

    private static readonly (string Script, ExpressionItemKind Kind)[] s_kinds =
    [
        ("UCharacterExpressionTreeRootItem", ExpressionItemKind.Root),
        ("UCharacterExpressionWheelSlotDataAsset", ExpressionItemKind.WheelSlot),
        ("UCharacterExpressionWheelDataAsset", ExpressionItemKind.Wheel),
        ("UCharacterExpressionActionSlotDataAsset", ExpressionItemKind.ActionSlot),
    ];

    private static readonly string[] s_wheelSlotMembers = ["CharacterExpressionWheelSlotAsset_01", "CharacterExpressionWheelSlotAsset_02"];

    /// <summary>Reads the items, by technical name.</summary>
    /// <param name="sources">The game's assets.</param>
    /// <param name="emotes">The game's emotes, by technical name.</param>
    /// <param name="emotesByPackage">Their asset ids by package.</param>
    /// <exception cref="InvalidDataException">
    /// An asset does not decode, has no asset id, or names an item that is neither an emote nor of the tree.
    /// </exception>
    public static IReadOnlyList<ExpressionItem> Read(ItemSources sources, IReadOnlyList<EmoteDefinition> emotes, IReadOnlyDictionary<string, long> emotesByPackage)
    {
        List<(ExpressionItemKind Kind, long AssetId, string Name, CookedPackage Package, PropertyBag Values)> read = [];
        Dictionary<string, long> byPackage = new(emotesByPackage, StringComparer.Ordinal);
        foreach ((string script, ExpressionItemKind kind) in s_kinds)
        {
            HashSet<string> classes = EmoteReader.ClassesOf(sources, script);
            foreach (RegistryAsset asset in sources.Registry.Assets.Where(asset => classes.Contains(asset.ClassPath)))
            {
                CookedPackage package = sources.Package(asset);
                PropertyBag values = sources.ReadMainExport(asset);
                long assetId = values.Get("bOverrideItemAssetId", false) ? values.Get("OverrideItemAssetId", 0L)
                    : values.Contains(PersistenceMember) ? sources.PersistenceId(package, values) : 0;
                read.Add((kind, assetId, asset.AssetName, package, values));
                byPackage[asset.PackageName] = assetId;
            }
        }

        return Build(emotes,
        [
            .. read.Select(item =>
            {
                (ObjectReference[] slots, string? defaultMember, string? queryMember) = item.Kind switch
                {
                    ExpressionItemKind.Root => ([.. s_wheelSlotMembers.Select(item.Values.Get<ObjectReference>)], null, null),
                    ExpressionItemKind.Wheel => ([.. item.Values.Get<object[]>(ActionSlotsMember).Cast<ObjectReference>()], null, null),
                    ExpressionItemKind.WheelSlot => (Array.Empty<ObjectReference>(), "DefaultItem", "AllowedItemsQuery"),
                    _ => ([], "DefaultExpression", "AllowedEmotesQuery"),
                };
                return new ExpressionAsset(item.AssetId, item.Name, item.Kind, item.Values.Get<string[]>("Tags", []), [.. slots.Select(slot => AssetId(item.Package, slot))],
                    defaultMember is not null && item.Values.Get(defaultMember, new ObjectReference(0)) is { IsNull: false } child ? AssetId(item.Package, child) : null,
                    queryMember is null ? null : GameplayTagQuery.Of(item.Values.Get<PropertyBag>(queryMember)));
            }),
        ]);

        long AssetId(CookedPackage package, ObjectReference reference)
        {
            string named = ItemSources.ImportedPackage(package, reference);
            return byPackage.TryGetValue(named, out long assetId) ? assetId
                : throw new InvalidDataException($"{package.Name} names {named}, which is neither an emote nor of the expression tree");
        }
    }

    /// <summary>
    /// Orders the items by technical name and lists what each slot can hold: the wheels, or the emotes, whose tags its query matches.
    /// </summary>
    /// <param name="emotes">The game's emotes, by technical name.</param>
    /// <param name="assets">The assets of the tree.</param>
    /// <exception cref="InvalidDataException">An asset has no asset id, or the tree has not one root.</exception>
    internal static IReadOnlyList<ExpressionItem> Build(IReadOnlyList<EmoteDefinition> emotes, IReadOnlyCollection<ExpressionAsset> assets)
    {
        if (assets.FirstOrDefault(asset => asset.AssetId == 0) is { } unnamed)
        {
            throw new InvalidDataException($"{unnamed.TechnicalName} has no asset id");
        }

        int roots = assets.Count(asset => asset.Kind == ExpressionItemKind.Root);
        if (roots != 1)
        {
            throw new InvalidDataException($"The emote wheel has {roots} root items instead of one");
        }

        ExpressionAsset[] ordered = [.. assets.OrderBy(asset => asset.TechnicalName, StringComparer.Ordinal)];
        return
        [
            .. ordered.Select(asset => new ExpressionItem(asset.AssetId, asset.TechnicalName, asset.Kind, asset.Tags, (asset.Kind, asset.Allowed) switch
            {
                (ExpressionItemKind.WheelSlot, { } allowed) =>
                    [.. ordered.Where(wheel => wheel.Kind == ExpressionItemKind.Wheel && allowed.Matches(wheel.Tags)).Select(wheel => wheel.AssetId)],
                (ExpressionItemKind.ActionSlot, { } allowed) => [.. emotes.Where(emote => allowed.Matches(emote.Tags)).Select(emote => emote.AssetId)],
                _ => asset.Slots,
            }, asset.DefaultChild)),
        ];
    }
}
