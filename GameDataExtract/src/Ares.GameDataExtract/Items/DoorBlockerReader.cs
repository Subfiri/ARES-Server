using System.Collections.Immutable;
using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Game.Inventory;

namespace Ares.GameDataExtract.Items;

/// <summary>
/// Reads the Door Blockers of the catalogue (<see cref="DoorBlockerDefinition"/>): every item whose class derives from
/// <c>UDoorBlockerItem</c>, with the members of its class default object, or what the script class sets where its chain stores none.
/// </summary>
/// <param name="sources">The game's assets.</param>
/// <param name="classes">The item classes.</param>
internal sealed class DoorBlockerReader(ItemSources sources, ItemClasses classes)
{
    private const string Script = "UDoorBlockerItem";
    private const string DataAssetScript = "UItemDataAsset";
    private const string ActorClassMember = "DeployedDoorblockerClass";

    private readonly ArcBlueprints _blueprints = new(sources);

    /// <summary>Every Door Blocker of the catalogue, ordered by technical name (ordinal).</summary>
    /// <param name="items">The catalogue.</param>
    /// <exception cref="InvalidDataException">A class default object cannot be read, or names nothing to hang on the door.</exception>
    public ImmutableArray<DoorBlockerDefinition> Read(IEnumerable<ItemAsset> items) =>
    [
        .. items.Where(item => sources.Derives(item.Class.ScriptClass, Script))
            .OrderBy(item => item.Row.TechnicalName, StringComparer.Ordinal)
            .Select(Definition),
    ];

    private DoorBlockerDefinition Definition(ItemAsset item)
    {
        PropertyBag values = classes.Defaults(item.Class);
        return new DoorBlockerDefinition(
            item.Row.TechnicalName,
            item.Class.Path,
            Actor(item).Path,
            sources.Number(values, Script, "Range", 300),
            sources.Flag(values, Script, "bUseDeploymentTime", true) ? sources.Number(values, Script, "DeploymentTime", 1) : 0,
            sources.Flag(item.Values, DataAssetScript, "bConsumedOnUse", HealingItemDefaults.ConsumedOnUse),
            sources.Flag(values, Script, "bWalkOnPrimaryUse", HealingItemDefaults.WalkOnPrimaryUse),
            sources.Flag(values, Script, "bBlockSprintDuringPrimaryUse", HealingItemDefaults.BlockSprintDuringPrimaryUse));
    }

    private ExportRef Actor(ItemAsset item) =>
        _blueprints.ScriptHolder(item.Class.DefaultObject, ActorClassMember) is ({ } own, { } package)
            && own.Get(ActorClassMember, default(ObjectReference)) is { Value: not 0 } reference
            && sources.Packages.Reference(package, reference.Value) is { } actor
            ? actor
            : throw new InvalidDataException($"{item.Class.Path} hangs nothing on a door");
}
