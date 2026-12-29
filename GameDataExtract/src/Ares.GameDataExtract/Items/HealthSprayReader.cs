using System.Collections.Immutable;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Game.Inventory;

namespace Ares.GameDataExtract.Items;

/// <summary>
/// Reads the sprays that heal (<see cref="HealthSprayDefinition"/>): every item of the catalogue whose class derives from
/// <c>UHealthSpray</c>, with the members of its class default object, or what the script class sets where its chain stores none, and the
/// collision of the shape it sprays with.
/// </summary>
/// <param name="sources">The game's assets.</param>
/// <param name="classes">The item classes.</param>
internal sealed class HealthSprayReader(ItemSources sources, ItemClasses classes)
{
    private const string SprayScript = "UHealthSpray";
    private const string DataAssetScript = "UItemDataAsset";

    private readonly SprayShapes _shapes = new(sources);

    /// <summary>Every spray that heals of the catalogue, ordered by technical name (ordinal).</summary>
    /// <param name="items">The catalogue.</param>
    /// <returns>The sprays.</returns>
    /// <exception cref="InvalidDataException">A spray or its shape does not decode as expected.</exception>
    public ImmutableArray<HealthSprayDefinition> Read(IEnumerable<ItemAsset> items) =>
    [
        .. items.Where(item => sources.Derives(item.Class.ScriptClass, SprayScript))
            .OrderBy(item => item.Row.TechnicalName, StringComparer.Ordinal)
            .Select(item => Definition(sources, item.Row.TechnicalName, item.Class.Path, classes.Defaults(item.Class), item.Values, _shapes.Balls(item.Class))),
    ];

    /// <summary>A spray from the resolved class default object of its item class and the members of its item asset.</summary>
    /// <param name="sources">The game's assets.</param>
    /// <param name="technicalName">The item's technical name.</param>
    /// <param name="itemClass">The item's class path.</param>
    /// <param name="values">The class default object.</param>
    /// <param name="asset">The item asset.</param>
    /// <param name="balls">What the shape it sprays with is made of.</param>
    /// <returns>The spray.</returns>
    /// <exception cref="InvalidDataException">A member holds a value of the wrong type, or walls stop the spray.</exception>
    public static HealthSprayDefinition Definition(ItemSources sources, string technicalName, string itemClass, PropertyBag values, PropertyBag asset,
        ImmutableArray<SprayBall> balls)
    {
        if (Flag("bLimitFromCollision", false))
        {
            throw new InvalidDataException($"Walls stop the spray of {technicalName}, which is not read");
        }

        return new HealthSprayDefinition(
            technicalName,
            itemClass,
            -Number("DamagePerApplication", -1),
            Number("HealingEffectPeriod", 0.1),
            sources.Number(asset, DataAssetScript, "DurabilityConsumedPerSecondWhileUsed", 0),
            sources.Number(asset, DataAssetScript, "DurabilityConsumedPerSecondWhileSecondaryUsed", 0),
            Flag("bWalkOnPrimaryUse", false),
            Flag("bWalkOnSecondaryUse", false),
            Flag("bBlockSprintDuringPrimaryUse", true),
            SprayShapes.Reach(sources, SprayScript, values, balls));

        double Number(string member, double fallback) => sources.Number(values, SprayScript, member, fallback);

        bool Flag(string member, bool fallback) => sources.Flag(values, SprayScript, member, fallback);
    }
}
