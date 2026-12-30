using Ares.Common.Maps;
using Ares.GameDataExtract.Packages;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads how high the clouds of a map's lightings are (<see cref="LightingScenario.CloudBottom"/>): each lighting brings a sky
/// of its own with its data layer. Read every cell with <see cref="ReadLevel"/>, then <see cref="Build"/>.
/// </summary>
/// <param name="sources">The packages and script layouts.</param>
/// <param name="dataLayers">The map's data layers.</param>
internal sealed class SkyReader(MapRuleSources sources, IReadOnlyList<DataLayer> dataLayers)
{
    private readonly Dictionary<string, double> _bottoms = new(StringComparer.Ordinal);

    /// <summary>Reads the skies in <paramref name="package"/>, the level of <paramref name="cell"/>.</summary>
    /// <exception cref="InvalidDataException">A sky does not decode as expected, or a data layer has two.</exception>
    public void ReadLevel(MapCell cell, CookedPackage package)
    {
        foreach (ZenExport actor in PlacedActors.Actors(package).Where(actor => IsSky(package, actor.Class)))
        {
            if (package.Child(actor.Index, SkyMembers.Clouds) is not { } clouds || MapCells.DataLayer(cell) is not { } layer)
            {
                continue;
            }

            ExportRef placed = new(package, clouds);
            float bottom = sources.Members(placed, SkyMembers.CloudBottom).Get<float>(SkyMembers.CloudBottom);
            if (!_bottoms.TryAdd(layer, bottom * SkyMembers.UnitsPerKilometre))
            {
                throw new InvalidDataException($"{placed.Path}: data layer {layer} has another sky");
            }
        }
    }

    /// <summary>World altitude of the underside of the clouds by the package of the data layer that brings them.</summary>
    public IReadOnlyDictionary<string, double> Build() =>
        dataLayers.Where(layer => _bottoms.ContainsKey(layer.Name)).ToDictionary(layer => layer.Asset.Split('.')[0], layer => _bottoms[layer.Name], StringComparer.Ordinal);

    private bool IsSky(CookedPackage package, PackageObjectIndex index) =>
        index.Kind == PackageObjectKind.PackageImport
            && index.ImportedPackageIndex < package.Header.ImportedPackageNames.Count
            && package.Header.ImportedPackageNames[index.ImportedPackageIndex] == SkyMembers.Package
            && sources.Packages.Resolve(package, index)?.Path == SkyMembers.Class;
}
