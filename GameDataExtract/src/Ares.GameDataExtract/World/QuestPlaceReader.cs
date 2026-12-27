using System.Collections.Immutable;
using Ares.GameDataExtract.Bodies;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.World;
using P = Ares.Structs.Game.World.QuestPlaceMembers;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads the areas quests refer to (<see cref="QuestArea"/>) and what photos for quests have to show
/// (<see cref="QuestPhotoTarget"/>). Read the persistent level and every cell with <see cref="ReadLevel"/>, then
/// <see cref="Areas"/> and <see cref="PhotoTargets"/>.
/// </summary>
/// <param name="sources">The packages and script layouts.</param>
/// <param name="components">Resolves components.</param>
internal sealed class QuestPlaceReader(MapRuleSources sources, ComponentReader components)
{
    private const int LocationDigits = 2;

    private static readonly PackageObjectIndex s_box = PackageObjectIndex.FromScriptPath(BoxComponentMembers.ClassPath);
    private static readonly int[] s_sides = [-1, 1];

    private readonly List<QuestArea> _areas = [];
    private readonly List<QuestPhotoTarget> _photos = [];

    /// <summary>The areas read so far, ordered by cell and actor name (ordinal).</summary>
    public ImmutableArray<QuestArea> Areas() =>
        [.. _areas.OrderBy(row => row.Cell, StringComparer.Ordinal).ThenBy(row => row.Actor, StringComparer.Ordinal)];

    /// <summary>The photo targets read so far, ordered by cell and actor name (ordinal).</summary>
    public ImmutableArray<QuestPhotoTarget> PhotoTargets() =>
        [.. _photos.OrderBy(row => row.Cell, StringComparer.Ordinal).ThenBy(row => row.Actor, StringComparer.Ordinal)];

    /// <summary>Reads the areas and photo targets placed in <paramref name="package"/>, the level <paramref name="cell"/>.</summary>
    /// <exception cref="InvalidDataException">One of them does not decode, or has no shape.</exception>
    public void ReadLevel(string cell, CookedPackage package)
    {
        HashSet<int> levels = PlacedActors.Levels(package);
        foreach (IGrouping<int, ZenExport> owner in package.Exports.Where(export => sources.Packages.ScriptPath(export.Class) == P.AreaClassPath)
            .Where(export => PlacedActors.ActorOf(package, export, levels) is not null).GroupBy(export => export.Outer.ExportIndex))
        {
            ZenExport actor = package.Exports[owner.Key];
            ImmutableArray<string> quests = Names(owner.SelectMany(component => QuestAssets.Of(sources, new ExportRef(package, component))));
            if (quests.IsEmpty)
            {
                continue;
            }

            bool named = sources.Packages.ScriptPath(actor.Class) == P.PointOfInterestClassPath;
            _areas.Add(new QuestArea(cell, actor.Name, quests, named ? null : Hulls(package, actor)));
        }

        foreach (ZenExport actor in PlacedActors.Actors(package).Where(actor => IsPhotoTarget(package, actor)))
        {
            ImmutableArray<string> quests = Names(QuestAssets.Of(sources, new ExportRef(package, actor)));
            if (!quests.IsEmpty)
            {
                _photos.Add(Photo(cell, package, actor, quests));
            }
        }
    }

    private static ImmutableArray<string> Names(IEnumerable<ExportRef> assets) =>
        [.. assets.Select(asset => asset.Export.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    // The class is a script class that Blueprints derive from. Most actors of a level are of engine classes or of Blueprints of others.
    private bool IsPhotoTarget(CookedPackage package, ZenExport actor) =>
        package.Child(actor.Index, P.PhotoMesh) is not null && sources.NativeClassOf(package, actor.Class, actor.Name) == P.PhotoClassPath;

    /// <summary>The parts of a volume: those of its brush, or the box of a trigger box.</summary>
    private ImmutableArray<LootVolumeHull> Hulls(CookedPackage package, ZenExport actor)
    {
        if (package.ChildrenOf(actor.Index).FirstOrDefault(child => child.Class == s_box) is not { } box)
        {
            LootVolumeHulls brush = LootVolumeReader.Read(components.Scenes, package, new HashSet<string>([actor.Name], StringComparer.Ordinal), skipFlat: true)[actor.Name];
            return brush.Hulls is { Length: > 0 } hulls ? hulls : throw new InvalidDataException($"{package.Header.ExportPath(actor.Index)}: no hull with volume");
        }

        Vector3D extent = components.Shape(package, box, CollisionComponentKind.Box).BoxExtent;
        TransformMatrix world = TransformMath.ToMatrix(components.Scenes.WorldTransform(package, box));
        Vector3D[] corners =
        [
            .. from x in s_sides
               from y in s_sides
               from z in s_sides
               let corner = world.Map(new Vector3D(x * extent.X, y * extent.Y, z * extent.Z))
               select new Vector3D(corner.X + world.Origin.X, corner.Y + world.Origin.Y, corner.Z + world.Origin.Z),
        ];
        return [new LootVolumeHull(LootVolumeReader.BoundingPlanes(corners, package.Header.ExportPath(actor.Index), allowFlat: false)!)];
    }

    // The game takes the bounds of the mesh component: the box around the mesh's own, moved with the component.
    private QuestPhotoTarget Photo(string cell, CookedPackage package, ZenExport actor, ImmutableArray<string> quests)
    {
        ZenExport component = package.Child(actor.Index, P.PhotoMesh)!;
        ExportRef mesh = components.StaticMesh(package, component) ?? throw new InvalidDataException($"{package.Header.ExportPath(component.Index)} shows no mesh");
        (Vector3D origin, Vector3D extent) = StaticMeshValues.ExtendedBounds(mesh.Package, mesh.Export);
        TransformMatrix world = TransformMath.ToMatrix(components.Scenes.WorldTransform(package, component));
        Vector3D center = world.Map(origin);
        return new QuestPhotoTarget(
            cell,
            actor.Name,
            quests,
            QuestAssets.ActorLocation(components.Scenes, package, component),
            DecimalRounding.Round(new Vector3D(center.X + world.Origin.X, center.Y + world.Origin.Y, center.Z + world.Origin.Z), LocationDigits),
            DecimalRounding.Round(
                new Vector3D(
                    Reach(extent, world.AxisX.X, world.AxisY.X, world.AxisZ.X),
                    Reach(extent, world.AxisX.Y, world.AxisY.Y, world.AxisZ.Y),
                    Reach(extent, world.AxisX.Z, world.AxisY.Z, world.AxisZ.Z)),
                LocationDigits));
    }

    // How far a turned box reaches along one of the world's axes.
    private static double Reach(Vector3D extent, double x, double y, double z) => (extent.X * Math.Abs(x)) + (extent.Y * Math.Abs(y)) + (extent.Z * Math.Abs(z));
}
