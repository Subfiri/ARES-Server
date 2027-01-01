using Ares.Common.GameData;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Common.Game.Inventory;

/// <summary>The game data the shared item rules (<see cref="LoadoutDefinitions"/>, <see cref="ItemTraitsTable"/>) are built from.</summary>
/// <param name="Catalogue">The usable-item catalogue, by usable index.</param>
/// <param name="CatalogueByAssetId">Catalogue items by menu asset id, including every quality level's asset id.</param>
/// <param name="CatalogueByTechnicalName">Catalogue items by technical name.</param>
/// <param name="MenuDefinitions">
/// The menu item definitions in serving order: storage, loadout structures, augments, shields, weapons, gadgets, salvage,
/// currency.
/// </param>
/// <param name="ScrapValues">Scrap value of each item by asset id.</param>
/// <param name="CoinsAssetId">Asset id of the coins item.</param>
/// <param name="AugmentFrames">Loadout frame selected by each supported augment, by asset id.</param>
/// <param name="AugmentMaxWeights">Carrying limit selected by each supported augment, by asset id.</param>
/// <param name="AugmentBranches">The standard-frame branch of each branch of an augment's frame, by container slot asset id.</param>
/// <param name="AugmentSlotAssetId">Asset id of the loadout's augment slot.</param>
/// <param name="Equipment">
/// The weapons and shields of the menu item tables, each quality level of a weapon a row of its own, by the technical name
/// it is held under.
/// </param>
/// <param name="RaiderTool">The Raider Tool.</param>
/// <param name="Unarmed">The empty-handed item.</param>
/// <param name="SnapHook">The Snap Hook.</param>
/// <param name="GrapplingHook">The Grappling Hook.</param>
/// <param name="HealingItems">The use values of every healing item.</param>
/// <param name="JumpMines">The mines raiders put down.</param>
/// <param name="Barricades">The barricades raiders put up; empty when extracted before they were read.</param>
/// <param name="DeployableZiplines">The ziplines raiders put up; empty when extracted before they were read.</param>
/// <param name="DeployableTraps">The other things raiders put down; empty when extracted before they were read.</param>
/// <param name="DoorBlockers">The items raiders bar doors with; empty when extracted before they were read.</param>
/// <param name="Throwables">The throwables raiders throw; empty when extracted before they were read.</param>
/// <param name="EmperorBeacons">The Emperor Beacons raiders set down.</param>
/// <param name="MetalDetectors">The metal detectors; none without the buried loot's table.</param>
/// <param name="Cameras">The cameras raiders take photos with.</param>
/// <param name="Descenders">The Powered Descenders whose thrust the game data says.</param>
/// <param name="HealthSprays">The sprays that heal; empty when extracted before they were read.</param>
/// <param name="FlameSprays">The sprays that burn; empty when extracted before they were read.</param>
/// <param name="FirearmsByClass">The firearm item classes, by class path.</param>
/// <param name="AmmoTypes">Asset names of the ammunition the character's inventory state counts, in its order.</param>
/// <param name="Skins">The item skins; empty when extracted before they were read.</param>
/// <param name="Content">The backend item content the menu definitions, frames, recycle packages and quality levels come from.</param>
internal sealed record ItemDataSources(
    IReadOnlyList<ItemDefinition> Catalogue,
    IReadOnlyDictionary<long, ItemDefinition> CatalogueByAssetId,
    IReadOnlyDictionary<string, ItemDefinition> CatalogueByTechnicalName,
    IReadOnlyList<ItemDescription> MenuDefinitions,
    IReadOnlyDictionary<long, int> ScrapValues,
    long CoinsAssetId,
    IReadOnlyDictionary<long, long> AugmentFrames,
    IReadOnlyDictionary<long, double> AugmentMaxWeights,
    IReadOnlyDictionary<long, long> AugmentBranches,
    long AugmentSlotAssetId,
    IReadOnlyList<MenuItem> Equipment,
    ItemDefinition RaiderTool,
    ItemDefinition Unarmed,
    ItemDefinition SnapHook,
    ItemDefinition GrapplingHook,
    IReadOnlyList<HealingItemDefinition> HealingItems,
    IReadOnlyList<JumpMineDefinition> JumpMines,
    IReadOnlyList<BarricadeDefinition> Barricades,
    IReadOnlyList<DeployableZiplineDefinition> DeployableZiplines,
    IReadOnlyList<DeployableTrapDefinition> DeployableTraps,
    IReadOnlyList<DoorBlockerDefinition> DoorBlockers,
    IReadOnlyList<ThrowableDefinition> Throwables,
    IReadOnlyList<EmperorBeaconDefinition> EmperorBeacons,
    IReadOnlyList<MetalDetector> MetalDetectors,
    IReadOnlyList<CameraItemDefinition> Cameras,
    IReadOnlyList<GadgetItemDefinition> Descenders,
    IReadOnlyList<HealthSprayDefinition> HealthSprays,
    IReadOnlyList<FlameSprayDefinition> FlameSprays,
    IReadOnlyDictionary<string, FirearmDefinition> FirearmsByClass,
    IReadOnlyList<string> AmmoTypes,
    ItemSkinCatalog Skins,
    BackendItemContent Content)
{
    /// <summary>The sources of loaded game data and backend item content.</summary>
    public static ItemDataSources From(GameDataSet data, BackendItemContent content)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(content);
        MenuItemTables menu = data.Menu;
        ResolvedGameNames names = data.Names;
        return new ItemDataSources(data.Items.All, data.Items.ByAssetId, data.Items.ByTechnicalName,
            [
                .. content.Storage, .. content.Loadout, .. menu.Augments.Definitions, .. menu.Shields.Definitions, .. menu.Weapons.Definitions,
                .. menu.Gadgets.Definitions, .. menu.Salvage.Definitions, .. menu.Currency.Definitions,
            ],
            data.Items.ScrapValues, names.Coins.AssetId, menu.Augments.FrameAssetIds, menu.Augments.MaxWeights, menu.Augments.BranchAssetIds, names.AugmentSlotAssetId,
            [.. menu.Shields.Items.Concat(menu.Weapons.Items).Where(row => data.Items.ByAssetId.TryGetValue(row.Description.GameAssetId, out ItemDefinition? item)
                && item.Category is ItemCategory.Launcher or ItemCategory.Rifle or ItemCategory.Armor)],
            names.RaiderTool, names.Unarmed, names.SnapHook, names.GrapplingHook, data.Items.HealingItems, data.Items.JumpMines, data.Items.Barricades, data.Items.DeployableZiplines,
            data.Items.DeployableTraps, data.Items.DoorBlockers, data.Items.Throwables, data.Items.EmperorBeacons,
            [.. data.BuriedLoot?.Detectors.Where(detector => data.Items.ByTechnicalName.ContainsKey(detector.TechnicalName)) ?? []],
            data.Items.Cameras,
            [.. data.Items.GadgetItems.Where(gadget => gadget.Descender is not null && data.Items.ByTechnicalName.ContainsKey(gadget.TechnicalName))],
            [.. data.Items.HealthSprays.Where(spray => data.Items.ByTechnicalName.ContainsKey(spray.TechnicalName))],
            [.. data.Items.FlameSprays.Where(spray => data.Items.ByTechnicalName.ContainsKey(spray.TechnicalName))],
            data.Items.FirearmsByClass, data.Items.AmmoTypes, data.ItemSkins, content);
    }
}
