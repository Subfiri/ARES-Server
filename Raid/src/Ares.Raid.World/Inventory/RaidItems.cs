using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;

namespace Ares.Raid.World.Inventory;

/// <summary>
/// The item rules and item facts of a raid server: the shared item definitions and traits, the items the raid handles
/// by name, and the carried items by usable index. Built once from the loaded game data and the ARES content and passed
/// to what needs it.
/// </summary>
public sealed class RaidItems
{
    // What an extraction makes of one of each item it changes, by usable index: of a broken one, and of any.
    private readonly Dictionary<ushort, (ushort Index, int Amount)> _brokenOnExtraction;
    private readonly Dictionary<ushort, (ushort Index, int Amount)> _onExtraction;

    /// <summary>Builds the item rules from loaded game data and ARES content.</summary>
    /// <param name="data">The game data.</param>
    /// <param name="content">The ARES content.</param>
    /// <exception cref="AresContentException">The content does not fit the game data.</exception>
    public RaidItems(GameDataSet data, AresContent content)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(content);
        ResolvedGameNames names = data.Names;
        Definitions = content.ItemDefinitions(data);
        LoadoutBranches = content.Loadout.Branches;
        Traits = new ItemTraitsTable(data, Definitions);
        Unarmed = names.Unarmed;
        RaiderTool = names.RaiderTool;
        RaiderToolAttacks = data.Items.MeleeAttacksByClass.GetValueOrDefault(RaiderTool.ItemClass, []);
        FerroI = names.FerroI;
        FerroIFirearm = names.FerroIFirearm;
        HeavyAmmo = names.HeavyAmmo;
        SnapHook = names.SnapHook;
        Shields = data.Items.All.Where(item => data.Items.ShieldsByClass.ContainsKey(item.ItemClass))
            .ToDictionary(item => checked((ushort)item.UsableIndex), item => data.Items.ShieldsByClass[item.ItemClass]);
        UnarmedIndex = checked((ushort)Unarmed.UsableIndex);
        RaiderToolIndex = checked((ushort)RaiderTool.UsableIndex);
        FerroIIndex = checked((ushort)FerroI.UsableIndex);
        HeavyAmmoIndex = checked((ushort)HeavyAmmo.UsableIndex);
        SnapHookIndex = checked((ushort)SnapHook.UsableIndex);
        GrapplingHookIndex = checked((ushort)names.GrapplingHook.UsableIndex);
        RubberDuckIndex = checked((ushort)Definitions.UsableIndex(Definitions.AssetIds[ItemTechnicalNames.RubberDuck]));
        Gadgets = Definitions.CarriedItems
            .Where(item => GadgetCatalog.KindsByTechnicalName.ContainsKey(item.TechnicalName)
                && data.Items.GadgetItemsByTechnicalName.ContainsKey(item.TechnicalName))
            .ToDictionary(item => checked((ushort)item.UsableIndex), item =>
            {
                GadgetItemDefinition extracted = data.Items.GadgetItemsByTechnicalName[item.TechnicalName];
                GadgetKind kind = GadgetCatalog.KindsByTechnicalName[item.TechnicalName];
                return new GadgetDefinition(
                    item.TechnicalName,
                    kind,
                    extracted.ActivationCost,
                    extracted.ContinuousCost,
                    SuppressesArcSight: kind == GadgetKind.PhotoelectricCloak,
                    extracted.GrantedAbility,
                    extracted.UseDynamicActivationCost,
                    extracted.UseActivationDelay,
                    extracted.ActivationDelay,
                    extracted.ShouldAutomaticallyConsumeActivationCost,
                    extracted.CancelAbilityOnStopUse,
                    extracted.StopUsingItemWhenAbilityEnds);
            });
        Dictionary<ushort, string> heldClasses = Traits.All.Where(traits => traits.HeldClass is not null)
            .ToDictionary(traits => checked((ushort)traits.UsableIndex), traits => traits.HeldClass!);
        foreach ((ushort index, _) in Gadgets)
        {
            heldClasses.TryAdd(index, data.Items.All[index].ItemClass);
        }

