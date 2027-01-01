using System.Collections.Immutable;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.World;

namespace Ares.Common.GameData;

/// <summary>
/// The usable-item catalogue and the item tables that go with it: item values, the class data of firearms and shields,
/// healing items, augments and loadout frames.
/// </summary>
public sealed class ItemCatalog
{
    internal ItemCatalog(GameDataContent content)
    {
        All = content.UsableItems;
        if (All.Select((item, index) => (item, index)).FirstOrDefault(entry => entry.item.UsableIndex != entry.index) is { item: { } misplaced } at)
        {
            throw new GameDataException($"The usable-item catalogue lists {misplaced.TechnicalName} at position {at.index} with usable index {misplaced.UsableIndex}; rows must be ordered by usable index from 0.");
        }

        ByAssetId = GameDataIndex.Unique(All.SelectMany(item => item.QualityAssetIds.Count > 0 ? item.QualityAssetIds : [item.AssetId], (item, assetId) => (assetId, item)), "usable item with asset id");
        ByTechnicalName = GameDataIndex.Unique(All.Select(item => (item.TechnicalName, item)), "usable item", StringComparer.Ordinal);
        ScrapValues = GameDataIndex.Unique(content.ItemValues.Select(value => (value.AssetId, value.ScrapValue)), "item value of asset id");
        DisplayTags = GameDataIndex.Unique(content.ItemDisplayTags.Select(row => (row.AssetId, row.Tags)), "display tags of asset id");
        DisplayNames = GameDataIndex.Unique(content.ItemDisplayNames.Select(row => (row.AssetId, row.Name)), "display name of asset id");
        Firearms = content.Firearms;
        FirearmsByClass = GameDataIndex.Unique(Firearms.Select(firearm => (firearm.ItemClass, firearm)), "firearm class", StringComparer.Ordinal);
        if (Firearms.FirstOrDefault(firearm => firearm.AmmoType is { } ammo && !ByTechnicalName.ContainsKey(ammo)) is { } unloadable)
        {
            throw new GameDataException($"The firearm class {unloadable.ItemClass} loads {unloadable.AmmoType}, which is not in the usable-item catalogue.");
        }

        WeaponMods = content.WeaponMods;
        WeaponModsByClass = GameDataIndex.Unique(WeaponMods.Select(mod => (mod.ItemClass, mod)), "weapon mod class", StringComparer.Ordinal);
        SpreadSettings = content.SpreadSettings;
        AmmoTypes = content.AmmoTypes;
        Shields = content.Shields;
        ShieldsByClass = GameDataIndex.Unique(Shields.Select(shield => (shield.ItemClass, shield)), "shield class", StringComparer.Ordinal);
        HealingItems = content.HealingItems;
        HealingItemsByTechnicalName = GameDataIndex.Unique(HealingItems.Select(item => (item.TechnicalName, item)), "healing item", StringComparer.Ordinal);
        GadgetItems = content.GadgetItems;
        GadgetItemsByTechnicalName = GameDataIndex.Unique(GadgetItems.Select(item => (item.TechnicalName, item)), "gadget item", StringComparer.Ordinal);
        Cameras = content.Cameras;
        JumpMines = content.JumpMines;
        JumpMinesByTechnicalName = GameDataIndex.Unique(JumpMines.Select(mine => (mine.TechnicalName, mine)), "mine", StringComparer.Ordinal);
        Barricades = content.Barricades;
        DeployableZiplines = content.DeployableZiplines;
        DeployableTraps = content.DeployableTraps;
        DeployableTrapsByTechnicalName = GameDataIndex.Unique(DeployableTraps.Select(trap => (trap.TechnicalName, trap)), "deployable trap", StringComparer.Ordinal);
        DoorBlockers = content.DoorBlockers;
        Throwables = content.Throwables;
        ThrowablesByTechnicalName = GameDataIndex.Unique(Throwables.Select(item => (item.TechnicalName, item)), "throwable", StringComparer.Ordinal);
        GroundFiresByClass = GameDataIndex.Unique(content.GroundFires.Select(fire => (fire.FireClass, fire)), "fire on the ground", StringComparer.Ordinal);
        HealthSprays = content.HealthSprays;
        FlameSprays = content.FlameSprays;
        EmperorBeacons = content.EmperorBeacons;
        MeleeAttacksByClass = content.MeleeAttacks.GroupBy(attack => attack.ItemClass, StringComparer.Ordinal)
            .ToDictionary(attacks => attacks.Key, attacks => attacks.ToImmutableArray(), StringComparer.Ordinal);
        PickupBodies = GameDataIndex.Unique(content.PickupBodies.Select(body => (body.Item, body)), "pickup body of item", StringComparer.Ordinal);
        Augments = content.Augments;
        AugmentsByAssetId = GameDataIndex.Unique(Augments.Select(augment => (augment.AssetId, augment)), "augment with asset id");
        AugmentsByTechnicalName = GameDataIndex.Unique(Augments.Select(augment => (augment.TechnicalName, augment)), "augment", StringComparer.Ordinal);
        LoadoutFrames = content.LoadoutFrames;
        LoadoutFramesByAssetId = GameDataIndex.Unique(LoadoutFrames.Select(frame => (frame.AssetId, frame)), "loadout frame with asset id");
        LoadoutFramesByTechnicalName = GameDataIndex.Unique(LoadoutFrames.Select(frame => (frame.TechnicalName, frame)), "loadout frame", StringComparer.Ordinal);
    }

