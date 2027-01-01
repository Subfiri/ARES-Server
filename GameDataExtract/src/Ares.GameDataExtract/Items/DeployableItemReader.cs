using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Game.Inventory;

namespace Ares.GameDataExtract.Items;

/// <summary>Reads what the items have in common that a raider puts down (item classes below <c>UDeployableItem</c>).</summary>
/// <param name="sources">The game's assets.</param>
/// <param name="classes">The item classes.</param>
internal sealed class DeployableItemReader(ItemSources sources, ItemClasses classes)
{
    private const string ItemScript = "UDeployableItem";
    private const string DataAssetScript = "UItemDataAsset";
    private const string StrategyScript = "UDeployableItemDefaultPlacementStrategy";
    private const string ActorClassMember = "DeployableActorClass";
    private const string StrategyMember = "PlacementStrategy";
    private const string PreviewMember = "PreviewMeshActorClass";

    // Flags set their hold in their own script class.
    private const string FlagScript = "UFlagItem";
    private const double FlagHoldDuration = 1;

    private readonly ArcBlueprints _blueprints = new(sources);

    /// <summary>The items of the catalogue a raider puts down, ordered by technical name (ordinal), with the Blueprint class of what then stands there.</summary>
    /// <param name="items">The catalogue.</param>
    public IEnumerable<(ItemAsset Item, ExportRef Actor)> Items(IEnumerable<ItemAsset> items) => items
        .Where(item => sources.Derives(item.Class.ScriptClass, ItemScript))
        .OrderBy(item => item.Row.TechnicalName, StringComparer.Ordinal)
        .Select(item => (Item: item, Actor: Class(item.Class.DefaultObject, ActorClassMember)))
        .Where(entry => entry.Actor is not null)
        .Select(entry => (entry.Item, entry.Actor!.Value));

    /// <summary>How <paramref name="item"/> is put down.</summary>
    public DeployableUse Use(ItemAsset item)
    {
        PropertyBag values = classes.Defaults(item.Class);
        bool flag = sources.Derives(item.Class.ScriptClass, FlagScript);
        return new DeployableUse(
            sources.Number(values, ItemScript, "DeployRange", JumpMineDefaults.DeployRange),
            sources.Flag(values, ItemScript, "bUseDeploymentTime", flag) ? sources.Number(values, ItemScript, "DeploymentTime", flag ? FlagHoldDuration : 0) : 0,
            sources.Number(values, ItemScript, "CooldownAfterDeploy", JumpMineDefaults.Cooldown),
            sources.Flag(item.Values, DataAssetScript, "bConsumedOnUse", HealingItemDefaults.ConsumedOnUse),
            sources.Flag(values, ItemScript, "bWalkOnPrimaryUse", HealingItemDefaults.WalkOnPrimaryUse),
            sources.Flag(values, ItemScript, "bBlockSprintDuringPrimaryUse", HealingItemDefaults.BlockSprintDuringPrimaryUse))
        {
            RemoteTrigger = sources.Flag(values, ItemScript, "bRemoteTrigger", false),
            UsableWhenPutDown = sources.Flag(item.Values, DataAssetScript, "bSecondaryUsableWhileConsumed", false),
        };
    }

    /// <summary>The Blueprint class that says where <paramref name="item"/> can be put down.</summary>
    /// <exception cref="InvalidDataException">The item has none of its own.</exception>
    public ExportRef Strategy(ItemAsset item) =>
        Class(item.Class.DefaultObject, StrategyMember) ?? throw new InvalidDataException($"{item.Class.Path} has no placement strategy of its own");

    /// <summary>The Blueprint class that shows <paramref name="item"/> where it is about to stand.</summary>
    /// <exception cref="InvalidDataException">The item has none.</exception>
    public ExportRef Preview(ItemAsset item) =>
        Class(item.Class.DefaultObject, PreviewMember) ?? throw new InvalidDataException($"{item.Class.Path} shows nothing before it is put down");

    /// <summary>The values of the class default of a placement strategy.</summary>
    public PropertyBag Values(ExportRef strategy) => sources.Defaults.Resolve(ArcBlueprints.ClassDefault(strategy));

    /// <summary>Where an item can be put down by the <paramref name="values"/> of its strategy.</summary>
    /// <param name="values">The values.</param>
    /// <param name="usual">What the script of the strategy sets, for the members the Blueprint leaves alone.</param>
    public DeployPlacementRules Placement(PropertyBag values, DeployPlacementRules usual) => new(
        usual.Range,
        sources.Flag(values, StrategyScript, "bAlignToSurface", usual.AlignToSurface),
        sources.Flag(values, StrategyScript, "bAlignForwardWithCamera", usual.AlignWithAim),
        sources.Flag(values, StrategyScript, "bLevelSurfacesOnly", usual.LevelOnly),
        sources.Number(values, StrategyScript, "LevelSurfaceMaxAngleDegrees", usual.MostSlope),
        sources.Number(values, StrategyScript, "GroundTraceDistance", usual.GroundTrace),
        sources.Number(values, StrategyScript, "SurfaceOffset", usual.SurfaceOffset));

    // The Blueprint class a member names; null when nothing sets it, or sets it to none or to a script class.
    private ExportRef? Class(ExportRef target, string member) =>
        _blueprints.ScriptHolder(target, member) is ({ } own, { } package) && own.Get(member, default(ObjectReference)) is { Value: not 0 } reference
            && !(package.IsImportReference(reference.Value) && package.Header.Imports[-reference.Value - 1].Kind == PackageObjectKind.ScriptImport)
            ? sources.Packages.Reference(package, reference.Value) ?? throw new InvalidDataException($"{target.Path}: {member} cannot be resolved")
            : null;
}

/// <summary>How a raider puts an item down.</summary>
/// <param name="Range">Farthest the place may be from the eyes, in centimetres.</param>
/// <param name="HoldDuration">Seconds the use button is held; 0 when it is put down at once.</param>
/// <param name="Cooldown">Seconds between two.</param>
/// <param name="ConsumedOnUse">Whether one put down is taken from the stack.</param>
/// <param name="WalkOnPrimaryUse">Whether the raider can only walk during the hold.</param>
/// <param name="BlockSprintDuringPrimaryUse">Whether the raider cannot sprint during the hold.</param>
internal sealed record DeployableUse(double Range, double HoldDuration, double Cooldown, bool ConsumedOnUse, bool WalkOnPrimaryUse, bool BlockSprintDuringPrimaryUse)
{
    /// <summary>Whether the second use of the item sets off all of the raider's that stand in the world.</summary>
    public bool RemoteTrigger { get; init; }

    /// <summary>Whether that second use still works once the last one of the stack is put down.</summary>
    public bool UsableWhenPutDown { get; init; }
}