        HeldItemClasses = heldClasses;
        HealingItems = Traits.All.Where(traits => traits.Healing is not null)
            .ToDictionary(traits => checked((ushort)traits.UsableIndex), traits => traits.Healing!);
        Mines = Traits.All.Where(traits => traits.Mine is not null)
            .ToDictionary(traits => checked((ushort)traits.UsableIndex), traits => traits.Mine!);
        Barricades = Traits.All.Where(traits => traits.Barricade is not null)
            .ToDictionary(traits => checked((ushort)traits.UsableIndex), traits => traits.Barricade!);
        Carried = Definitions.CarriedItems.ToDictionary(item => checked((ushort)item.UsableIndex));
        QuickSlotItems = Carried.Where(item => ItemDataRules.GoesToQuickSlotsFirst(item.Value.Category, item.Value.ItemTypeTags)).Select(item => item.Key).ToHashSet();
        UnitWeights = Definitions.CarriedItems.ToDictionary(item => checked((ushort)item.UsableIndex), item => item.Weight);
        MaxAmounts = Definitions.CarriedItems.ToDictionary(item => checked((ushort)item.UsableIndex), item => checked((int)Definitions.ByAsset[item.AssetId].MaxAmount));
        AssetIds = Definitions.CarriedItems.ToDictionary(item => checked((ushort)item.UsableIndex), item => item.AssetId);
        PickupBodies = Definitions.CarriedItems.Where(item => data.Items.PickupBodies.ContainsKey(item.TechnicalName))
            .ToDictionary(item => checked((ushort)item.UsableIndex), item => data.Items.PickupBodies[item.TechnicalName]);
        Firearms = Definitions.CarriedItems.Where(item => data.Items.FirearmsByClass.ContainsKey(item.ItemClass))
            .ToDictionary(item => checked((ushort)item.UsableIndex), item => data.Items.FirearmsByClass[item.ItemClass]);
        Bashes = Definitions.CarriedItems.Where(item => data.Items.FirearmsByClass.ContainsKey(item.ItemClass) && data.Items.MeleeAttacksByClass.ContainsKey(item.ItemClass))
            .ToDictionary(item => checked((ushort)item.UsableIndex), item => data.Items.MeleeAttacksByClass[item.ItemClass][0]);
        AmmoTypes = [.. data.Items.AmmoTypes.Select(name => data.Items.ByTechnicalName.TryGetValue(name, out ItemDefinition? ammo) ? (ushort?)checked((ushort)ammo.UsableIndex) : null)];
        AmmoIndices = AmmoTypes.Select((ammo, index) => (ammo, index)).Where(entry => entry.ammo is not null).DistinctBy(entry => entry.ammo)
            .ToDictionary(entry => entry.ammo!.Value, entry => entry.index);
        WeaponMods = Definitions.CarriedItems.Where(item => data.Items.WeaponModsByClass.ContainsKey(item.ItemClass))
            .ToDictionary(item => checked((ushort)item.UsableIndex), item => data.Items.WeaponModsByClass[item.ItemClass]);
        ModPositions = data.Items.All.Where(item => data.Items.WeaponModsByClass.ContainsKey(item.ItemClass))
            .GroupBy(item => data.Items.WeaponModsByClass[item.ItemClass].ModSlot)
            .SelectMany(slot => slot.OrderBy(item => item.UsableIndex).Select((item, position) => (item.UsableIndex, Position: position)))
            .ToDictionary(entry => checked((ushort)entry.UsableIndex), entry => checked((byte)entry.Position));
        IntegratedItems = data.Items.Augments.Where(augment => augment.IntegratedItemAssetIds.Count > 0).ToDictionary(augment => augment.AssetId,
            IReadOnlyList<ushort> (augment) => [.. augment.IntegratedItemAssetIds.Select(item => checked((ushort)Definitions.UsableIndex(item)))]);
        _brokenOnExtraction = Transforms(data.PlayerDowned.ExtractionBrokenItemTransforms);
        _onExtraction = Transforms(data.PlayerDowned.ExtractionDirectItemTransforms);
        return;