    /// <summary>Number of items in the catalogue.</summary>
    public int Count => All.Length;

    /// <summary>Every item, by usable index.</summary>
    public ImmutableArray<ItemDefinition> All { get; }

    /// <summary>Items by menu asset id, including every quality level's asset id.</summary>
    public IReadOnlyDictionary<long, ItemDefinition> ByAssetId { get; }

    /// <summary>Items by technical name.</summary>
    public IReadOnlyDictionary<string, ItemDefinition> ByTechnicalName { get; }

    /// <summary>Scrap value of each item by asset id, in the value cache's order.</summary>
    public IReadOnlyDictionary<long, int> ScrapValues { get; }

    /// <summary>The display tags of each item's menu metadata by asset id; an item absent here has none.</summary>
    public IReadOnlyDictionary<long, IReadOnlyList<string>> DisplayTags { get; }

    /// <summary>The name the game shows for each item, in English, by asset id; an item absent here has none.</summary>
    public IReadOnlyDictionary<long, string> DisplayNames { get; }

    /// <summary>Every firearm item class, ordered by class path.</summary>
    public ImmutableArray<FirearmDefinition> Firearms { get; }

    /// <summary>Firearm item classes by class path (<see cref="ItemDefinition.ItemClass"/>).</summary>
    public IReadOnlyDictionary<string, FirearmDefinition> FirearmsByClass { get; }

    /// <summary>Every weapon mod item class, ordered by class path.</summary>
    public ImmutableArray<WeaponModDefinition> WeaponMods { get; }

    /// <summary>Weapon mod item classes by class path (<see cref="ItemDefinition.ItemClass"/>).</summary>
    public IReadOnlyDictionary<string, WeaponModDefinition> WeaponModsByClass { get; }

    /// <summary>What the spread of every item in hand shares.</summary>
    public SpreadSettings SpreadSettings { get; }

    /// <summary>
    /// Asset names of the ammunition the character's inventory state counts, in its order (the reserve array's order; a
    /// firearm's ammunition index is its ammunition's position here). A usable item's asset name is its technical name;
    /// the list also names ammunition that is no usable item.
    /// </summary>
    public ImmutableArray<string> AmmoTypes { get; }

    /// <summary>Every shield item class, ordered by class path.</summary>
    public ImmutableArray<ShieldDefinition> Shields { get; }

    /// <summary>Shield item classes by class path (<see cref="ItemDefinition.ItemClass"/>).</summary>
    public IReadOnlyDictionary<string, ShieldDefinition> ShieldsByClass { get; }

    /// <summary>Every healing item, ordered by technical name.</summary>
    public ImmutableArray<HealingItemDefinition> HealingItems { get; }

    /// <summary>Healing items by technical name (<see cref="ItemDefinition.TechnicalName"/>).</summary>
    public IReadOnlyDictionary<string, HealingItemDefinition> HealingItemsByTechnicalName { get; }

    /// <summary>Every gadget item, ordered by technical name; empty for data without them.</summary>
    public ImmutableArray<GadgetItemDefinition> GadgetItems { get; }

