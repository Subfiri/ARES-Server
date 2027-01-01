using Ares.Common.GameData;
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

    /// <summary>The barricade a use of the item puts down; null for items that put down none.</summary>
    public BarricadeDefinition? Barricade { get; init; }

    /// <summary>The zipline a use of the item puts up; null for items that put up none.</summary>
    public DeployableZiplineDefinition? Zipline { get; init; }

    /// <summary>What else a use of the item puts down (a trap, a flag, a box of fireworks); null for items that put down none of these.</summary>
    public DeployableTrapDefinition? Trap { get; init; }

    /// <summary>The throwable that <see cref="Trap"/> lets out when it goes off; null for one that lets out none.</summary>
    public ThrowableDefinition? TrapGrenade { get; init; }

    /// <summary>What a use of the item bars a door with; null for items that bar none.</summary>
    public DoorBlockerDefinition? DoorBlocker { get; init; }

    /// <summary>The throwable a use of the item throws; null for items that throw none.</summary>
    public ThrowableDefinition? Throwable { get; init; }

    /// <summary>The Emperor Beacon a use of the item sets down; null for items that set down none.</summary>
    public EmperorBeaconDefinition? Beacon { get; init; }

    /// <summary>The metal detector the item is; null for other items.</summary>
    public MetalDetector? Detector { get; init; }

    /// <summary>The camera the item is; null for other items.</summary>
    public CameraItemDefinition? Camera { get; init; }

    /// <summary>The Powered Descender the item is, with its thrust; null for other items.</summary>
    public GadgetItemDefinition? Descender { get; init; }

    /// <summary>The spray that heals the item is; null for other items.</summary>
    public HealthSprayDefinition? Spray { get; init; }

    /// <summary>The spray that burns the item is; null for other items.</summary>
    public FlameSprayDefinition? Flame { get; init; }
}

