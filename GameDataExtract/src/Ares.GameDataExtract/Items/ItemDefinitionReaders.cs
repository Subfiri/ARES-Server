using System.Collections.Immutable;
using Ares.GameDataExtract.Properties;
using Ares.GameDataExtract.Registry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Skills;

namespace Ares.GameDataExtract.Items;

/// <summary>
/// Reads the per-class item tables: weapon mods (item classes deriving from <c>UWeaponModItem</c>) and shields (the classes
/// of armor items) from their class default objects, augments and loadout frames from their data assets. A shield's armor
/// zones are stored whole (an array), its charge-up config member by member over the struct's defaults, its speeds in its
/// quality set (<see cref="ShieldSpeedReader"/>). Firearms have a reader of their own (see <see cref="FirearmReader"/>).
/// </summary>
internal static class ItemDefinitionReaders
{
    private const string ModScriptClass = "UWeaponModItem";
    private const string ModSlotsMember = "ModSlots";
    private const string ModSlotMember = "ModSlotAsset";
    private const string AugmentScriptClass = "UAugmentItemDataAsset";
    private const string AttachedSkillsMember = "AttachedSkills";
    private const string IntegratedItemsMember = "IntegratedItems";
    private const string ArmorZonesMember = "ArmorZones";
    private const string ChargeUpMember = "EquipChargeUpConfig";
    private const string ArmorZonePrefix = "EArmorZone::";

    /// <summary>Every weapon mod class of the catalogue's items, ordered by class path (ordinal).</summary>
    /// <exception cref="InvalidDataException">What a mod changes cannot be read, or it names no mod slot.</exception>
    public static ImmutableArray<WeaponModDefinition> WeaponMods(ItemSources sources, InventoryStructures structures, WeaponModifierReader modifiers, IEnumerable<ItemAsset> items)
    {
        return [.. DistinctClasses(items.Where(item => sources.Derives(item.Class.ScriptClass, ModScriptClass)))
            .Select(type => new WeaponModDefinition(type.Path, ModSlot(sources, structures, type), modifiers.Mod(type)))];
    }

    /// <summary>Every shield class of the catalogue's armor items, ordered by class path (ordinal).</summary>
    public static ImmutableArray<ShieldDefinition> Shields(ItemSources sources, ItemClasses classes, IEnumerable<ItemAsset> items)
    {
        return [.. DistinctClasses(items.Where(item => item.Row.Category == ItemCategory.Armor)).Select(type =>
        {
            PropertyBag values = classes.Defaults(type);
            string script = type.ScriptClass;
            PropertyBag? chargeUp = values.Get<PropertyBag?>(ChargeUpMember, null);
            ShieldSpeeds speeds = ShieldSpeedReader.Read(sources, classes, type, values);
            return new ShieldDefinition(type.Path,
                sources.Number(values, script, "MaxArmorHealth"),
                sources.Number(values, script, "DamageMitigationPerPlate"),
                sources.Number(values, script, "DurabilityLossFromArmorDamage", ShieldItemDefaults.DurabilityLossFromArmorDamage),
                values.Contains(ArmorZonesMember) ? [.. values.Get<object[]>(ArmorZonesMember).Select(Zone)] : ShieldItemDefaults.ArmorZones,
                new ShieldChargeUp(
                    ChargeUpNumber(chargeUp, "ArmorPerSecond", ShieldItemDefaults.ChargeUpArmorPerSecond),
                    ChargeUpNumber(chargeUp, "ReceivePeriod", ShieldItemDefaults.ChargeUpReceivePeriod),
                    ChargeUpNumber(chargeUp, "InitialExtraDelay", ShieldItemDefaults.ChargeUpInitialExtraDelay)),
                speeds.Run, speeds.Sprint,
                sources.Flag(values, script, "bAllowMobileRepair", ShieldItemDefaults.AllowMobileRepair));
        })];
    }

    /// <summary>Every augment of the catalogue, by usable index.</summary>
    public static ImmutableArray<AugmentDefinition> Augments(ItemSources sources, InventoryStructures structures, IReadOnlyCollection<ItemAsset> items)
    {
        Dictionary<string, RegistryAsset> skillAssets = sources.AssetsOf(CharacterSkillAssets.DataAssetClass)
            .ToDictionary(asset => asset.PackageName, StringComparer.Ordinal);
        Dictionary<string, long> itemIds = items.ToDictionary(item => item.Asset.PackageName, item => item.Row.AssetId, StringComparer.Ordinal);
        return [.. items.Where(item => item.Asset.ClassPath == ItemAssetSchemas.AugmentItemDataAssetClass).Select(item => new AugmentDefinition(
            item.Row.TechnicalName,
            item.Row.AssetId,
            structures.Referenced(item.Package, item.Values, "LoadoutFrameDataAsset").AssetId,
            sources.Number(item.Values, AugmentScriptClass, "MaxWeight", ItemDataRules.DefaultAugmentMaxWeight))
        {
            AttachedSkillAssetIds = AttachedSkills(sources, skillAssets, item),
            IntegratedItemAssetIds = IntegratedItems(itemIds, item),
        })];
    }

