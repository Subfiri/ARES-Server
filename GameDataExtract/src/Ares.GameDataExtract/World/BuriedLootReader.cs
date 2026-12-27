using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads the loot that lies buried on the maps (<see cref="BuriedLoot"/>): how its containers are dug up and what waits in them,
/// the mine that can be there, and the metal detectors that find them.
/// </summary>
/// <param name="items">The game's item assets.</param>
/// <param name="classes">The item classes.</param>
/// <param name="sources">The packages and script layouts of world actors.</param>
internal sealed class BuriedLootReader(ItemSources items, ItemClasses classes, MapRuleSources sources)
{
    private const string ClassSuffix = "_C";
    private const string DefaultPrefix = "Default__";
    private const string DataAssetScript = "UItemDataAsset";
    private const int Digits = 4;

    private readonly ComponentReader _components = new(items.Packages);
    private readonly ArcExplosionReader _explosions = new(items);

    /// <summary>The containers, the mine and the detectors.</summary>
    /// <param name="catalogue">The item catalogue.</param>
    /// <exception cref="InvalidDataException">A Blueprint does not decode as expected.</exception>
    public BuriedLoot Read(IEnumerable<ItemAsset> catalogue) => new(
        [
            .. items.Registry.Assets.Select(asset => asset.PackageName).Distinct(StringComparer.Ordinal)
                .Where(package => package[(package.LastIndexOf('/') + 1)..].StartsWith(BuriedLootClasses.ContainerPrefix, StringComparison.Ordinal))
                .Order(StringComparer.Ordinal).Select(package => Container(sources.Load(package))),
        ],
        Mine(sources.Load(StepOnMineClasses.Blueprint)),
        [
            .. catalogue.Where(item => items.Derives(item.Class.ScriptClass, MetalDetectorDefaults.ScriptClass))
                .OrderBy(item => item.Row.TechnicalName, StringComparer.Ordinal).Select(Detector),
        ]);

    private BuriedContainer Container(CookedPackage blueprint)
    {
        ExportRef dig = BeaconContainerReader.Component(blueprint, BuriedLootClasses.DigInteraction);
        ExportRef defaults = Default(blueprint);
        PropertyBag settings = sources.Members(defaults, BuriedLootClasses.SingleItem, BuriedLootClasses.TrapChance);
        return new BuriedContainer(
            ClassPath(blueprint),
            BunkerInteractionReader.Read(sources, dig),
            Place(dig),
            sources.Members(dig, ExtractorClasses.PersistHoldProgress).Get(ExtractorClasses.PersistHoldProgress, false),
            settings.Get(BuriedLootClasses.TrapChance, BuriedLootClasses.DefaultTrapChance),
            [.. Traps(defaults)],
            settings.Get(BuriedLootClasses.SingleItem, false) ? ItemTable(defaults) : null);
    }

    // The one table a container that gives a single item draws it from.
    private string ItemTable(ExportRef defaults) =>
        sources.Nearest(defaults, BuriedLootClasses.LootConfig) is ({ } values, { } package)
        && values.Get<PropertyBag>(BuriedLootClasses.LootConfig).Get<object[]>(BuriedLootClasses.TablePools, []) is [PropertyBag pool]
        && pool.Get<object[]>(BuriedLootClasses.PoolTables, []) is [PropertyBag entry]
        && sources.Packages.Reference(package, entry.Get(BuriedLootClasses.PoolTable, default(ObjectReference)).Value) is { } table
            ? table.Export.Name
            : throw new InvalidDataException($"{defaults.Path} does not draw its item from one table");

    private IEnumerable<BuriedTrap> Traps(ExportRef defaults)
    {
        if (sources.Nearest(defaults, BuriedLootClasses.Traps) is not ({ } values, { } package))
        {
            yield break;
        }

        foreach (PropertyBag trap in values.Get<object[]>(BuriedLootClasses.Traps, []).Cast<PropertyBag>())
        {
            string? enemy = Reference(trap, BuriedLootClasses.TrapEnemy)?.Export.Name;
            string? mine = Reference(trap, BuriedLootClasses.TrapWorldItem)?.Package.Name;
            if (enemy is null == mine is null || mine is not (null or StepOnMineClasses.Blueprint))
            {
                throw new InvalidDataException($"{defaults.Path} has a trap that is neither an ARC nor the mine: {enemy ?? mine ?? "nothing"}");
            }

            yield return new BuriedTrap(trap.Get(BuriedLootClasses.TrapWeight, 1.0), enemy);
        }

        yield break;

        ExportRef? Reference(PropertyBag trap, string member) => sources.Packages.Reference(package, trap.Get(member, default(ObjectReference)).Value);
    }