/// <summary>
/// The traits of every item the servers handle: carried items, hand items, held gadgets, healing items, mines, Emperor Beacons, metal detectors, cameras, Powered Descenders and sprays. Built from the game data once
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

        // Healing items, mines, barricades, ziplines, beacons, metal detectors, cameras, descenders and the Grappling Hook are held and drawn from the belt like the Snap Hook, with their own class and times.
        Dictionary<int, HealingItemDefinition> healing = sources.HealingItems.ToDictionary(item => sources.CatalogueByTechnicalName[item.TechnicalName].UsableIndex);
        Dictionary<int, JumpMineDefinition> mines = sources.JumpMines.ToDictionary(item => sources.CatalogueByTechnicalName[item.TechnicalName].UsableIndex);
        Dictionary<int, BarricadeDefinition> barricades = sources.Barricades.ToDictionary(item => sources.CatalogueByTechnicalName[item.TechnicalName].UsableIndex);
        Dictionary<int, DeployableZiplineDefinition> ziplines = sources.DeployableZiplines.ToDictionary(item => sources.CatalogueByTechnicalName[item.TechnicalName].UsableIndex);
        Dictionary<int, DeployableTrapDefinition> traps = sources.DeployableTraps.ToDictionary(item => sources.CatalogueByTechnicalName[item.TechnicalName].UsableIndex);
        Dictionary<int, DoorBlockerDefinition> doorBlockers = sources.DoorBlockers.ToDictionary(item => sources.CatalogueByTechnicalName[item.TechnicalName].UsableIndex);
        Dictionary<int, ThrowableDefinition> throwables = sources.Throwables
            .Where(item => sources.CatalogueByTechnicalName.ContainsKey(item.TechnicalName))
            .ToDictionary(item => sources.CatalogueByTechnicalName[item.TechnicalName].UsableIndex);
        Dictionary<int, EmperorBeaconDefinition> beacons = sources.EmperorBeacons.ToDictionary(item => sources.CatalogueByTechnicalName[item.TechnicalName].UsableIndex);
        Dictionary<int, MetalDetector> detectors = sources.MetalDetectors.ToDictionary(item => sources.CatalogueByTechnicalName[item.TechnicalName].UsableIndex);
        Dictionary<int, CameraItemDefinition> cameras = sources.Cameras.ToDictionary(item => sources.CatalogueByTechnicalName[item.TechnicalName].UsableIndex);
        Dictionary<int, GadgetItemDefinition> descenders = sources.Descenders.ToDictionary(item => sources.CatalogueByTechnicalName[item.TechnicalName].UsableIndex);
        Dictionary<int, HealthSprayDefinition> sprays = sources.HealthSprays.ToDictionary(item => sources.CatalogueByTechnicalName[item.TechnicalName].UsableIndex);
        Dictionary<int, FlameSprayDefinition> flames = sources.FlameSprays.ToDictionary(item => sources.CatalogueByTechnicalName[item.TechnicalName].UsableIndex);
        foreach (string technicalName in sources.HealingItems.Select(item => item.TechnicalName).Concat(sources.JumpMines.Select(item => item.TechnicalName))
            .Concat(sources.Barricades.Select(item => item.TechnicalName)).Concat(sources.DeployableZiplines.Select(item => item.TechnicalName)).Concat(throwables.Values.Select(item => item.TechnicalName))
            .Concat(sources.DeployableTraps.Select(item => item.TechnicalName)).Concat(sources.DoorBlockers.Select(item => item.TechnicalName))
            .Concat(sources.EmperorBeacons.Select(item => item.TechnicalName)).Append(sources.GrapplingHook.TechnicalName)
            .Concat(sources.MetalDetectors.Select(item => item.TechnicalName)).Concat(sources.Cameras.Select(item => item.TechnicalName))
            .Concat(sources.Descenders.Select(item => item.TechnicalName))
            .Concat(sources.HealthSprays.Select(item => item.TechnicalName)).Concat(sources.FlameSprays.Select(item => item.TechnicalName)))
        {
            ItemDefinition definition = sources.CatalogueByTechnicalName[technicalName];
            heldClasses[definition.UsableIndex] = definition.ItemClass;
            quickUse[definition.UsableIndex] = new QuickUseTimes(definition.UnequipSeconds, definition.EquipSeconds);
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
            .ToDictionary(item => item.UsableIndex, item => definitions.ModSlots(item.AssetId).Count);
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
                    Barricade = barricades.GetValueOrDefault(index),
                    Zipline = ziplines.GetValueOrDefault(index),
                    Trap = traps.GetValueOrDefault(index),
                    TrapGrenade = traps.GetValueOrDefault(index) is { Leaves: { } grenade }
                        ? throwables.Values.FirstOrDefault(item => item.ThrowActorClass.Equals(grenade, StringComparison.Ordinal))
                        : null,
                    DoorBlocker = doorBlockers.GetValueOrDefault(index),
                    Throwable = throwables.GetValueOrDefault(index),
                    Beacon = beacons.GetValueOrDefault(index),
                    Detector = detectors.GetValueOrDefault(index),
                    Camera = cameras.GetValueOrDefault(index),
                    Descender = descenders.GetValueOrDefault(index),
                    Spray = sprays.GetValueOrDefault(index),
                    Flame = flames.GetValueOrDefault(index),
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

    /// <summary>
    /// Whether a deployable trap is backed by real extracted health, trigger, and blast/push/spawn data so Raid can place
    /// it and detonate it in place when its health is depleted (for example <c>DA_Item_RemoteTrap_FireworkBox</c>).
    /// </summary>
    /// <param name="trap">The deployable trap definition.</param>
    /// <returns>Whether the trap is supported as a health-triggered stationary trap.</returns>
    public static bool IsHealthTriggeredTrap(DeployableTrapDefinition trap)
    {
        ArgumentNullException.ThrowIfNull(trap);
        return trap.MaxHealth is > 0
            && trap.ServerTriggers.Any(step => step.OptionalName is "OnHealthDepleted" or "OnHealthDepleted_Server")
            && (trap.Blast is { Damage: not null } or { Effects.Count: > 0 } || trap.Push is not null || trap.Leaves is not null);
    }

    /// <summary>
    /// Whether a deployable trap is backed by real extracted emitter timing and blast/effect data so Raid can place it,
    /// arm it, and pulse periodically with self-damage (for example <c>DA_Item_EmitterTrap_TeslaCoil</c>).
    /// </summary>
    /// <param name="trap">The deployable trap definition.</param>
    /// <returns>Whether the trap is supported as a periodic emitter trap.</returns>
    public static bool IsEmitterTrap(DeployableTrapDefinition trap)
    {
        ArgumentNullException.ThrowIfNull(trap);
        return trap is { ArmingTime: >= 0, EffectApplicationInterval: > 0, Blast: { Damage: not null } or { Effects.Count: > 0 } };
    }
}
