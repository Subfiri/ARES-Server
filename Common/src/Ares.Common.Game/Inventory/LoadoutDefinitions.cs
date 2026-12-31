using Ares.Common.GameData;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Inventory;

namespace Ares.Common.Game.Inventory;

/// <summary>
/// Shared item definitions and the inventory frame selected by an equipped augment, built from the game data once at
/// startup and passed to what needs it.
/// </summary>
public sealed class LoadoutDefinitions
{
    private readonly IReadOnlyDictionary<long, ItemDefinition> _catalogue;
    private readonly IReadOnlyDictionary<long, long> _augmentFrames;
    private readonly IReadOnlyDictionary<long, double> _augmentMaxWeights;
    private readonly IReadOnlyDictionary<long, long> _augmentBranches;
    private readonly HashSet<long> _carried;

    /// <summary>Builds the definitions from loaded game data and the server's backend item content.</summary>
    /// <param name="data">The game data.</param>
    /// <param name="content">The backend item content.</param>
    public LoadoutDefinitions(GameDataSet data, BackendItemContent content)
        : this(ItemDataSources.From(data, content))
    {
    }

    internal LoadoutDefinitions(ItemDataSources sources)
    {
        _catalogue = sources.CatalogueByAssetId;
        _augmentFrames = sources.AugmentFrames;
        _augmentMaxWeights = sources.AugmentMaxWeights;
        _augmentBranches = sources.AugmentBranches;
        AugmentSlotAssetId = sources.AugmentSlotAssetId;
        Content = sources.Content;
        Skins = sources.Skins;
        IReadOnlyDictionary<long, long> qualityLevels = sources.Content.QualityLevels;

        // Catalogue items served with a plain menu description: items without child slots, outside the categories with
        // gameplay of their own (weapons, shields, augments, hand items, currencies, outpost stations, progress counters).
        ItemDefinition[] described =
        [
            .. sources.Catalogue.Where(item => item is { HasChildSlots: false, Category: not (ItemCategory.Launcher or ItemCategory.Rifle or ItemCategory.Armor
                or ItemCategory.Augment or ItemCategory.MeleeWeapon or ItemCategory.Unarmed or ItemCategory.Currency or ItemCategory.Generator
                or ItemCategory.MetaItem) }),
        ];

        // Augments without a loadout frame of the menu tables: served and held as plain items, but never equipped.
        ItemDefinition[] heldAugments =
        [
            .. sources.Catalogue.Where(item => item is { HasChildSlots: false, Category: ItemCategory.Augment } && !sources.AugmentFrames.ContainsKey(item.AssetId)),
        ];

        // Augments the menu tables serve with a frame: their descriptions come from the menu, their names from here.
        ItemDefinition[] equippedAugments =
        [
            .. sources.Catalogue.Where(item => item.Category == ItemCategory.Augment && sources.AugmentFrames.ContainsKey(item.AssetId)),
        ];

        // Currencies the content adds to the menu tables' own: owned in the wallet, never carried.
        ItemDefinition[] currencies = [.. sources.Content.Currencies.Select(name => sources.CatalogueByTechnicalName[name])];
        if (currencies.FirstOrDefault(item => item.Category != ItemCategory.Currency) is { } other)
        {
            throw new InvalidDataException($"{other.TechnicalName} is not a currency");
        }

        ItemDescription[] definitions =
        [
            .. sources.MenuDefinitions,
            .. described.Concat(heldAugments).Concat(currencies).ExceptBy(sources.MenuDefinitions.Select(definition => definition.GameAssetId), item => item.AssetId)
                .Select(item => Description(item, qualityLevels.GetValueOrDefault(item.AssetId))),
        ];
        _carried =
        [
            .. described.Select(item => item.AssetId), .. sources.Equipment.Select(row => row.Description.GameAssetId), .. sources.AugmentFrames.Keys,
            .. heldAugments.Select(item => item.AssetId),
        ];
        HashSet<long> served = [.. definitions.Select(definition => definition.GameAssetId)];
        All =
        [
            .. definitions.Select(definition => ItemSkinDescriptions.WithSlot(Skins, definition) with
            {
                Scrap = ItemRewardPackages.Scrap(sources.ScrapValues.GetValueOrDefault(definition.GameAssetId), sources.CoinsAssetId),
                Recycle = sources.Content.RecycleOutputs.TryGetValue(definition.GameAssetId, out IReadOnlyList<ItemAssetAmount>? outputs)
                    && outputs.All(item => served.Contains(item.GameAssetId))
                    ? ItemRewardPackages.Recycle(outputs) : null,
            }),
            .. ItemSkinDescriptions.Of(Skins),
        ];
        ByAsset = All.ToDictionary(item => item.GameAssetId);
        AssetIds = ItemTechnicalNames.All.Select(name => KeyValuePair.Create(name, sources.CatalogueByTechnicalName[name].AssetId))
            .Concat(described.Concat(heldAugments).Concat(equippedAugments).Concat(currencies).Select(item => KeyValuePair.Create(item.TechnicalName, item.AssetId)))
            .Concat(sources.Equipment.Select(row => KeyValuePair.Create(row.TechnicalName, row.Description.GameAssetId)))
            .DistinctBy(pair => pair.Key, StringComparer.Ordinal)
            .ToDictionary(StringComparer.Ordinal);
        CarriedItems = [.. _carried.Select(asset => _catalogue[asset]).Distinct().OrderBy(item => item.UsableIndex)];
        PlainItems = [.. described.OrderBy(item => item.UsableIndex)];
        LootItems = [.. PlainItems.Where(item => ItemSupport.IsLoot(item.TechnicalName))];
        ContainerItems =
        [
            .. CarriedItems.Where(item => LootItems.Contains(item) || item.Category is ItemCategory.Launcher or ItemCategory.Rifle or ItemCategory.Armor),
        ];
    }

