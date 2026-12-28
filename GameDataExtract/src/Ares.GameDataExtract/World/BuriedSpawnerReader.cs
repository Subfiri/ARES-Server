using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads a map's spawners of buried containers (<see cref="BuriedLootClasses.Spawners"/>). They are Blueprints, so what one of
/// them does not set itself, such as its classes, its count and whether it runs at the start, is as its Blueprint has it.
/// </summary>
/// <param name="sources">The packages and script layouts.</param>
/// <param name="scenes">Resolves the spawners' world transforms.</param>
/// <param name="mapPackage">The map package.</param>
/// <param name="dataLayers">The map's data layers.</param>
/// <param name="placedLevels">The levels the map places as a whole, if any.</param>
internal sealed class BuriedSpawnerReader(MapRuleSources sources, SceneResolver scenes, string mapPackage, IReadOnlyList<DataLayer> dataLayers, IReadOnlyList<LevelInstance>? placedLevels = null)
{
    private const string Root = "Root";
    private const string Component = "ActorSpawnerComponent";
    private const string Classes = "WeightedActorTypes";
    private const string Points = "PlacementPointList";
    private const string Placement = "PlacementMethod";
    private const byte PointList = 1;

    private readonly HashSet<string> _placedLevels = [.. (placedLevels ?? []).Select(level => level.Level.Package)];

    /// <summary>The spawners read so far.</summary>
    public List<DynamicLootSpawner> Rows { get; } = [];

    /// <summary>Reads the spawners placed in <paramref name="cell"/>.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="package">Its package.</param>
    /// <exception cref="InvalidDataException">A spawner does not decode, or places its containers in a way none was known to.</exception>
    public void ReadCell(MapCell cell, CookedPackage package) => Rows.AddRange(
        PlacedActors.Actors(package).Where(actor => PoweredActors.Is(package, actor.Class, BuriedLootClasses.Spawners)).Select(actor => Spawner(cell, new ExportRef(package, actor))));

    private DynamicLootSpawner Spawner(MapCell cell, ExportRef actor)
    {
        PropertyBag values = sources.Members(actor, "RotationMethod", "bSpawnOnBeginPlay", "bUseRoundConfiguration", "SpawnerMode", "RandomActorCount", "ActorType", "ActorTypes");
        ExportRef component = PoweredActors.Component(actor.Package, actor.Export, Component);
        if (values.Get("bUseRoundConfiguration", false) || values.Get<byte>("SpawnerMode", 0) != 0 || values.Get<object[]>("ActorTypes", []).Length != 0
            || !values.Get("ActorType", default(ObjectReference)).IsNull || sources.Members(component, Placement).Get<byte>(Placement, 0) != PointList)
        {
            throw new InvalidDataException($"{actor.Path} does not place random containers of weighted classes at the points of a list");
        }

        ExportRef root = PoweredActors.Component(actor.Package, actor.Export, Root);
        Transform world = scenes.WorldTransform(root.Package, root.Export);
        return new DynamicLootSpawner(
            MapCells.Name(cell, mapPackage, _placedLevels),
            actor.Export.Name,
            Layer(cell),
            [
                .. List(actor, Classes).Select(entry => new DynamicLootClass(sources.ClassPath(entry.Package, entry.Value.Get("ActorType", default(ObjectReference))),
                    DynamicLootSpawnerReader.Weight(entry.Value))),
            ],
            [.. List(component, Points).Select(entry => DynamicLootSpawnerReader.ReadPoint(entry.Value, world))],
            values.Contains("RandomActorCount") ? values.Get<int>("RandomActorCount") : null,
            values.Get<byte>("RotationMethod", 0) != 0,
            values.Get("bSpawnOnBeginPlay", false));
    }

    // The entries of a list, with the package their references are relative to: that of the actor or that of its Blueprint.
    private IEnumerable<(PropertyBag Value, CookedPackage Package)> List(ExportRef target, string name) =>
        sources.Nearest(target, name) is ({ } values, { } package) && values.Get<object[]>(name, []) is { Length: > 0 } entries
            ? entries.Cast<PropertyBag>().Select(entry => (entry, package))
            : throw new InvalidDataException($"{target.Path} has no {name}");

    // A cell of several layers is there as soon as one of them is, so one that every raid has decides it.
    private string? Layer(MapCell cell) => cell.DataLayers.Length <= 1
        ? MapCells.DataLayer(cell)
        : dataLayers.FirstOrDefault(layer => layer.InitialRuntimeState == DataLayerRuntimeState.Activated && cell.DataLayers.Contains(layer.Name, StringComparer.Ordinal))?.Name
            ?? MapCells.DataLayer(cell);
}