    /// <summary>Gadget items by technical name (<see cref="ItemDefinition.TechnicalName"/>).</summary>
    public IReadOnlyDictionary<string, GadgetItemDefinition> GadgetItemsByTechnicalName { get; }

    /// <summary>The cameras raiders take photos with, ordered by technical name; empty for data without them.</summary>
    public ImmutableArray<CameraItemDefinition> Cameras { get; }

    /// <summary>The sprays that heal, ordered by technical name; empty for data without them.</summary>
    public ImmutableArray<HealthSprayDefinition> HealthSprays { get; }

    /// <summary>The sprays that burn, ordered by technical name; empty for data without them.</summary>
    public ImmutableArray<FlameSprayDefinition> FlameSprays { get; }

    /// <summary>The mines that jump at who comes near, ordered by technical name.</summary>
    public ImmutableArray<JumpMineDefinition> JumpMines { get; }

    /// <summary>The mines that jump at who comes near, by technical name (<see cref="ItemDefinition.TechnicalName"/>).</summary>
    public IReadOnlyDictionary<string, JumpMineDefinition> JumpMinesByTechnicalName { get; }

    /// <summary>The barricades raiders put up, ordered by technical name; empty for data extracted before they were read.</summary>
    public ImmutableArray<BarricadeDefinition> Barricades { get; }

    /// <summary>The ziplines raiders put up, ordered by technical name; empty for data extracted before they were read.</summary>
    public ImmutableArray<DeployableZiplineDefinition> DeployableZiplines { get; }

    /// <summary>The remaining deployable traps, ordered by technical name; empty for data extracted before they were read.</summary>
    public ImmutableArray<DeployableTrapDefinition> DeployableTraps { get; }

    /// <summary>The remaining deployable traps, by technical name (<see cref="ItemDefinition.TechnicalName"/>).</summary>
    public IReadOnlyDictionary<string, DeployableTrapDefinition> DeployableTrapsByTechnicalName { get; }

    /// <summary>The items raiders bar doors with, ordered by technical name; empty for data extracted before they were read.</summary>
    public ImmutableArray<DoorBlockerDefinition> DoorBlockers { get; }

    /// <summary>The throwable items, ordered by technical name; empty for data extracted before they were read.</summary>
    public ImmutableArray<ThrowableDefinition> Throwables { get; }

    /// <summary>The throwable items, by technical name (<see cref="ItemDefinition.TechnicalName"/>).</summary>
    public IReadOnlyDictionary<string, ThrowableDefinition> ThrowablesByTechnicalName { get; }

    /// <summary>The fires that grenades, amplified launchers and ARCs leave on the ground, by class path; empty for data extracted before they were read.</summary>
    public IReadOnlyDictionary<string, GroundFireDefinition> GroundFiresByClass { get; }

    /// <summary>The items that call a drop out of the sky, ordered by technical name; empty for data without them.</summary>
    public ImmutableArray<EmperorBeaconDefinition> EmperorBeacons { get; }

    /// <summary>The attacks of each melee item, in the item's order, and the bash of each gun that has one, by class path (<see cref="ItemDefinition.ItemClass"/>).</summary>
    public IReadOnlyDictionary<string, ImmutableArray<MeleeAttackDefinition>> MeleeAttacksByClass { get; }

    /// <summary>The body an item falls with in the world, by technical name; an item absent here has none known.</summary>
    public IReadOnlyDictionary<string, PickupBody> PickupBodies { get; }

    /// <summary>Every augment, by usable index.</summary>
    public ImmutableArray<AugmentDefinition> Augments { get; }

    /// <summary>Augments by asset id.</summary>
    public IReadOnlyDictionary<long, AugmentDefinition> AugmentsByAssetId { get; }

    /// <summary>Augments by technical name.</summary>
    public IReadOnlyDictionary<string, AugmentDefinition> AugmentsByTechnicalName { get; }

    /// <summary>Every loadout frame, ordered by technical name.</summary>
    public ImmutableArray<LoadoutFrameDefinition> LoadoutFrames { get; }

    /// <summary>Loadout frames by asset id.</summary>
    public IReadOnlyDictionary<long, LoadoutFrameDefinition> LoadoutFramesByAssetId { get; }

    /// <summary>Loadout frames by technical name.</summary>
    public IReadOnlyDictionary<string, LoadoutFrameDefinition> LoadoutFramesByTechnicalName { get; }
}