    /// <summary>
    /// The served item definitions, each with its sell value when it has one, and its recycle package when it has one
    /// and every recycled item is served.
    /// </summary>
    public IReadOnlyList<ItemDescription> All { get; }

    /// <summary>The served item definitions by asset id.</summary>
    public IReadOnlyDictionary<long, ItemDescription> ByAsset { get; }

    /// <summary>Asset ids of the supported items, by technical name.</summary>
    public IReadOnlyDictionary<string, long> AssetIds { get; }

    /// <summary>Asset id of the loadout's augment slot.</summary>
    public long AugmentSlotAssetId { get; }

    /// <summary>Asset id of the loadout root that holds the selected frame.</summary>
    public long FrameSlotAssetId => Content.FrameSlotAssetId;

    /// <summary>Asset id of the frame selected without an augment.</summary>
    public long StandardFrameAssetId => Content.StandardFrameAssetId;

    /// <summary>The skins of items and the slots that hold them.</summary>
    public ItemSkinCatalog Skins { get; }

    /// <summary>The backend item content the definitions were built from.</summary>
    internal BackendItemContent Content { get; }

    /// <summary>The catalogue items players can carry in a raid, by usable index.</summary>
    public IReadOnlyList<ItemDefinition> CarriedItems { get; }

    /// <summary>
    /// The carried items without gameplay of their own (no child slots, no weapon, shield or augment), by usable index:
    /// any slot, a loot container included, holds them as plain stacks.
    /// </summary>
    public IReadOnlyList<ItemDefinition> PlainItems { get; }

    /// <summary>
    /// The plain items loot may give (<see cref="ItemSupport"/>), by usable index: the items loot rolls draw from.
    /// </summary>
    public IReadOnlyList<ItemDefinition> LootItems { get; }

    /// <summary>
    /// The carried items loot rules may put in a world loot container, by usable index: the loot items, and the weapons
    /// and armor, which get their mod container when a player opens the container.
    /// </summary>
    public IReadOnlyList<ItemDefinition> ContainerItems { get; }

    /// <summary>Selects the standard frame when empty, or the supported augment's frame.</summary>
    public long FrameAssetId(long? augmentAssetId) => augmentAssetId is null ? StandardFrameAssetId
        : _augmentFrames.TryGetValue(augmentAssetId.Value, out long frame) ? frame
        : throw new InvalidDataException("Unsupported augment");

    /// <summary>The carrying limit applied by loadout initialization, including the unaugmented fallback.</summary>
    public double MaximumWeight(long? augmentAssetId) => augmentAssetId is null ? ItemDataRules.DefaultMaxLoadoutWeight
        : _augmentMaxWeights.TryGetValue(augmentAssetId.Value, out double weight) ? weight
        : throw new InvalidDataException("Unsupported augment");

    /// <summary>
    /// The mod slots of a weapon or shield, in order: its layout without its skin slot, which comes after them
    /// (<see cref="SkinSlot"/>). Empty for any other item.
    /// </summary>
    public IReadOnlyList<long> ModSlots(long assetId)
    {
        IReadOnlyList<long> slots = ByAsset[assetId].SlotConfig is StructuralItemSlots layout ? layout.SlotAssetIds : [];
        return SkinSlot(assetId) is null ? slots : [.. slots.SkipLast(1)];
    }