    private static long[] IntegratedItems(Dictionary<string, long> itemIds, ItemAsset item)
    {
        if (!item.Values.Contains(IntegratedItemsMember))
        {
            return [];
        }

        return
        [
            .. item.Values.Get<object[]>(IntegratedItemsMember).Cast<PropertyBag>()
                .Select(integrated => ItemSources.ImportedPackage(item.Package, integrated.Get<ObjectReference>("ItemDataAsset")))
                .Select(packageName => itemIds.TryGetValue(packageName, out long id)
                    ? id
                    : throw new InvalidDataException($"{item.Row.TechnicalName} has {packageName} built in, which is not an item of the catalogue")),
        ];
    }

    private static long[] AttachedSkills(ItemSources sources, Dictionary<string, RegistryAsset> skillAssets, ItemAsset item)
    {
        if (!item.Values.Contains(AttachedSkillsMember))
        {
            return [];
        }

        List<long> ids = [];
        foreach (ObjectReference reference in item.Values.Get<object[]>(AttachedSkillsMember).Cast<ObjectReference>())
        {
            if (reference.IsNull)
            {
                continue;
            }

            string packageName = ItemSources.ImportedPackage(item.Package, reference);
            if (!skillAssets.TryGetValue(packageName, out RegistryAsset? skillAsset))
            {
                throw new InvalidDataException($"{item.Row.TechnicalName} attaches {packageName}, which is not a character skill asset");
            }

            ids.Add(sources.PersistenceId(sources.Package(skillAsset), sources.ReadAsset(skillAsset)));
        }

        return [.. ids];
    }

    /// <summary>Every loadout frame of the registry, ordered by technical name (ordinal).</summary>
    public static ImmutableArray<LoadoutFrameDefinition> LoadoutFrames(InventoryStructures structures)
    {
        return [.. structures.PackagesOf(InventoryStructures.LoadoutFrameClass)
            .Select(structures.Get)
            .OrderBy(frame => frame.Asset.AssetName, StringComparer.Ordinal)
            .Select(frame => new LoadoutFrameDefinition(frame.Asset.AssetName, frame.AssetId,
            [
                .. InventoryStructures.Containers(frame).Select(container => new LoadoutFrameContainer(
                    container.Get<byte>("Type", 0),
                    structures.Referenced(frame.Package, container, "ContainerSlotDataAsset").AssetId)),
            ]))];
    }

    /// <summary>Asset ids of the mod slot assets a weapon class's <c>ModSlots</c> name, in slot order.</summary>
    internal static long[] ModSlots(ItemSources sources, InventoryStructures structures, ItemClass type)
    {
        return sources.Holder(type.DefaultObject, ModSlotsMember) is ({ } own, { } package)
            ? [.. own.Get<object[]>(ModSlotsMember).Cast<PropertyBag>().Select(slot => structures.Referenced(package, slot, ModSlotMember).AssetId)]
            : [];
    }

    /// <summary>An armor zone as a block stores it: its enum name or its value.</summary>
    /// <exception cref="InvalidDataException">The value is not a known armor zone.</exception>
    internal static ArmorZone Zone(object value) => value switch
    {
        string name when name.StartsWith(ArmorZonePrefix, StringComparison.Ordinal)
            && Enum.TryParse(name[ArmorZonePrefix.Length..], ignoreCase: false, out ArmorZone zone) && Enum.IsDefined(zone) => zone,
        byte number when Enum.IsDefined((ArmorZone)number) => (ArmorZone)number,
        _ => throw new InvalidDataException($"Unknown armor zone {value}"),
    };

    /// <summary>The asset id of the slot a mod fits: most mods name the slot's id asset instead of the slot itself.</summary>
    private static long ModSlot(ItemSources sources, InventoryStructures structures, ItemClass type)
    {
        if (sources.Holder(type.DefaultObject, ModSlotMember) is not ({ } own, { } package))
        {
            throw new InvalidDataException($"{type.Path} names no mod slot");
        }

        string slot = ItemSources.ImportedPackage(package, own.Get<ObjectReference>(ModSlotMember));
        return sources.PersistenceIdOf(slot) ?? structures.Get(slot).AssetId;
    }

    private static double ChargeUpNumber(PropertyBag? config, string member, double fallback) => config?.Get<object?>(member, null) switch
    {
        null => fallback,
        double value => value,
        float value => value,
        { } other => throw new InvalidDataException($"{ChargeUpMember}.{member} holds a {other.GetType().Name}, not a number"),
    };

    private static IEnumerable<ItemClass> DistinctClasses(IEnumerable<ItemAsset> items) =>
        items.Select(item => item.Class).DistinctBy(type => type.Path).OrderBy(type => type.Path, StringComparer.Ordinal);
}
