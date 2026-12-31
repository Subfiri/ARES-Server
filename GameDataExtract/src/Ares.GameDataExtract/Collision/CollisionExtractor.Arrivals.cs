using Ares.Common.Maps;
using Ares.GameDataExtract.Bodies;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Profiles;
using Ares.GameDataExtract.Scripts;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Collision;

/// <content>
/// The shapes of what a raid adds to a map, which no level of the map places: a cell for each Blueprint, with its bodies
/// relative to where the actor stands. A capsule's are the components of its class default. The ones its Blueprint adds hang on
/// something only its construction script names, so they are left out: its doors, and the boxes above it that stop players. An
/// extractor's and a barricade's are the bodies of its skeletal mesh, in the mesh's reference pose. A Frigate is a level of its own: a cell with
/// everything it places, relative to the ship, with its doors, hatches and shields in each of their states. A crashed ARC's, and those of
/// an ARC Probe that lands, are the meshes its Blueprint adds, without the parts its breach changes.
/// </content>
internal sealed partial class CollisionExtractor
{
    private static readonly PackageObjectIndex s_skeletalMesh = PackageObjectIndex.FromScriptPath(ArcBlueprints.SkeletalMeshClass);
    private static readonly PackageObjectIndex s_physicsAsset = PackageObjectIndex.FromScriptPath(CollisionObjectClasses.PhysicsAsset);
    private static readonly PackageObjectIndex s_skeletalBodySetup = PackageObjectIndex.FromScriptPath(CollisionObjectClasses.SkeletalBodySetup);

    // What a ship is known to lack here: the platform in front of its bridge, which moves, and a volume for its sounds.
    private static readonly string[] s_leftOut = ["/Script/EmbarkGameplay.EmbarkStaticMeshComponent", "/Script/EmbarkAudio.Default__EmbarkAudioGameplayVolumeBase"];

    private const string TemplateSuffix = "_GEN_VARIABLE";

    /// <summary>Extracts the shapes of extractors, extraction capsules, crashed ARCs, the ARC Probes that land, Frigates and barricades.</summary>
    /// <param name="packages">The game's packages.</param>
    /// <param name="profiles">The collision profiles.</param>
    /// <param name="layouts">The script layouts cooked blocks are read by.</param>
    /// <param name="ships">Packages of the levels the Frigates of map conditions are.</param>
    /// <returns>The shapes.</returns>
    /// <exception cref="InvalidDataException">A Blueprint, its mesh or a ship's level does not decode, in whole or in part, or has no shapes.</exception>
    public static MapCollision ExtractArrivals(PackageCache packages, CollisionProfiles profiles, ScriptLayouts layouts, IEnumerable<string> ships)
    {
        CollisionExtractor extractor = new(packages, profiles, layouts, "arrivals", [], aboard: true);
        extractor.AddCapsule();
        extractor.AddExtractor();
        extractor.AddBarricade();
        foreach (string wreck in CrashedArcClasses.Blueprints)
        {
            extractor.AddBreachable(extractor.Blueprint(wreck), CrashedArcClasses.PartsOfBreach);
        }

        foreach (string probe in LandedProbeClasses.Blueprints)
        {
            extractor.AddBreachable(extractor.Blueprint(probe), LandedProbeClasses.PartsOfBreach);
        }

        foreach (string ship in ships)
        {
            extractor.AddLevel(extractor.Blueprint(ship), extractor._builder.AddCell(ship, []), doorsMove: true);
        }

        // Nearly all of a ship is a single mesh, so what is left out here is not little, as it is on a map.
        string[] missing = [.. extractor._summary.Missing.Where(reason => !s_leftOut.Any(known => reason.Contains(known, StringComparison.Ordinal)))];
        if (missing.Length > 0)
        {
            throw new InvalidDataException($"The shapes of what comes down during raids are not complete: {string.Join("; ", missing)}");
        }

        MapCollision shapes = extractor._builder.Build();
        return shapes.Placements.Select(placement => placement.CellIndex).Distinct().Count() == shapes.Cells.Length
            ? shapes
            : throw new InvalidDataException("An extractor, an extraction capsule, a crashed ARC, an ARC Probe, a barricade or a Frigate has no shapes");
    }

    private void AddCapsule()
    {
        CookedPackage package = Blueprint(MultiProbeClasses.CapsulePackage);
        int cell = _builder.AddCell(package.Name, []);
        ZenExport classDefault = package.Exports.First(export => package.Header.ExportPath(export.Index) == MultiProbeClasses.Capsule.Archetype);
        HashSet<int> own = [.. package.ChildrenOf(classDefault.Index).Select(export => export.Index)];
        foreach (PlacedComponent component in _components.ReadCell(package.Name).Placed.Where(component => own.Contains(component.ExportIndex)))
        {
            AddPlaced(package, component, cell, doorsMove: false);
        }
    }

