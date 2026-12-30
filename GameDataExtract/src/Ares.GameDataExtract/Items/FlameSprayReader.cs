using System.Collections.Immutable;
using Ares.GameDataExtract.Characters;
using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;

namespace Ares.GameDataExtract.Items;

/// <summary>
/// Reads the sprays that burn (<see cref="FlameSprayDefinition"/>): every item of the catalogue whose class derives from
/// <c>UOffensiveSpray</c>, with the members of its class default object, or what the script class sets where its chain stores none, the
/// effect it applies and the shape it sprays with.
/// </summary>
/// <param name="sources">The game's assets.</param>
/// <param name="classes">The item classes.</param>
internal sealed class FlameSprayReader(ItemSources sources, ItemClasses classes)
{
    private const string SprayScript = "UOffensiveSpray";
    private const string DataAssetScript = "UItemDataAsset";
    private const string EffectMember = "SprayGameplayEffect";

    private readonly SprayShapes _shapes = new(sources);
    private readonly GameplayEffectReader _effects = new(sources);
    private readonly DamageEffectReader _damage = new(sources);

    /// <summary>Every spray that burns of the catalogue, ordered by technical name (ordinal).</summary>
    /// <param name="items">The catalogue.</param>
    /// <returns>The sprays.</returns>
    /// <exception cref="InvalidDataException">A spray, its effect or its shape does not decode as expected.</exception>
    public ImmutableArray<FlameSprayDefinition> Read(IEnumerable<ItemAsset> items) =>
    [
        .. items.Where(item => sources.Derives(item.Class.ScriptClass, SprayScript))
            .OrderBy(item => item.Row.TechnicalName, StringComparer.Ordinal)
            .Select(item => Definition(sources, item.Row.TechnicalName, item.Class.Path, classes.Defaults(item.Class), item.Values, Burn(item.Class),
                _shapes.Balls(item.Class), _shapes.PartBalls(item.Class))),
    ];

    /// <summary>A spray from the resolved class default object of its item class and the members of its item asset.</summary>
    /// <param name="sources">The game's assets.</param>
    /// <param name="technicalName">The item's technical name.</param>
    /// <param name="itemClass">The item's class path.</param>
    /// <param name="values">The class default object.</param>
    /// <param name="asset">The item asset.</param>
    /// <param name="burn">The effect it applies.</param>
    /// <param name="balls">What the shape it sprays with is made of.</param>
    /// <param name="partBalls">What it looks for the parts of an ARC with.</param>
    /// <returns>The spray.</returns>
    /// <exception cref="InvalidDataException">
    /// A member holds a value of the wrong type, walls do not stop the spray, it does not look for the parts of an ARC, or its effect is
    /// not one that burns for as long as the spray reaches its target.
    /// </exception>
    public static FlameSprayDefinition Definition(ItemSources sources, string technicalName, string itemClass, PropertyBag values, PropertyBag asset,
        BurningEffect burn, ImmutableArray<SprayBall> balls, ImmutableArray<SprayBall> partBalls)
    {
        if (!Flag("bLimitFromCollision", true) || !Flag("bTargetParts", true))
        {
            throw new InvalidDataException($"The spray of {technicalName} goes through walls or hits ARCs as a whole, which is not read");
        }

        return burn.Definition is { DurationPolicy: GameplayEffectDurationPolicy.Infinite, IsPeriodic: true }
            ? new FlameSprayDefinition(
                technicalName,
                itemClass,
                burn,
                sources.Number(asset, DataAssetScript, "DurabilityConsumedPerSecondWhileUsed", 0),
                Flag("bWalkOnPrimaryUse", false),
                Flag("bBlockSprintDuringPrimaryUse", true),
                SprayShapes.Reach(sources, SprayScript, values, balls),
                partBalls)
            : throw new InvalidDataException($"{burn.Definition.EffectClass} of {technicalName} does not burn until it is removed");

        bool Flag(string member, bool fallback) => sources.Flag(values, SprayScript, member, fallback);
    }

    private BurningEffect Burn(ItemClass type)
    {
        if (sources.Holder(type.DefaultObject, EffectMember) is not ({ } own, { } package)
            || sources.Packages.Reference(package, own.Get<ObjectReference>(EffectMember).Value) is not { } effect)
        {
            throw new InvalidDataException($"{type.Path} names no {EffectMember}");
        }

        return _damage.Read(effect) is [{ Type: ArcDamageType.Thermal } damage]
            ? new BurningEffect(_effects.Read(effect), Math.Round(damage.Amount, 4))
            : throw new InvalidDataException($"{effect.Path} deals something else than thermal damage");
    }
}
