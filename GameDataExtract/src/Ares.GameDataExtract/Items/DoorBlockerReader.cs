using System.Collections.Immutable;
using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Game.Inventory;

namespace Ares.GameDataExtract.Items;

/// <summary>
/// Reads door blocker items (item classes below <c>UDoorBlockerItem</c>, such as <c>DA_Item_DoorBlocker</c>).
/// These are not <c>UDeployableItem</c> subclasses, so <see cref="DeployableItemReader"/> does not return them.
/// Only properties actually stored on the item data asset or Blueprint CDO are emitted; absent properties stay null.
/// </summary>
/// <param name="sources">The game's assets.</param>
/// <param name="classes">The item classes.</param>
internal sealed class DoorBlockerReader(ItemSources sources, ItemClasses classes)
{
    private const string ItemScript = "UDoorBlockerItem";
    private const string DataAssetScript = "UItemDataAsset";

    private readonly ArcBlueprints _blueprints = new(sources);

    /// <summary>Every door blocker item in the catalogue, ordered by technical name (ordinal).</summary>
    /// <param name="items">The catalogue.</param>
    /// <returns>The door blocker definitions.</returns>
    public ImmutableArray<DoorBlockerDefinition> Read(IEnumerable<ItemAsset> items) =>
    [
        .. items
            .Where(item => sources.Derives(item.Class.ScriptClass, ItemScript))
            .OrderBy(item => item.Row.TechnicalName, StringComparer.Ordinal)
            .Select(Definition),
    ];

    private DoorBlockerDefinition Definition(ItemAsset item)
    {
        PropertyBag defaults = classes.Defaults(item.Class);
        ExportRef target = item.Class.DefaultObject;

        return new DoorBlockerDefinition(
            item.Row.TechnicalName,
            item.Class.Path,
            item.Row.AssetId,
            sources.Flag(item.Values, DataAssetScript, "bConsumedOnUse", HealingItemDefaults.ConsumedOnUse),
            item.Row.EquipSeconds,
            item.Row.UnequipSeconds,
            sources.Number(item.Values, DataAssetScript, "ReEquipTimeFromItem", 0),
            item.Row.MaxStack,
            item.Row.Weight,
            AssetPath(target, "DeployedDoorblockerClass"),
            AssetPath(target, "PreviewPlacementDoorblockerClass_Client"),
            SoftPath(item.Values, "ItemActorClass"),
            AssetPath(target, "DeploymentEffect"),
            AssetPath(target, "CompleteSound"),
            OptionalNumber(defaults, "Range"),
            OptionalFlag(defaults, "bUseDeploymentTime"),
            OptionalNumber(defaults, "DeploymentTime"),
            OptionalNumber(defaults, "CompleteSoundDistance"));
    }

    private string? AssetPath(ExportRef target, string member) =>
        _blueprints.ScriptHolder(target, member) is ({ } own, { } package)
        && own.Get(member, default(ObjectReference)) is { Value: not 0 } reference
        && !(package.IsImportReference(reference.Value) && package.Header.Imports[-reference.Value - 1].Kind == PackageObjectKind.ScriptImport)
            ? (sources.Packages.Reference(package, reference.Value) ?? throw new InvalidDataException($"{target.Path}: {member} cannot be resolved")).Path
            : null;

    private static string? SoftPath(PropertyBag values, string member) =>
        values.Contains(member) && values.Get<object?>(member) is SoftObjectPath { IsNull: false } soft ? soft.Path : null;

    private double? OptionalNumber(PropertyBag values, string member) =>
        values.Contains(member) ? sources.Number(values, ItemScript, member) : null;

    private bool? OptionalFlag(PropertyBag values, string member) =>
        values.Contains(member) ? sources.Flag(values, ItemScript, member, false) : null;
}