    // A crashed ARC or a probe that lands, without the parts its breach changes.
    private void AddBreachable(CookedPackage package, IReadOnlyList<string> partsOfBreach)
    {
        int cell = _builder.AddCell(package.Name, []);
        IReadOnlyDictionary<string, ComponentAttachment> attachments = ConstructionNodes.Attachments(package);
        CellComponents components = _components.ReadCell(package.Name);
        if (components.Failures is [{ } failure, ..])
        {
            throw new InvalidDataException($"{failure.Path}: {failure.Reason}");
        }

        foreach (PlacedComponent component in components.Placed.Where(component => !partsOfBreach.Contains(NameOf(component))))
        {
            AddPlaced(package, component with { World = Seen(component, 0) }, cell, doorsMove: false);
        }

        return;

        string NameOf(PlacedComponent component) =>
            package.Exports[component.ExportIndex].Name is var name && name.EndsWith(TemplateSuffix, StringComparison.Ordinal) ? name[..^TemplateSuffix.Length] : name;

        // The place of a component seen from the wreck. What hangs on something without a shape of its own hangs on the root, which is where the wreck is.
        Transform Seen(PlacedComponent component, int depth)
        {
            if (!attachments.TryGetValue(NameOf(component), out ComponentAttachment on) || components.Placed.FirstOrDefault(other => NameOf(other) == on.Parent) is not { } parent)
            {
                return component.World;
            }

            Transform place = depth < components.Placed.Count ? Seen(parent, depth + 1) : throw new InvalidDataException($"{component.Path} hangs on itself");
            return TransformMath.Compose(component.World,
                on.Socket is { } socket && _components.Scenes.SocketTransform(package, package.Exports[parent.ExportIndex], socket) is { } offset ? TransformMath.Compose(offset, place) : place);
        }
    }

    private void AddExtractor()
    {
        CookedPackage package = Blueprint(ExtractorClasses.ExtractorPackage);
        int cell = _builder.AddCell(package.Name, []);
        ZenExport component = package.Exports.First(export => _packages.ScriptPath(export.Class) == ExtractorClasses.MeshComponentClass);
        Transform place = _components.Scenes.WorldTransform(package, component);
        ExportRef mesh = Imported(package, s_skeletalMesh);
        CookedPackage asset = Imported(mesh.Package, s_physicsAsset).Package;
        AddBodies(mesh, asset, cell, place, bone => bone == ExtractorClasses.PlayerBlockerBone ? ExtractorClasses.PlayerBlockerProfile : ExtractorClasses.MeshProfile);
    }

    // What a raider puts up: the bodies of its skeletal mesh, unfolded.
    private void AddBarricade()
    {
        CookedPackage package = Blueprint(Barricades.ActorPackage);
        ExportRef mesh = Blueprint(Barricades.MeshPackage) is var named && named.Exports.FirstOrDefault(export => export.Class == s_skeletalMesh) is { } found
            ? new ExportRef(named, found)
            : throw new InvalidDataException($"{Barricades.MeshPackage} holds no skeletal mesh");
        AddBodies(mesh, Imported(mesh.Package, s_physicsAsset).Package, _builder.AddCell(package.Name, []), TransformMath.FromParts(default, default, Vector3D.One), _ => Barricades.MeshProfile);
    }

    // The bodies of a skeletal mesh in its reference pose, without those of an extractor that move.
    private void AddBodies(ExportRef mesh, CookedPackage asset, int cell, Transform place, Func<string?, string> profile)
    {
        IReadOnlyList<SkeletonBone> skeleton = ReferenceSkeletonReader.Read(mesh.Package, mesh.Export);
        foreach (ZenExport export in asset.Exports.Where(export => export.Class == s_skeletalBodySetup))
        {
            BodySetupContents contents = BodySetupReader.Read(asset, export);
            AssetBody body = BodyLibrary.FromContents(asset.Header.ExportPath(export.Index), contents, _profiles.DefaultShapeComplexity);
            if (body.Body is not { } shapes)
            {
                throw new InvalidDataException($"{body.Path} has no shapes");
            }

            if (Still(skeleton, contents.Bone) is not { } pose)
            {
                continue;
            }

            (PhysicalSurfaceType surface, _) = Surfaces(() => _surfaces.OfCollision(null, body.PhysMaterial, [], hasTriangleMeshes: false));
            _builder.AddPlacement(_builder.AddBody(shapes), cell, TransformMath.Compose(pose, place), ComponentCollision.Classify(_profiles, null, profile(contents.Bone)).Channels, surface);
        }
    }

    // Where a bone is in its mesh, or null for one of an extractor that moves after the landing or hangs from one that does.
    private static Transform? Still(IReadOnlyList<SkeletonBone> skeleton, string? name)
    {
        Transform pose = TransformMath.FromParts(default, default, Vector3D.One);
        int bone = skeleton.Index().Where(entry => entry.Item.Name == name).Select(entry => entry.Index).DefaultIfEmpty(-1).First();
        if (bone < 0)
        {
            throw new InvalidDataException($"The mesh has no bone {name}");
        }

        for (; bone >= 0; bone = skeleton[bone].Parent)
        {
            SkeletonBone at = skeleton[bone];
            if (ExtractorClasses.MovingBones.Any(moving => at.Name.StartsWith(moving, StringComparison.Ordinal)))
            {
                return null;
            }

            pose = TransformMath.Compose(pose, at.Pose);
        }

        return pose;
    }

    private CookedPackage Blueprint(string package) => _packages.Load(package) ?? throw new InvalidDataException($"{package} is not in the game archives");

    // The one object of a class among the packages a package names.
    private ExportRef Imported(CookedPackage package, PackageObjectIndex type)
    {
        ExportRef[] found =
        [
            .. from name in package.Header.ImportedPackageNames
               where name.StartsWith("/Game/", StringComparison.Ordinal)
               let imported = _packages.Load(name)
               where imported is not null
               from export in imported.Exports
               where export.Class == type
               select new ExportRef(imported, export),
        ];
        return found.Length == 1 ? found[0] : throw new InvalidDataException($"{package.Name} names {found.Length} objects of {_packages.ScriptPath(type)}");
    }
}
