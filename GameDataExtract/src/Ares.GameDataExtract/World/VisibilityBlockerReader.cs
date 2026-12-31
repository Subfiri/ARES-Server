using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Collision;
using NumericsVector3 = System.Numerics.Vector3;

namespace Ares.GameDataExtract.World;

/// <summary>The visibility blockers of a map, with the components that could not be read.</summary>
/// <param name="Blockers">The blockers.</param>
/// <param name="Failures">How many components could not be decoded; their blockers are missing.</param>
internal sealed record VisibilityBlockerData(MapVisibilityBlockers Blockers, int Failures);

/// <summary>
/// Reads a map's visibility blockers (<see cref="VisibilityBlocker"/>): every socket tagged below
/// <see cref="GameNames.SocketTags.AiVisibilityBlocker"/> of the static mesh of every placed static mesh component and
/// every instance of an instanced static mesh component, in every cell the persistent level lists. A blocker's world
/// transform is its socket's relative transform composed over the component's or instance's world transform; it
/// carries its cell's data layer (a cell of several layers gives one blocker for each). Tags and data layers are listed
/// in ordinal order; blockers follow the cells, their components and instances, and the mesh's sockets in order.
/// </summary>
internal sealed class VisibilityBlockerReader
{
    private static readonly PackageObjectIndex s_staticMesh = PackageObjectIndex.FromScriptPath(CollisionObjectClasses.StaticMesh);

    private readonly PackageCache _packages;
    private readonly Dictionary<string, ImmutableArray<(Transform Transform, string Tag)>> _meshes = new(StringComparer.Ordinal);
    private readonly List<(string Tag, string? Layer, Transform World)> _found = [];

    private VisibilityBlockerReader(PackageCache packages)
    {
        _packages = packages;
    }

    /// <summary>Reads the blockers of a map.</summary>
    /// <param name="packages">The game's packages.</param>
    /// <param name="gameBuildId">The game build the blockers are read from.</param>
    /// <param name="levels">The map's levels.</param>
    /// <exception cref="InvalidDataException">A mesh's sockets or an instance transform does not decode.</exception>
    public static VisibilityBlockerData Read(PackageCache packages, int gameBuildId, MapLevels levels)
    {
        ComponentReader components = new(packages, levels.Places);
        VisibilityBlockerReader reader = new(packages);
        int failures = 0;
        foreach (MapCell cell in levels.Cells)
        {
            CellComponents read = components.ReadCell(cell.PackageName);
            failures += read.Failures.Count;
            reader.Add(cell, read);
        }

        return new VisibilityBlockerData(reader.Build(gameBuildId, levels.MapName), failures);
    }

    /// <summary>
    /// Adds the blockers of a cell's components, once for each of the cell's data layers: any active one loads the cell, and
    /// a blocker that several active layers give stands for the same place.
    /// </summary>
    private void Add(MapCell cell, CellComponents read)
    {
        IReadOnlyList<string?> layers = cell.IsBaseMap ? [null] : [.. cell.DataLayers];
        foreach (PlacedComponent component in read.Placed)
        {
            if (component is { Kind: CollisionComponentKind.StaticMesh, Mesh: { } mesh })
            {
                Add(mesh, layers, component.World);
            }
        }

        foreach (InstancedComponent component in read.Instanced)
        {
            foreach (TransformMatrix instance in component.Instances)
            {
                Add(component.Mesh, layers, TransformMath.FromMatrix(instance));
            }
        }
    }

    private void Add(string mesh, IReadOnlyList<string?> layers, Transform world)
    {
        foreach ((Transform socket, string tag) in Sockets(mesh))
        {
            _found.AddRange(layers.Select(layer => (tag, layer, TransformMath.Compose(socket, world))));
        }
    }

    private MapVisibilityBlockers Build(int gameBuildId, string mapName)
    {
        ImmutableArray<string> tags = [.. _found.Select(entry => entry.Tag).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        ImmutableArray<string> layers = [.. _found.Select(entry => entry.Layer).OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        ImmutableArray<VisibilityBlocker> blockers = [.. _found.Select(entry => new VisibilityBlocker(
            tags.IndexOf(entry.Tag, StringComparer.Ordinal),
            entry.Layer is { } layer ? layers.IndexOf(layer, StringComparer.Ordinal) : MapVisibilityBlockers.BaseMap,
            Single(entry.World.Translation),
            Single(entry.World.Scale3D)))];
        return new MapVisibilityBlockers(gameBuildId, mapName, tags, layers, blockers);
    }

    // The blocker sockets of a static mesh: their relative transforms and tags (spelled as stored).
    private ImmutableArray<(Transform Transform, string Tag)> Sockets(string meshPath)
    {
        if (_meshes.TryGetValue(meshPath, out ImmutableArray<(Transform, string)> found))
        {
            return found;
        }

        int dot = meshPath.IndexOf('.', meshPath.LastIndexOf('/') + 1);
        CookedPackage package = (dot > 0 ? _packages.Load(meshPath[..dot]) : null) ?? throw new InvalidDataException($"The static mesh {meshPath} is not in the game archives");
        ZenExport mesh = package.Exports.FirstOrDefault(export => export.Class == s_staticMesh && package.Header.ExportPath(export.Index) == meshPath)
            ?? throw new InvalidDataException($"{package.Name} has no static mesh {meshPath}");
        ImmutableArray<(Transform, string)>.Builder sockets = ImmutableArray.CreateBuilder<(Transform, string)>();
        foreach (MeshSocket socket in SceneResolver.Sockets(new ExportRef(package, mesh)))
        {
            string[] tags = [.. socket.Tags.Where(IsBlockerTag)];
            switch (tags.Length)
            {
                case > 1:
                    throw new InvalidDataException($"{meshPath}: socket {socket.Name} has {tags.Length} visibility blocker tags");
                case 1:
                    sockets.Add((socket.Transform, tags[0]));
                    break;
            }
        }

        found = sockets.ToImmutable();
        _meshes[meshPath] = found;
        return found;
    }

    // Gameplay tag names compare without case.
    private static bool IsBlockerTag(string tag) =>
        tag.Length > GameNames.SocketTags.AiVisibilityBlocker.Length + 1
        && tag.StartsWith(GameNames.SocketTags.AiVisibilityBlocker, StringComparison.OrdinalIgnoreCase)
        && tag[GameNames.SocketTags.AiVisibilityBlocker.Length] == '.';

    private static NumericsVector3 Single(Vector3D value) => new((float)value.X, (float)value.Y, (float)value.Z);
}
