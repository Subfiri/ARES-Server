using System.Collections.Immutable;
using Ares.GameDataExtract.Blueprints;
using Ares.GameDataExtract.Bodies;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.GameDataExtract.World;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Items;

/// <summary>
/// Reads the barricades of the catalogue (<see cref="BarricadeDefinition"/>): every item that puts up a barricade. How long it is
/// held and where it goes is in the item class and its placement strategy, the room it needs in the actor that shows it before it
/// is up, the rest, with how it is dismantled, in what then stands there.
/// </summary>
/// <param name="sources">The game's assets.</param>
/// <param name="classes">The item classes.</param>
/// <param name="maps">Reads the interaction that dismantles one.</param>
internal sealed class BarricadeReader(ItemSources sources, ItemClasses classes, MapRuleSources maps)
{
    private const string StrategyScript = "UDeployableItemSnappingPlacementStrategy";
    private const string HealthScript = "HealthWorldItemComponent";
    private const string StaticMeshComponent = "/Script/Engine.StaticMeshComponent";
    private const string TriggersMember = "ServerTriggers";

    // The timed step that takes away a barricade without health.
    private const string Broken = "OnDestroy";

    // The functions of its Blueprint that a timer calls once it has unfolded, and once it has folded up again.
    private const string Unfolded = "OnAnimationFinished";
    private const string FoldedUp = "SpawnPickupAndDestroy";

    private readonly DeployableItemReader _deployables = new(sources, classes);
    private readonly ArcBlueprints _blueprints = new(sources);
    private readonly ComponentReader _components = new(sources.Packages);
    private readonly BodyLibrary _bodies = new(sources.Packages, CollisionTraceFlag.UseDefault);

    /// <summary>Every barricade of the catalogue, ordered by technical name (ordinal).</summary>
    /// <param name="items">The catalogue.</param>
    /// <returns>The barricades.</returns>
    /// <exception cref="InvalidDataException">A barricade does not decode as expected.</exception>
    public ImmutableArray<BarricadeDefinition> Read(IEnumerable<ItemAsset> items) =>
    [
        .. _deployables.Items(items)
            .Where(entry => _blueprints.ScriptClass(entry.Actor) == ClassPaths.BarricadeWorldItem)
            .Select(entry => Definition(entry.Item, entry.Actor)),
    ];

    private BarricadeDefinition Definition(ItemAsset item, ExportRef barricade)
    {
        DeployableUse use = _deployables.Use(item);
        PropertyBag strategy = _deployables.Values(_deployables.Strategy(item));
        PropertyBag health = _blueprints.ScriptMembers(_blueprints.Template(barricade, $"/Script/Angelscript.{HealthScript}") ?? throw Missing(barricade, "health"));
        return new BarricadeDefinition(
            item.Row.TechnicalName,
            item.Class.Path,
            barricade.Path,
            use.HoldDuration,
            use.Cooldown,
            use.ConsumedOnUse,
            use.WalkOnPrimaryUse,
            use.BlockSprintDuringPrimaryUse,
            new DeployPlacementRules(use.Range, AlignWithAim: true, MostSlope: Barricades.MostSlope, GroundTrace: sources.Number(strategy, StrategyScript, "GroundTraceDistance")),
            Fit(_deployables.Preview(item), barricade, sources.Number(strategy, StrategyScript, "MinimumAllowedDistanceFromLedge")),
            sources.Number(health, $"U{HealthScript}", "MaxHealth"),
            sources.Flag(health, $"U{HealthScript}", "bFriendlyFire", false),
            BreakDelay(barricade))
        {
            Fold = Fold(barricade),
        };
    }

    // How the barricade is dismantled: what the raider does is in the interaction, the rest in the Blueprint's event graph.
    private BarricadeFold? Fold(ExportRef barricade)
    {
        if (_blueprints.Component(barricade, Barricades.FoldInteraction) is not { } interaction)
        {
            return null;
        }

        ZenExport graph = barricade.Package.ChildrenOf(barricade.Export.Index)
            .FirstOrDefault(export => export.Name.StartsWith(LootContainerBlueprintMembers.EventGraphPrefix, StringComparison.Ordinal)) ?? throw Missing(barricade, "event graph");
        ImmutableArray<ScriptExpression> script = BlueprintFunction.Read(new ExportRef(barricade.Package, graph));
        QuestItemSpawn left = QuestItemScript.Item(sources.Packages, barricade) ?? throw new InvalidDataException($"{barricade.Path} leaves no item when it is dismantled");
        Vector3D prompt = _components.Scenes.WorldTransform(interaction.Package, interaction.Export).Translation;
        return new BarricadeFold(
            BunkerInteractionReader.Read(maps, interaction),
            new Vector3D(Math.Round(prompt.X, 2), Math.Round(prompt.Y, 2), Math.Round(prompt.Z, 2)),
            Delay(Unfolded),
            Delay(FoldedUp),
            left.Item,
            left.Amount);

        double Delay(string function) =>
            BlueprintTimers.Delay(script, function) ?? throw new InvalidDataException($"{barricade.Path} has no single timer that calls {function}");
    }

    private BarricadeFit Fit(ExportRef preview, ExportRef barricade, double ledge)
    {
        ExportRef shown = _blueprints.Template(preview, StaticMeshComponent) ?? throw Missing(preview, "mesh");
        ExportRef mesh = _components.StaticMesh(shown.Package, shown.Export) ?? throw new InvalidDataException($"{preview.Path} shows no mesh");
        PickupBody body = _bodies.GetMeshBody(mesh.Path).Body is { } collision && PickupBodyReader.Of(mesh.Path, collision, Vector3D.One) is { } found
            ? found
            : throw new InvalidDataException($"{mesh.Path} has no shape");
        return new BarricadeFit(
            Math.Round(body.Points.Max(point => point.Z) - body.Points.Min(point => point.Z), 1),
            ledge,
            Box(preview),
            Box(barricade),
            [.. SceneResolver.Sockets(mesh).Select(socket => socket.Transform.Translation)]);
    }

    // The one box of a Blueprint.
    private LocalBox Box(ExportRef type)
    {
        ExportRef box = _blueprints.Template(type, BoxComponentMembers.ClassPath) ?? throw Missing(type, "box");
        Transform place = _components.Scenes.WorldTransform(box.Package, box.Export);
        Vector3D half = _components.Shape(box.Package, box.Export, CollisionComponentKind.Box).BoxExtent;
        return new LocalBox(
            new Vector3D(Math.Round(place.Translation.X, 2), Math.Round(place.Translation.Y, 2), Math.Round(place.Translation.Z, 2)),
            new Vector3D(half.X * place.Scale3D.X, half.Y * place.Scale3D.Y, half.Z * place.Scale3D.Z));
    }

    private double BreakDelay(ExportRef barricade)
    {
        PropertyBag[] steps = [.. _blueprints.ScriptMembers(ArcBlueprints.ClassDefault(barricade)).Get<object[]>(TriggersMember, []).Cast<PropertyBag>()];
        return steps.Where(step => step.Get("OptionalName", "") == Broken).ToArray() is [var last]
            ? Math.Round(Convert.ToDouble(last.Get<object>("WithDelay"), null), 3)
            : throw new InvalidDataException($"{barricade.Path} has no single step {Broken}");
    }

    private static InvalidDataException Missing(ExportRef type, string what) => new($"{type.Path} has no {what} component");
}
