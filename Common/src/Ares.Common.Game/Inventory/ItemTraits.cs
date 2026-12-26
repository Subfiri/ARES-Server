using Ares.Common.GameData;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Common.Game.Inventory;

/// <summary>Seconds a quick-use item takes to put away and to draw.</summary>
/// <param name="UnequipSeconds">Time to put the item away.</param>
/// <param name="EquipSeconds">Time to draw the item.</param>
public sealed record QuickUseTimes(double UnequipSeconds, double EquipSeconds);

/// <summary>Gameplay facts of one supported item, looked up by its usable index.</summary>
/// <param name="UsableIndex">Index of the item in the usable-item catalogue.</param>
public sealed record ItemTraits(int UsableIndex)
{
    /// <summary>Usable index of the ammunition the item loads; null for items without rounds.</summary>
    public int? Ammunition { get; init; }

    /// <summary>
    /// Slots of the item's mod container; null for items without one. The client expects one for every weapon and armor
    /// item, empty when the item has no mod slots.
    /// </summary>
    public int? ModSlotCount { get; init; }

    /// <summary>Gameplay class of the item in a character's hands; null for items a character does not hold.</summary>
    public string? HeldClass { get; init; }

    /// <summary>Draw and put-away times of an item drawn from the quick-use belt; null for other items.</summary>
    public QuickUseTimes? QuickUse { get; init; }

    /// <summary>What a use of the item restores and how the use runs; null for items that do not heal.</summary>
    public HealingItemDefinition? Healing { get; init; }

    /// <summary>The mine a use of the item puts down; null for items that put down none.</summary>
    public JumpMineDefinition? Mine { get; init; }

    /// <summary>The Emperor Beacon a use of the item sets down; null for items that set down none.</summary>
    public EmperorBeaconDefinition? Beacon { get; init; }

    /// <summary>Whether the item is a throwable (<c>Inventory.ItemType.Throwable</c>).</summary>
    public bool IsThrowable { get; init; }

    /// <summary>Technical name of the item, for throwables; null otherwise.</summary>
    public string? TechnicalName { get; init; }

    /// <summary>Asset id of the item, for throwables; 0 otherwise.</summary>
    public long AssetId { get; init; }
}

/// <summary>
/// The traits of every item the servers handle: carried items, hand items, held gadgets, healing items, mines and Emperor Beacons. Built from the game data once
/// at startup and passed to what needs it.
/// </summary>
public sealed class ItemTraitsTable
{
    private readonly Dictionary<int, ItemTraits> _byUsableIndex;

    /// <summary>Builds the traits from loaded game data.</summary>
    /// <param name="data">The game data.</param>
    /// <param name="definitions">The shared item definitions built from the same data.</param>
    public ItemTraitsTable(GameDataSet data, LoadoutDefinitions definitions)
        : this(ItemDataSources.From(data, (definitions ?? throw new ArgumentNullException(nameof(definitions))).Content), definitions)
    {
    }

