using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Animations;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads the places of a map the Frigate can stay over (<see cref="FrigatePose"/>), without those out of use. Read the
/// persistent level and every cell with <see cref="ReadLevel"/>, then <see cref="Build"/>.
/// </summary>
/// <param name="sources">The packages and script layouts.</param>
/// <param name="scenes">Resolves scene components.</param>
internal sealed class FrigateReader(MapRuleSources sources, SceneResolver scenes)
{
    // Degrees the ship may be turned in its level.
    private const double MaxTurn = 1e-3;

    private readonly List<FrigatePose> _poses = [];

    /// <summary>The arrival of the ship that a round's actor brings, null without one.</summary>
    /// <param name="sources">The packages and script layouts.</param>
    /// <param name="manager">The class default of the actor.</param>
    /// <exception cref="InvalidDataException">The actor's values do not decode as expected.</exception>
    public static FrigateArrival? Arrival(MapRuleSources sources, ExportRef? manager)
    {
        if (manager is not { } actor)
        {
            return null;
        }

        CookedPackage level = sources.Load(sources.Members(actor, FrigateMembers.Level).Get<SoftObjectPath>(FrigateMembers.Level).PackageName);
        ExportRef descent = sources.Asset(actor, FrigateMembers.Descent);
        ZenExport ship = Ship(sources, level);
        ExportRef places = SpawnComponent(sources, level, ship);
        FrigateDeviceReader reader = new(sources, level);
        FrigateDevices devices = reader.Read(places);
        IReadOnlyList<FrigateDoor> doors = FrigateDoorReader.Read(sources, level, devices.Relay?.GivesPower ?? []);
        (IReadOnlyList<FrigateWeakPoint> weakPoints, IReadOnlyList<FrigatePanel> panels) = reader.ReadWeakPoints(doors);
        return new FrigateArrival(level.Name, ship.Name, descent.Path, DescentSeconds(sources, descent), CannonMount: CannonMount(sources, places))
        {
            Winds = FrigateWindReader.Read(sources, level),
            CloudHole = FrigateCloudReader.Read(sources, descent, Parts(sources, descent)),
            Devices = devices with { WeakPoints = weakPoints, Panels = panels },
            Containers = FrigateContainerReader.Read(sources, level),
            Doors = doors,
            Docks = Docks(sources, places),
        };
    }

    /// <summary>Reads the places in <paramref name="package"/>, the level of <paramref name="cell"/>.</summary>
    /// <exception cref="InvalidDataException">A place does not decode as expected.</exception>
    public void ReadLevel(MapCell cell, CookedPackage package)
    {
        foreach (ZenExport actor in PlacedActors.Actors(package).Where(actor => IsPose(package, actor.Class)))
        {
            ExportRef placed = new(package, actor);
            PropertyBag bag = sources.Members(placed, FrigateMembers.Muted, FrigateMembers.Headings);
            if (bag.Get(FrigateMembers.Muted, false))
            {
                continue;
            }

            int headings = bag.Get(FrigateMembers.Headings, FrigatePose.DefaultHeadings);
            if (headings < 1)
            {
                throw new InvalidDataException($"{placed.Path} lets the ship take {headings} headings");
            }

            ZenExport root = package.Child(actor.Index, FrigateMembers.PoseRoot) ?? throw new InvalidDataException($"{placed.Path} has no {FrigateMembers.PoseRoot}");
            (Vector3D location, Rotator rotation) = PlacedRoot.Read(scenes, new ExportRef(package, root), tilted: true);
            _poses.Add(new FrigatePose(cell.PackageName, actor.Name, location, FrigatePose.Heading(rotation.Yaw, headings)));
        }
    }

    /// <summary>The places, ordered by level and actor name (ordinal).</summary>
    public ImmutableArray<FrigatePose> Build() =>
        [.. _poses.OrderBy(pose => pose.Cell, StringComparer.Ordinal).ThenBy(pose => pose.Actor, StringComparer.Ordinal)];

    // The ship's component that knows the places aboard and what is attached to the ship.
    private static ExportRef SpawnComponent(MapRuleSources sources, CookedPackage level, ZenExport ship) =>
        new(level, level.Exports.FirstOrDefault(export => export.Outer.Kind == PackageObjectKind.Export && export.Outer.ExportIndex == ship.Index
                && sources.Packages.ScriptPath(export.Class) == FrigateMembers.SpawnComponentClass)
            ?? throw new InvalidDataException($"The ship of {level.Name} knows no places aboard"));

    // Where the ship's cannon hangs, from the ship: the one place aboard with its tag.
    private static Transform CannonMount(MapRuleSources sources, ExportRef component)
    {
        Transform[] places = Places(sources, component, FrigateMembers.CannonTag);
        return places is [var only] ? only : throw new InvalidDataException($"The ship of {component.Package.Name} has {places.Length} places for its cannon");
    }