    /// <summary>The slot that holds the skin of an item, or null when the item cannot wear one.</summary>
    public long? SkinSlot(long assetId) => Skins.SlotOf(assetId)?.AssetId;

    /// <summary>Unit weight of a supported carried item.</summary>
    public double ItemWeight(long assetId) => CarriedItem(assetId).Weight;

    /// <summary>Maps a frame-specific branch to its standard equipment location.</summary>
    public long StandardBranch(long branchAssetId) => _augmentBranches.GetValueOrDefault(branchAssetId, branchAssetId);

    /// <summary>Finds an equipment branch in the selected frame.</summary>
    public long Branch(long frameAssetId, long standardBranchAssetId) => TryBranch(frameAssetId, standardBranchAssetId)
        ?? throw new InvalidDataException("The loadout frame has no such equipment branch");

    /// <summary>
    /// Finds an equipment branch in a frame, or null when the frame has no such place: the Free Loadout frame has no
    /// safe pocket, and only the tiers above 1 have the Auxiliary grenade slot.
    /// </summary>
    public long? TryBranch(long frameAssetId, long standardBranchAssetId) => FrameSlots(frameAssetId).SlotAssetIds
        .Where(branch => StandardBranch(branch) == standardBranchAssetId).Select(branch => (long?)branch).SingleOrDefault();

    /// <summary>Slots of a frame's equipment branch; zero when the frame has no such place.</summary>
    public int ContainerSlots(long frameAssetId, long standardBranchAssetId) => TryBranch(frameAssetId, standardBranchAssetId) is { } branch
        ? checked((int)BranchContainer(frameAssetId, branch).NumberOfSlots)
        : 0;

    /// <summary>
    /// The places of a frame the standard loadout has none of, in frame order: the Auxiliary grenade slot of the augment
    /// tiers above 1. Each is its own branch (<see cref="StandardBranch"/>), and no equipment maps to it.
    /// </summary>
    public IReadOnlyList<long> ExtraBranches(long frameAssetId)
    {
        long[] standard = [.. FrameSlots(StandardFrameAssetId).SlotAssetIds];
        return [.. FrameSlots(frameAssetId).SlotAssetIds.Where(branch => !standard.Contains(StandardBranch(branch)))];
    }

    /// <summary>Returns the content-slot layout of a frame's equipment branch.</summary>
    public ItemSlotArray Container(long frameAssetId, long standardBranchAssetId)
    {
        long branch = Branch(frameAssetId, standardBranchAssetId);
        return BranchContainer(frameAssetId, branch);
    }

    /// <summary>Resolves a supported carried item to the game's usable-item catalogue.</summary>
    public int UsableIndex(long assetId) => CarriedItem(assetId).UsableIndex;

    /// <summary>Whether players can carry the item in a raid.</summary>
    public bool SupportsCarriedItem(long assetId) => _carried.Contains(assetId);

    /// <summary>Whether a loadout may equip the augment.</summary>
    public bool SupportsAugment(long assetId) => _augmentFrames.ContainsKey(assetId);

    /// <summary>The loadout frames of the supported augments, in augment order.</summary>
    public IEnumerable<long> AugmentFrames => _augmentFrames.Values;

    private StructuralItemSlots FrameSlots(long frameAssetId) =>
        ByAsset.TryGetValue(frameAssetId, out ItemDescription? frame) && frame.SlotConfig is StructuralItemSlots slots
            ? slots
            : throw new InvalidDataException($"Unknown or invalid loadout frame {frameAssetId}");

    private ItemSlotArray BranchContainer(long frameAssetId, long branchAssetId)
    {
        if (!ByAsset.TryGetValue(branchAssetId, out ItemDescription? branch)
            || branch.SlotConfig is not SingleItemSlot single
            || !ByAsset.TryGetValue(single.DefaultSlotAssetId, out ItemDescription? container)
            || container.SlotConfig is not ItemSlotArray array)
        {
            throw new InvalidDataException($"Equipment branch {branchAssetId} on loadout frame {frameAssetId} has no slot array");
        }

        return array;
    }

    private ItemDefinition CarriedItem(long assetId) => SupportsCarriedItem(assetId) ? _catalogue[assetId]
        : throw new InvalidDataException("Unsupported carried inventory item");

    // The menu description of a catalogue item without child slots.
    private static ItemDescription Description(ItemDefinition item, long qualityLevel) => new(item.AssetId, item.ItemType, item.MaxStack, item.Stackable,
        item.Unique, [.. item.DescriptionTags], [])
    {
        BaseGameAssetId = item.BaseAssetId,
        QualityLevel = qualityLevel,
        SlotConfig = new NoItemSlots(),
    };
}