        // What the first matching transform makes of each carried item, for one of it.
        Dictionary<ushort, (ushort Index, int Amount)> Transforms(IReadOnlyList<ItemTransform> transforms) => Carried
            .Select(item => (item.Key, Transform: transforms.FirstOrDefault(transform => transform.TargetItemTags.Any(item.Value.ItemTypeTags.Contains))))
            .Where(entry => entry.Transform is not null)
            .ToDictionary(entry => entry.Key, entry => (checked((ushort)data.Items.ByTechnicalName[entry.Transform!.OutputItem].UsableIndex), entry.Transform.OutputAmount));
    }

    /// <summary>The shared item definitions.</summary>
    public LoadoutDefinitions Definitions { get; }

    /// <summary>Weapon/item skin catalog loaded from game data (<c>item-skins.json</c> / <c>item-skin-slots.json</c>).</summary>
    public LegacyItemSkinCatalog ItemSkins { get; } = LegacyItemSkinCatalog.Empty;

    /// <summary>The standard loadout frame's branch of each equipment place.</summary>
    public LoadoutBranches LoadoutBranches { get; }

    /// <summary>The traits of the handled items.</summary>
    public ItemTraitsTable Traits { get; }

    /// <summary>The empty-handed item.</summary>
    public ItemDefinition Unarmed { get; }

    /// <summary>The Raider Tool.</summary>
    public ItemDefinition RaiderTool { get; }

    /// <summary>The Raider Tool's attacks.</summary>
    public IReadOnlyList<MeleeAttackDefinition> RaiderToolAttacks { get; }

    /// <summary>The Ferro I.</summary>
    public ItemDefinition FerroI { get; }

    /// <summary>The Ferro I's firearm class.</summary>
    public FirearmDefinition FerroIFirearm { get; }

    /// <summary>Heavy Ammo, the Ferro's ammunition.</summary>
    public ItemDefinition HeavyAmmo { get; }

    /// <summary>The Snap Hook.</summary>
    public ItemDefinition SnapHook { get; }

    /// <summary>The shield class of each shield item, by usable index.</summary>
    public IReadOnlyDictionary<ushort, ShieldDefinition> Shields { get; }

    /// <summary>Usable indexes of the items built into an augment, by its asset id; only augments that have any.</summary>
    public IReadOnlyDictionary<long, IReadOnlyList<ushort>> IntegratedItems { get; }

    /// <summary>Supported server-side gadgets, by usable index.</summary>
    public IReadOnlyDictionary<ushort, GadgetDefinition> Gadgets { get; }

    /// <summary>Usable index of the empty-handed item.</summary>
    public ushort UnarmedIndex { get; }

    /// <summary>Usable index of the Raider Tool.</summary>
    public ushort RaiderToolIndex { get; }

    /// <summary>Usable index of the Ferro I.</summary>
    public ushort FerroIIndex { get; }

    /// <summary>Usable index of Heavy Ammo.</summary>
    public ushort HeavyAmmoIndex { get; }

    /// <summary>Usable index of the Snap Hook.</summary>
    public ushort SnapHookIndex { get; }

    /// <summary>Usable index of the Grappling Hook.</summary>
    public ushort GrapplingHookIndex { get; }

    /// <summary>Usable index of the rubber duck, the placeholder of a container that drew nothing.</summary>
    public ushort RubberDuckIndex { get; }

    /// <summary>Rounds the Ferro I's magazine holds.</summary>
    public int FerroClipSize => (int)FerroIFirearm.ClipSize;

    /// <summary>The Ferro I's full reload time, in seconds.</summary>
    public double FerroReloadSeconds => FirearmStats.Of(FerroIFirearm, 0, []).ReloadSeconds;

    /// <summary>Number of mod slots on the Ferro I.</summary>
    public int FerroModSlotCount => FerroIFirearm.ModSlots.Count;

    /// <summary>The firearm class of each carried firearm, by usable index.</summary>
    public IReadOnlyDictionary<ushort, FirearmDefinition> Firearms { get; }

    /// <summary>The bash of each firearm that has one, by usable index.</summary>
    public IReadOnlyDictionary<ushort, MeleeAttackDefinition> Bashes { get; }

    /// <summary>
    /// Usable indices of the ammunition the character's inventory state counts, in its order (its reserve array's order; a
    /// firearm's ammunition index is its ammunition's position); null for an entry that is no usable item.
    /// </summary>
    public IReadOnlyList<ushort?> AmmoTypes { get; }

    /// <summary>The position of each ammunition item in <see cref="AmmoTypes"/> (its first), by usable index.</summary>
    public IReadOnlyDictionary<ushort, int> AmmoIndices { get; }

    /// <summary>The weapon mod class of each carried weapon mod, by usable index.</summary>
    public IReadOnlyDictionary<ushort, WeaponModDefinition> WeaponMods { get; }

    /// <summary>
    /// The position of each weapon mod among the mods of its slot, in the order of their usable indexes, by usable index: a
    /// weapon's state names its installed mods by it.
    /// </summary>
    public IReadOnlyDictionary<ushort, byte> ModPositions { get; }

    /// <summary>Gameplay classes of the items a character can hold, by usable index, in the order the raid exports them.</summary>
    public IReadOnlyDictionary<ushort, string> HeldItemClasses { get; }

    /// <summary>The use values of each healing item, by usable index.</summary>
    public IReadOnlyDictionary<ushort, HealingItemDefinition> HealingItems { get; }

    /// <summary>The mines raiders put down, by usable index.</summary>
    public IReadOnlyDictionary<ushort, JumpMineDefinition> Mines { get; }

    /// <summary>The barricades raiders put down, by usable index.</summary>
    public IReadOnlyDictionary<ushort, BarricadeDefinition> Barricades { get; }

    /// <summary>The items players can carry in a raid (and so drop), by usable index.</summary>
    public IReadOnlyDictionary<ushort, ItemDefinition> Carried { get; }

    /// <summary>The carried items that go into a free quick-use slot before the backpack when picked up, by usable index.</summary>
    public IReadOnlySet<ushort> QuickSlotItems { get; }

    /// <summary>Unit weight of each carried item, by usable index.</summary>
    public IReadOnlyDictionary<ushort, double> UnitWeights { get; }

    /// <summary>Maximum stack size of each carried item, by usable index; items without one, such as hand items, never stack.</summary>
    public IReadOnlyDictionary<ushort, int> MaxAmounts { get; }

    /// <summary>
    /// Asset id of each carried item by its usable index (quality 0 for an item with quality levels), for reporting items
    /// new in the raid as Host item records.
    /// </summary>
    public IReadOnlyDictionary<ushort, long> AssetIds { get; }

    /// <summary>
    /// The body each carried item falls with, by its usable index; an item the game data has none for (all of them, with
    /// game data extracted before the bodies were) is not listed.
    /// </summary>
    public IReadOnlyDictionary<ushort, PickupBody> PickupBodies { get; }

    /// <summary>The maximum stack size of an item; 0 for items that never stack or leave the inventory, such as hand items.</summary>
    /// <param name="assetIndex">Index of the item in the usable item table.</param>
    /// <returns>The maximum amount of one stack.</returns>
    public int MaxAmount(ushort assetIndex) => MaxAmounts.GetValueOrDefault(assetIndex);

    /// <summary>
    /// The quality level of the item an asset id stands for, from 0: a weapon's tiers I to IV have an asset id each. An item
    /// without tiers has its firearm class's level, else 0.
    /// </summary>
    /// <param name="assetId">Asset id of a carried item.</param>
    /// <returns>The level.</returns>
    public int Quality(long assetId)
    {
        ushort index = checked((ushort)Definitions.UsableIndex(assetId));
        IReadOnlyList<long> levels = Carried[index].QualityAssetIds;
        return Enumerable.Range(0, levels.Count).FirstOrDefault(level => levels[level] == assetId, LowestQuality(index));
    }

    /// <summary>The quality level of an item new in the raid that nothing gives another: the lowest its item has.</summary>
    /// <param name="assetIndex">Index of the item in the usable item table.</param>
    /// <returns>The level.</returns>
    public int LowestQuality(ushort assetIndex) =>
        Carried.GetValueOrDefault(assetIndex)?.QualityAssetIds.Count > 0 ? 0 : Firearms.GetValueOrDefault(assetIndex)?.BaseQuality ?? 0;

    /// <summary>What a stack becomes when its owner extracts: a security code, for one, expires.</summary>
    /// <param name="item">The stack.</param>
    /// <returns>Usable index of the item it becomes and how many, or null when it stays what it is.</returns>
    public (ushort Index, int Amount)? OnExtraction(ContainerItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return (item.Durability <= 0 && _brokenOnExtraction.TryGetValue(item.AssetIndex, out (ushort Index, int Amount) made))
            || _onExtraction.TryGetValue(item.AssetIndex, out made)
                ? (made.Index, checked(made.Amount * item.Amount))
                : null;
    }

    /// <summary>The asset id of an item at its quality level.</summary>
    /// <param name="item">The item.</param>
    /// <returns>Its asset id, or null for an item players cannot carry.</returns>
    public long? AssetId(ContainerItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return Carried.TryGetValue(item.AssetIndex, out ItemDefinition? definition) && item.Quality < definition.QualityAssetIds.Count
            ? definition.QualityAssetIds[item.Quality]
            : AssetIds.TryGetValue(item.AssetIndex, out long asset) ? asset : null;
    }
}
