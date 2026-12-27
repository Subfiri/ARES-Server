using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads the wrecks a map places (<see cref="Husks"/>): where they are from the levels, how raiders search them from their
/// Blueprints. Read the persistent level and every cell with <see cref="ReadLevel"/>, then <see cref="Build"/>.
/// </summary>
/// <param name="sources">The packages and script layouts.</param>
/// <param name="scenes">Resolves the wrecks' world transforms.</param>
internal sealed class HuskReader(MapRuleSources sources, SceneResolver scenes)
{
    private readonly HuskModelReader _reader = new(sources, scenes);
    private readonly SortedDictionary<string, HuskModel> _models = new(StringComparer.Ordinal);
    private readonly List<(Husk Husk, string Class)> _placed = [];

    /// <summary>Reads the wrecks placed in <paramref name="package"/>, the level of <paramref name="cell"/>.</summary>
    /// <exception cref="InvalidDataException">A wreck does not decode as expected.</exception>
    public void ReadLevel(MapCell cell, CookedPackage package)
    {
        foreach (ZenExport actor in PlacedActors.Actors(package).Where(actor => PoweredActors.Is(package, actor.Class, HuskClasses.Blueprints)))
        {
            string blueprint = package.Header.ImportedPackageNames[actor.Class.ImportedPackageIndex];
            if (!_models.TryGetValue(blueprint, out HuskModel? model))
            {
                _models[blueprint] = model = _reader.Read(sources.Load(blueprint));
            }

            _placed.Add((new Husk(cell.PackageName, MapCells.DataLayer(cell), actor.Name, 0, model.Breach is null ? null : Place(HuskClasses.BreachInteraction),
                [.. model.Containers.Select(container => Place(container.Container.Interaction))]), blueprint));
            continue;

            HuskPlace Place(string component) => _reader.Place(PoweredActors.Component(package, actor, component));
        }
    }

    /// <summary>The wrecks read so far; null on a map without any.</summary>
    public Husks? Build()
    {
        string[] classes = [.. _models.Keys];
        return _placed.Count == 0 ? null : new Husks([.. _models.Values],
            [
                .. _placed.Select(entry => entry.Husk with { Model = Array.IndexOf(classes, entry.Class) })
                    .OrderBy(husk => husk.Cell, StringComparer.Ordinal).ThenBy(husk => husk.Actor, StringComparer.Ordinal),
            ]);
    }
}