    private StepOnMine Mine(CookedPackage blueprint)
    {
        PropertyBag settings = sources.Members(Default(blueprint), StepOnMineClasses.BlastOffset, StepOnMineClasses.Countdown);
        ExportRef disarm = BeaconContainerReader.Component(blueprint, StepOnMineClasses.DisarmInteraction);
        ExportRef touch = BeaconContainerReader.Component(blueprint, StepOnMineClasses.TouchComponent);
        ComponentShape capsule = _components.Shape(touch.Package, touch.Export, CollisionComponentKind.Capsule);
        ExportRef damage = BeaconContainerReader.Component(blueprint, StepOnMineClasses.DamageComponent);
        ExportRef sphere = sources.Nearest(damage, EmperorBeaconClasses.DamageArea) is { } stored
            && sources.Packages.Reference(stored.Package, stored.Values.Get(EmperorBeaconClasses.DamageArea, default(ObjectReference)).Value) is { } found
                ? found
                : throw new InvalidDataException($"{damage.Path} has no {EmperorBeaconClasses.DamageArea}");
        return new StepOnMine(
            ClassPath(blueprint),
            settings.Get(StepOnMineClasses.Countdown, StepOnMineClasses.DefaultCountdown),
            sources.Members(BeaconContainerReader.Component(blueprint, StepOnMineClasses.HealthComponent), StepOnMineClasses.MaxHealth)
                .Get(StepOnMineClasses.MaxHealth, StepOnMineClasses.DefaultHealth),
            new MineTouch(Place(touch).Location, capsule.Radius, capsule.HalfHeight),
            BunkerInteractionReader.Read(sources, disarm),
            Place(disarm),
            _explosions.AreaOf(sphere),
            settings.Get(StepOnMineClasses.BlastOffset, default(Vector3D)),
            Damage(damage));
    }

    // The effect the mine's blast applies says its damage itself.
    private ArcAttackDamage Damage(ExportRef component)
    {
        ExportRef effect = sources.Nearest(component, EmperorBeaconClasses.DamageEffects) is ({ } values, { } package)
            && values.Get<object[]>(EmperorBeaconClasses.DamageEffects, []) is [PropertyBag applied]
            && sources.Packages.Reference(package, applied.Get(StepOnMineClasses.Effect, default(ObjectReference)).Value) is { } type
                ? type
                : throw new InvalidDataException($"{component.Path} does not apply one effect");
        return sources.Members(Default(effect.Package), StepOnMineClasses.EffectDamage).Get<object[]>(StepOnMineClasses.EffectDamage, []) is [PropertyBag dealt]
            && (ArcDamageType)dealt.Get<byte>("Type", 0) is var kind && Enum.IsDefined(kind)
                ? new ArcAttackDamage(kind, ArcDamageModelReader.Number(dealt, "Value", 0))
                : throw new InvalidDataException($"{effect.Path} does more than damage of one type");
    }

    private MetalDetector Detector(ItemAsset item)
    {
        const string Script = MetalDetectorDefaults.ScriptClass;
        PropertyBag values = classes.Defaults(item.Class);
        return new MetalDetector(
            item.Row.TechnicalName,
            items.Number(values, Script, "MinDetectionRange", MetalDetectorDefaults.NearRange),
            items.Number(values, Script, "MaxDetectionRange", MetalDetectorDefaults.FarRange),
            items.Number(values, Script, "ActivationCost", MetalDetectorDefaults.ActivationCost),
            items.Number(values, Script, "ContinuousCost", MetalDetectorDefaults.PowerPerSecond),
            items.Number(item.Values, DataAssetScript, "DurabilityConsumedOnUse"),
            items.Number(item.Values, DataAssetScript, "DurabilityConsumedPerSecondWhileUsed"),
            items.Flag(values, Script, "bCalculateDetectionAngle", false),
            items.Flag(values, Script, "bWalkOnPrimaryUse", MetalDetectorDefaults.WalkOnPrimaryUse));
    }

    private HuskPlace Place(ExportRef component)
    {
        (Vector3D location, Rotator rotation) = PlacedRoot.Read(_components.Scenes, component, tilted: true);
        return new HuskPlace(DecimalRounding.Round(location, Digits), rotation.Yaw);
    }

    private ExportRef Default(CookedPackage blueprint) => sources.Export(blueprint.Name, $".{DefaultPrefix}{Leaf(blueprint)}{ClassSuffix}");

    private static string ClassPath(CookedPackage blueprint) => $"{blueprint.Name}.{Leaf(blueprint)}{ClassSuffix}";

    private static string Leaf(CookedPackage blueprint) => blueprint.Name[(blueprint.Name.LastIndexOf('/') + 1)..];
}