    internal ItemTraitsTable(ItemDataSources sources, LoadoutDefinitions definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        Dictionary<int, string> heldClasses = new()
        {
            [sources.RaiderTool.UsableIndex] = sources.RaiderTool.ItemClass,
            [sources.Unarmed.UsableIndex] = sources.Unarmed.ItemClass,
            [sources.SnapHook.UsableIndex] = sources.SnapHook.ItemClass,
        };
        Dictionary<int, QuickUseTimes> quickUse = new()
        {
            [sources.SnapHook.UsableIndex] = new QuickUseTimes(sources.SnapHook.UnequipSeconds, sources.SnapHook.EquipSeconds),
        };

        // Healing items, mines, beacons and the Grappling Hook are held and drawn from the belt like the Snap Hook, with their own class and times.
        Dictionary<int, HealingItemDefinition> healing = sources.HealingItems.ToDictionary(item => sources.CatalogueByTechnicalName[item.TechnicalName].UsableIndex);
        Dictionary<int, JumpMineDefinition> mines = sources.JumpMines.ToDictionary(item => sources.CatalogueByTechnicalName[item.TechnicalName].UsableIndex);
        Dictionary<int, EmperorBeaconDefinition> beacons = sources.EmperorBeacons.ToDictionary(item => sources.CatalogueByTechnicalName[item.TechnicalName].UsableIndex);
        foreach (string technicalName in sources.HealingItems.Select(item => item.TechnicalName).Concat(sources.JumpMines.Select(item => item.TechnicalName))
            .Concat(sources.EmperorBeacons.Select(item => item.TechnicalName)).Append(sources.GrapplingHook.TechnicalName))
        {
            ItemDefinition definition = sources.CatalogueByTechnicalName[technicalName];
            heldClasses[definition.UsableIndex] = definition.ItemClass;
            quickUse[definition.UsableIndex] = new QuickUseTimes(definition.UnequipSeconds, definition.EquipSeconds);
        }

        // Throwables and deployables are held and drawn from the belt with their own class and times.
        Dictionary<int, ItemDefinition> throwables = [];
        foreach (ItemDefinition definition in sources.Catalogue)
        {
            bool isThrowable = definition.ItemTypeTags.Contains("Inventory.ItemType.Throwable", StringComparer.Ordinal);
            if (isThrowable)
            {
                throwables[definition.UsableIndex] = definition;
            }

            if ((isThrowable
                    || definition.ItemTypeTags.Contains("Inventory.ItemType.Deployable", StringComparer.Ordinal))
                && !string.IsNullOrEmpty(definition.ItemClass))
            {
                heldClasses[definition.UsableIndex] = definition.ItemClass;
                quickUse[definition.UsableIndex] = new QuickUseTimes(definition.UnequipSeconds, definition.EquipSeconds);
            }
        }

        // Every firearm loads the ammunition item its class names. A firearm of a known kind whose ammunition the inventory
        // state counts is held: it can be drawn and fired.
        Dictionary<int, int> ammunition = [];
        foreach (ItemDefinition item in sources.Catalogue)
        {
            if (sources.FirearmsByClass.GetValueOrDefault(item.ItemClass) is not { AmmoType: { } ammo } firearm)
            {
                continue;
            }

            ammunition[item.UsableIndex] = sources.CatalogueByTechnicalName[ammo].UsableIndex;
            if (FirearmNodes.ByScriptClass.ContainsKey(firearm.ScriptClass) && sources.AmmoTypes.Contains(ammo))
            {
                heldClasses[item.UsableIndex] = item.ItemClass;
            }
        }

        // Carried weapons and armor get a mod container with one slot per mod slot of their definition.
        Dictionary<int, int> modSlots = definitions.CarriedItems
            .Where(item => item.Category is ItemCategory.Launcher or ItemCategory.Rifle or ItemCategory.Armor)
            .ToDictionary(item => item.UsableIndex,
                item => definitions.ByAsset[item.AssetId].SlotConfig is StructuralItemSlots slots ? slots.SlotAssetIds.Count : 0);
        All =
        [
            .. heldClasses.Keys.Union(quickUse.Keys).Union(definitions.CarriedItems.Select(item => item.UsableIndex))
                .Select(index => new ItemTraits(index)
                {
                    Ammunition = ammunition.TryGetValue(index, out int rounds) ? rounds : null,
                    ModSlotCount = modSlots.TryGetValue(index, out int slots) ? slots : null,
                    HeldClass = heldClasses.GetValueOrDefault(index),
                    QuickUse = quickUse.GetValueOrDefault(index),
                    Healing = healing.GetValueOrDefault(index),
                    Mine = mines.GetValueOrDefault(index),
                    Beacon = beacons.GetValueOrDefault(index),
                    IsThrowable = throwables.ContainsKey(index),
                    TechnicalName = throwables.TryGetValue(index, out ItemDefinition? throwable) ? throwable.TechnicalName : null,
                    AssetId = throwables.TryGetValue(index, out ItemDefinition? throwableAsset) ? throwableAsset.AssetId : 0,
                }),
        ];
        _byUsableIndex = All.ToDictionary(traits => traits.UsableIndex);
    }

    /// <summary>
    /// Traits of the handled items: the held items first, in the order the raid exports their classes, then the quick-use
    /// and carried items.
    /// </summary>
    public IReadOnlyList<ItemTraits> All { get; }

    /// <summary>The traits of an item; an item the servers do not handle has none.</summary>
    /// <param name="usableIndex">Index of the item in the usable-item catalogue.</param>
    public ItemTraits Of(int usableIndex) => _byUsableIndex.GetValueOrDefault(usableIndex) ?? new ItemTraits(usableIndex);
}