    // Where ARCs dock at the ship, from the ship; null for a ship without places for it.
    private static FrigateDocks? Docks(MapRuleSources sources, ExportRef component)
    {
        Transform[] entries = Places(sources, component, FrigateMembers.DockEntryTag);
        Transform[] points = Places(sources, component, FrigateMembers.DockTag);
        return (entries, points) switch
        {
            ([], []) => null,
            ([var entry], [_, ..]) => new FrigateDocks(entry, points),
            _ => throw new InvalidDataException($"The ship of {component.Package.Name} has {points.Length} places to dock at and {entries.Length} ways to them"),
        };
    }

    // The places aboard with a tag, from the ship.
    private static Transform[] Places(MapRuleSources sources, ExportRef component, string tag) =>
    [
        .. sources.Members(component, FrigateMembers.SpawnPlaces).Get<object[]>(FrigateMembers.SpawnPlaces).Cast<PropertyBag>()
            .Where(place => place.Get(FrigateMembers.SpawnPlaceTag, CookedPackage.NoneName) == tag)
            .Select(place => TransformMath.Read(place.Get<PropertyBag>(FrigateMembers.SpawnPlaceTransform))),
    ];

    // The ship's actor in its level. It must be at the level's origin: clients put the level where the ship comes down, and
    // one that joins later never sees the ship moved there on its own.
    private static ZenExport Ship(MapRuleSources sources, CookedPackage level)
    {
        ZenExport[] ships = [.. PlacedActors.Actors(level).Where(actor => actor.Class.Kind == PackageObjectKind.PackageImport
            && sources.NativeClassOf(level, actor.Class, level.Name) == FrigateMembers.ShipClass)];
        if (ships.Length != 1)
        {
            throw new InvalidDataException($"{level.Name} holds {ships.Length} ships");
        }

        ZenExport root = level.Child(ships[0].Index, FrigateMembers.ShipRoot) ?? throw new InvalidDataException($"The ship of {level.Name} has no {FrigateMembers.ShipRoot}");
        Transform place = new ComponentReader(sources.Packages).Scenes.WorldTransform(level, root);
        Rotator rotation = TransformMath.ToRotator(place.Rotation);
        return place.Translation == default && Math.Abs(rotation.Pitch) + Math.Abs(rotation.Yaw) + Math.Abs(rotation.Roll) <= MaxTurn
            ? ships[0]
            : throw new InvalidDataException($"The ship of {level.Name} is at {place.Translation} with rotation {rotation}, not at the level's origin");
    }

    /// <summary>The seconds the actor class <paramref name="descent"/> takes to bring something down: its parts follow each other, each as long as its curve.</summary>
    /// <exception cref="InvalidDataException">The class has no parts, one without a curve, or takes no time.</exception>
    internal static double DescentSeconds(MapRuleSources sources, ExportRef descent)
    {
        double seconds = Parts(sources, descent).Sum(curve => (double)CurveKeyReader.LatestKeyTime(curve.Package, curve.Export, AnimationFormats.TranslateRotateCurveTrailer));
        return seconds > 0 ? seconds : throw new InvalidDataException($"{descent.Path} lasts {seconds} s");
    }

    // The curves of the parts of the way down, in order.
    private static IReadOnlyList<ExportRef> Parts(MapRuleSources sources, ExportRef descent)
    {
        ExportRef defaults = sources.Export(descent.Package.Name, $".Default__{descent.Export.Name}");
        (PropertyBag bag, CookedPackage package) = sources.Nearest(defaults, FrigateMembers.Stages) ?? throw new InvalidDataException($"{descent.Path} has no {FrigateMembers.Stages}");
        return
        [
            .. bag.Get<object[]>(FrigateMembers.Stages).Cast<PropertyBag>().Select(stage =>
            {
                ObjectReference reference = stage.Get<PropertyBag>(FrigateMembers.Motion).Get<ObjectReference>(FrigateMembers.MotionCurve);
                return sources.Packages.Reference(package, reference.Value) ?? throw new InvalidDataException($"{descent.Path}: a part of the descent has no curve");
            }),
        ];
    }

    private bool IsPose(CookedPackage package, PackageObjectIndex index) =>
        index.Kind == PackageObjectKind.PackageImport
            && index.ImportedPackageIndex < package.Header.ImportedPackageNames.Count
            && package.Header.ImportedPackageNames[index.ImportedPackageIndex] == FrigateMembers.PosePackage
            && sources.Packages.Resolve(package, index)?.Path == FrigateMembers.PoseClass;
}
