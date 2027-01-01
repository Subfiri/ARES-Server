using System.Collections.Immutable;
using Ares.Common.GameData;
using Ares.GameDataExtract.Characters;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Registry;
using Ares.GameDataExtract.Scripts;
using Ares.GameDataExtract.World;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Items;

/// <summary>The global item tables (see <c>GameTables</c>).</summary>
internal sealed record ItemTables(
    ImmutableArray<ItemDefinition> UsableItems,
    ImmutableArray<ItemValue> ItemValues,
    ImmutableArray<ItemDisplayTags> ItemDisplayTags,
    ImmutableArray<ItemDisplayName> ItemDisplayNames,
    ImmutableArray<string> WorldItemList,
    ImmutableArray<AugmentDefinition> Augments,
    ImmutableArray<LoadoutFrameDefinition> LoadoutFrames,
    ImmutableArray<FirearmDefinition> Firearms,
    ImmutableArray<string> AmmoTypes,
    ImmutableArray<WeaponModDefinition> WeaponMods,
    SpreadSettings SpreadSettings,
    ImmutableArray<ShieldDefinition> Shields,
    ImmutableArray<HealingItemDefinition> HealingItems,
    ImmutableArray<GadgetItemDefinition> GadgetItems,
    ImmutableArray<CameraItemDefinition> Cameras,
    ImmutableArray<JumpMineDefinition> JumpMines,
    ImmutableArray<BarricadeDefinition> Barricades,
    ImmutableArray<DeployableZiplineDefinition> DeployableZiplines,
    ImmutableArray<DeployableTrapDefinition> DeployableTraps,
    ImmutableArray<DoorBlockerDefinition> DoorBlockers,
    ImmutableArray<ThrowableDefinition> Throwables,
    ImmutableArray<GroundFireDefinition> GroundFires,
    ImmutableArray<HealthSprayDefinition> HealthSprays,
    ImmutableArray<FlameSprayDefinition> FlameSprays,
    ImmutableArray<EmperorBeaconDefinition> EmperorBeacons,
    BuriedLoot BuriedLoot,
    ImmutableArray<MeleeAttackDefinition> MeleeAttacks,
    ImmutableArray<PickupBody> PickupBodies,
    ImmutableArray<ItemPingInfo> PingInfos,
    ImmutableArray<QuestItemGroups> QuestGroups,
    MenuItemTables Menu,
    ItemSkinTable Skins,
    ImmutableArray<string> ItemsDestroyedWithOwner);

/// <summary>
/// Extracts the global item tables from the installed game: the usable-item catalogue, the item value cache, the items'
/// display tags and display names, the world item class list, augments, loadout frames, firearm classes, the spread items share and the ammunition order, weapon mod and shield
/// classes, healing items and sprays, cameras, mines, barricades, ziplines, the Emperor Beacons, the bodies items fall with and the menu item definitions.
/// </summary>
internal static class ItemExtractor
{
    /// <summary>Extracts the tables.</summary>
    /// <param name="packages">The game's packages.</param>
    /// <param name="registry">The game's asset registry.</param>
    /// <param name="layouts">The script layouts.</param>
    /// <exception cref="InvalidDataException">An asset the tables need does not decode or breaks a rule the tables rely on.</exception>
    public static ItemTables Extract(PackageCache packages, AssetRegistry registry, ScriptLayouts layouts)
    {
        ItemSources sources = new(packages, registry, layouts);
        ItemClasses classes = new(sources, sources.AssetsOf(InventoryStructures.ModSlotClass).Select(asset => asset.PackageName));
        ImmutableArray<ItemAsset> items = UsableItemReader.Read(sources, classes);
        InventoryStructures structures = new(sources, items);
        WeaponModifierReader modifiers = new(sources);
        return new ItemTables(
            [.. items.Select(item => item.Row)],
            ItemValueReader.Read(sources),
            UsableItemReader.ReadDisplayTags(sources),
            UsableItemReader.ReadDisplayNames(sources),
            WorldItemListReader.Read(packages),
            ItemDefinitionReaders.Augments(sources, structures, items),
            ItemDefinitionReaders.LoadoutFrames(structures),
            new FirearmReader(sources, classes, structures, modifiers).Read(items),
            AmmoTypeReader.Read(sources),
            ItemDefinitionReaders.WeaponMods(sources, structures, modifiers, items),
            new WeaponHandlingReader(sources).Settings(),
            ItemDefinitionReaders.Shields(sources, classes, items),
            HealingItemReader.Read(sources, classes, items),
            GlobalExtraction.Table(GameTables.GadgetItems, () => GadgetItemReader.Read(sources, classes, items)),
            GlobalExtraction.Table(GameTables.Cameras, () => CameraItemReader.Read(sources, classes, items)),
            GlobalExtraction.Table(GameTables.JumpMines, () => new JumpMineReader(sources, classes).Read(items)),
            GlobalExtraction.Table(GameTables.Barricades, () => new BarricadeReader(sources, classes, new MapRuleSources(packages, layouts)).Read(items)),
            GlobalExtraction.Table(GameTables.DeployableZiplines, () => new DeployableZiplineReader(sources, classes).Read(items)),
            GlobalExtraction.Table(GameTables.DeployableTraps, () => new DeployableTrapReader(sources, classes, new MapRuleSources(packages, layouts)).Read(items)),
            GlobalExtraction.Table(GameTables.DoorBlockers, () => new DoorBlockerReader(sources, classes).Read(items)),
            GlobalExtraction.Table(GameTables.Throwables, () => new ThrowableReader(sources, classes).Read(items)),
            GlobalExtraction.Table(GameTables.GroundFires, () => new GroundFireReader(sources).Read()),
            GlobalExtraction.Table(GameTables.HealthSprays, () => new HealthSprayReader(sources, classes).Read(items)),
            GlobalExtraction.Table(GameTables.FlameSprays, () => new FlameSprayReader(sources, classes).Read(items)),
            GlobalExtraction.Table(GameTables.EmperorBeacons, () => new EmperorBeaconReader(sources, classes, new MapRuleSources(packages, layouts)).Read(items)),
            GlobalExtraction.Table(GameTables.BuriedLoot, () => new BuriedLootReader(sources, classes, new MapRuleSources(packages, layouts)).Read(items)),
            MeleeAttackReader.Read(sources, items),
            PickupBodyReader.Read(packages, items),
            GlobalExtraction.Table(GameTables.ItemPingInfos, () => ItemPingInfoReader.Read(sources, items)),
            QuestTargetReader.ItemGroups(items),
            MenuItems.Build(items, structures, type => ItemDefinitionReaders.ModSlots(sources, structures, type)),
            GlobalExtraction.Table(GameTables.ItemSkins, () => ItemSkinReader.Read(sources, items)),
            PlayerDownedReader.ItemsDestroyedWithOwner(sources, items));
    }
}
