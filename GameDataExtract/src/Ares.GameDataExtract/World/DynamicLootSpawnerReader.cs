using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.GameDataExtract.Scripts;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Scripts;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads a map's spawners of free-standing loot containers (<see cref="DynamicLootSpawner"/>): the
/// <c>AActorSpawner</c> actors of the persistent level and the cells whose weighted classes are all loot container
/// Blueprints (<c>BP_SocketContainer_*</c>, <c>BP_SalvageContainer_*</c>), and its spawners of objects raiders carry
/// (<see cref="CarryableClasses"/>) and of crashed ARCs (<see cref="CrashedArcClasses"/>). Read every cell with
/// <see cref="ReadCell"/>, then <see cref="Build"/>, <see cref="BuildCarryables"/> and <see cref="BuildCrashedArcs"/>.
/// </summary>
/// <remarks>
/// <para>
/// The spawner's component says where it places (<c>PlacementMethod</c>; the actor has a member of that name too, which
/// nothing uses): at the actor's own place, at the points of its point list (each composed over the root component's world
/// transform), or in the actor's <c>Volumes</c>. A point list or a volume the method does not ask for is left out. A
/// point's <c>bIsLocked</c> only keeps the editor from moving it; the spawner draws locked points like the others.
/// </para>
/// <para>
/// <c>RandomActorCount</c> stays unset when a block does not store it. The round options count when
/// <c>bUseRoundConfiguration</c> is set. A spawner that puts all its classes at one place (a crate and the rubble around
/// it) is a spawner of the one among them that is carried. Locations are rounded to 2 decimal places and rotations to 3.
/// </para>
/// </remarks>
internal sealed class DynamicLootSpawnerReader
{
    private const string SpawnerClass = "AActorSpawner";
    private const string PoweredSpawnerClass = "APoweredActorSpawner";
    private const string ComponentClass = "UActorSpawnerComponent";
    private const string ComponentName = "ActorSpawnerComponent";
    private const string PlacementEnum = "EActorSpawnerPlacementMethod";
    private const string RotationEnum = "EActorSpawnerRotationMethod";
    private const string ModeEnum = "EActorSpawnerMode";
    private const string VolumeEnum = "EActorSpawnerVolumeType";
    private const int LocationDigits = 2;
    private const int RotationDigits = 3;
    private const int PlacedActorChainLength = 3;

    // Values of EActorSpawnerMode.
    private const byte RandomActor = 0;
    private const byte AllActorsAtOneLocation = 2;

    // The script class defaults of members a block does not store.
    private const int DefaultAttempts = 50;
    private const double DefaultMaxTilt = 40;
    private const double DefaultWeight = 1;

    private static readonly Vector3D s_defaultHalfBounds = new(1000, 1000, 1000);
    private static readonly Rotator s_fullTurn = new(0, 360, 0);

    /// <summary>The placement method names in <c>EActorSpawnerPlacementMethod</c> order.</summary>
    private static readonly string[] s_placements = [nameof(Placement.SpawnerLocation), nameof(Placement.PointList), nameof(Placement.Volumes)];

    /// <summary>The members that tell which classes a spawner places.</summary>
    private static readonly string[] s_classMembers = ["ActorType", "ActorTypes", "WeightedActorTypes", "RoundOptions"];

    private static readonly string[] s_members =
    [
        "Root", "RotationMethod", "bSpawnOnBeginPlay", "bUseRoundConfiguration", "SpawnerMode", "RandomActorCount", "ActorType", "ActorTypes", "WeightedActorTypes",
        "RoundOptions", "Volumes", "MaxSpawnAttempts", "MaxAllowedSurfaceTiltAngle", "bSpawnOnNavmeshInVolume", "bBoundingBoxOverlapCheck", "BoundingBoxOverlapLeeway",
        "VolumeNavmeshToUse", "bRotateToSurfaceNormal", "RandomRotationRange",
    ];

    private static readonly PackageObjectIndex s_spawner = PackageObjectIndex.FromScriptPath("/Script/Angelscript.ActorSpawner");
    private static readonly PackageObjectIndex s_poweredSpawner = PackageObjectIndex.FromScriptPath("/Script/Angelscript.PoweredActorSpawner");

    private readonly SceneResolver _scenes;
    private readonly CarryableClasses _carryables;
    private readonly string _mapPackage;
    private readonly HashSet<string> _placedLevels;
    private readonly StructSchema _spawner;
    private readonly StructSchema _poweredSpawner;
    private readonly StructSchema _component;
    private readonly List<DynamicLootSpawner> _rows = [];
    private readonly List<DynamicLootSpawner> _carryableRows = [];
    private readonly List<DynamicLootSpawner> _crashedArcRows = [];

    /// <summary>
    /// A reader for the cells of map package <paramref name="mapPackage"/> and any <paramref name="placedLevels"/>, with the member chains of <paramref name="layouts"/>.
    /// </summary>
    /// <exception cref="InvalidDataException">A class, struct or enum the reader needs changed.</exception>
    public DynamicLootSpawnerReader(SceneResolver scenes, CarryableClasses carryables, ScriptLayouts layouts, string mapPackage, IReadOnlyList<LevelInstance>? placedLevels = null)
    {
        _scenes = scenes;
        _carryables = carryables;
        _mapPackage = mapPackage;
        _placedLevels = [.. (placedLevels ?? []).Select(level => level.Level.Package)];
        ScriptMemberChain.ExpectEnum(layouts, PlacementEnum, s_placements);
        ScriptMemberChain.ExpectEnum(layouts, RotationEnum, "SpawnerRotation", "Random");
        ScriptMemberChain.ExpectEnum(layouts, ModeEnum, "RandomActor", "AllActors", "AllActorsAtOneLocation");
        ScriptMemberChain.ExpectEnum(layouts, VolumeEnum, nameof(DynamicLootVolumeShape.Cylinder), nameof(DynamicLootVolumeShape.Box));
        ScriptTypeSchemas schemas = layouts.Schemas();
        _spawner = schemas.Of(SpawnerClass);
        _poweredSpawner = schemas.Of(PoweredSpawnerClass);
        _component = schemas.Of(ComponentClass);
        foreach (string member in s_members)
        {
            _ = SchemaPrefix.IndexOf(_spawner, member);
        }
    }

    /// <summary>Where a spawner places its actors (<c>EActorSpawnerPlacementMethod</c>).</summary>
    private enum Placement
    {
        SpawnerLocation,
        PointList,
        Volumes,
    }

    /// <summary>What a spawner places, as far as the reader is after it.</summary>
    private enum Contents
    {
        Other,
        Containers,
        Carryables,
        CrashedArcs,
    }

    /// <summary>Reads the spawners of loot, of carried objects and of crashed ARCs placed in <paramref name="cell"/>.</summary>
    /// <exception cref="InvalidDataException">A spawner or its component does not decode as expected.</exception>
    public void ReadCell(MapCell cell, CookedPackage package)
    {
        string cellName = MapCells.Name(cell, _mapPackage, _placedLevels);
        foreach (ZenExport export in package.Exports.Where(export => export.Class == s_spawner || export.Class == s_poweredSpawner))
        {
            if (ExportChains.Chain(package, export).Count != PlacedActorChainLength)
            {
                continue;
            }

            try
            {
                Contents contents = ContentsOf(package, export, export.Class == s_spawner ? _spawner : _poweredSpawner);
                List<DynamicLootSpawner>? rows = contents switch
                {
                    Contents.Containers => _rows,
                    Contents.Carryables => _carryableRows,
                    Contents.CrashedArcs => _crashedArcRows,
                    _ => null,
                };
                rows?.Add(export.Class == s_spawner
                    ? ReadSpawner(package, export, cellName, MapCells.DataLayer(cell), contents)
                    : throw new InvalidDataException("a powered spawner places containers, carried objects or crashed ARCs"));
            }
            catch (InvalidDataException error)
            {
                throw new InvalidDataException($"{package.Header.ExportPath(export.Index)}: {error.Message}", error);
            }
        }
    }

    /// <summary>The loot spawners ordered by cell and actor name (ordinal).</summary>
    /// <param name="buried">The spawners of buried containers (<see cref="BuriedSpawnerReader"/>), which are among them.</param>
    /// <exception cref="InvalidDataException">Two spawners share an actor name, or a stored count does not fit the points.</exception>
    public ImmutableArray<DynamicLootSpawner> Build(params IReadOnlyList<DynamicLootSpawner> buried) => Ordered([.. _rows, .. buried]);

    /// <summary>The spawners of carried objects, ordered and checked like <see cref="Build"/>'s.</summary>
    /// <exception cref="InvalidDataException">See <see cref="Build"/>.</exception>
    public ImmutableArray<DynamicLootSpawner> BuildCarryables() => Ordered(_carryableRows);

    /// <summary>The spawners of crashed ARCs, ordered and checked like <see cref="Build"/>'s.</summary>
    /// <exception cref="InvalidDataException">See <see cref="Build"/>.</exception>
    public ImmutableArray<DynamicLootSpawner> BuildCrashedArcs() => Ordered(_crashedArcRows);

    private static ImmutableArray<DynamicLootSpawner> Ordered(List<DynamicLootSpawner> rows)
    {
        DynamicLootSpawner[] spawners = [.. rows.OrderBy(row => row.Cell, StringComparer.Ordinal).ThenBy(row => row.Actor, StringComparer.Ordinal)];
        foreach (DynamicLootSpawner spawner in spawners)
        {
            foreach (int count in (spawner.RoundOptions ?? []).Select(option => option.Count).Append(spawner.Count).OfType<int>())
            {
                if (count < 1 || (spawner.VolumePlacement is null && count > spawner.Points.Count))
                {
                    throw new InvalidDataException($"{spawner.Actor}: {count} actors from {spawner.Points.Count} points");
                }
            }
        }

        // The activity containers refer to spawners by actor name (soft paths into a level).
        return spawners.Select(spawner => spawner.Actor).Distinct(StringComparer.Ordinal).Count() == spawners.Length
            ? [.. spawners]
            : throw new InvalidDataException("Spawner actor names are not unique across cells");
    }

    /// <summary>Whether the classes of a spawner are loot containers or crashed ARCs, or some of them carried objects.</summary>
    /// <exception cref="InvalidDataException">Only some of them are containers or crashed ARCs, or a member other than the weighted lists names one of any kind.</exception>
    private Contents ContentsOf(CookedPackage package, ZenExport export, StructSchema spawner)
    {
        PropertyBag values = SchemaPrefix.Read(package, export, spawner, s_classMembers);
        IEnumerable<PropertyBag> weighted = values.Get<object[]>("RoundOptions", []).Cast<PropertyBag>().Append(values).SelectMany(Weighted);
        Contents[] kinds = [.. weighted.Select(entry => KindOf(ClassPath(package, entry.Get("ActorType", default(ObjectReference))))).Distinct()];
        if (values.Get<object[]>("ActorTypes", []).Cast<ObjectReference>().Append(values.Get("ActorType", default(ObjectReference))).Any(type => KindOf(ClassPath(package, type)) != Contents.Other))
        {
            throw new InvalidDataException("a container, carried or crashed ARC class outside the weighted classes");
        }

        return kinds switch
        {
            [var only] => only,
            _ when kinds.Contains(Contents.Containers) => throw new InvalidDataException("container and other classes in one spawner"),
            _ when kinds.Contains(Contents.CrashedArcs) => throw new InvalidDataException("crashed ARCs and other classes in one spawner"),
            _ => kinds.Contains(Contents.Carryables) ? Contents.Carryables : Contents.Other,
        };
    }

    private Contents KindOf(string? path) => path is null ? Contents.Other
        : IsContainer(path) ? Contents.Containers
        : CrashedArcClasses.Blueprints.Any(blueprint => path.StartsWith(blueprint + ".", StringComparison.Ordinal)) ? Contents.CrashedArcs
        : _carryables.Contains(path) ? Contents.Carryables
        : Contents.Other;

    private DynamicLootSpawner ReadSpawner(CookedPackage package, ZenExport export, string cell, string? dataLayer, Contents contents)
    {
        PropertyBag values = SchemaPrefix.Read(package, export, _spawner, s_members);
        if (values.Get<object[]>("ActorTypes", []).Length != 0 || !values.Get("ActorType", default(ObjectReference)).IsNull)
        {
            throw new InvalidDataException("other class lists");
        }

        int root = values.Get("Root", default(ObjectReference)).Value;
        ZenExport rootExport = root > 0 && root <= package.Exports.Count ? package.Exports[root - 1] : throw new InvalidDataException("no Root export");
        Transform world = _scenes.WorldTransform(package, rootExport);
        ZenExport component = package.Child(export.Index, ComponentName) ?? throw new InvalidDataException($"no {ComponentName}");
        PropertyBag placement = PropertyReader.ReadExport(package, component, _component, ComponentNativeData.HeadSize);
        object[] list = placement.Get<object[]>("PlacementPointList", []);
        bool random = values.Get<byte>("RotationMethod", 0) != 0;
        IReadOnlyList<DynamicLootPoint> points = [];
        DynamicLootVolumePlacement? volumes = null;
        switch ((Placement)placement.Get<byte>("PlacementMethod", 0))
        {
            case Placement.SpawnerLocation:
                points = [Point(world, DefaultWeight)];
                break;
            case Placement.PointList when list.Length > 0:
                points = [.. list.Cast<PropertyBag>().Select(point => ReadPoint(point, world))];

                // Points keep their own rotation. With a single point the row would read like the spawner's own place.
                random &= points.Count > 1;
                break;
            case Placement.Volumes:
                volumes = ReadVolumes(values, world);
                break;
            default:
                throw new InvalidDataException("a point list placement without points, or an unknown placement");
        }

        if (random && points.Count <= 1)
        {
            ExpectFullTurn(values);
        }

        return new DynamicLootSpawner(cell, export.Name, dataLayer, Classes(package, values, contents), points, Count(values), random, values.Get("bSpawnOnBeginPlay", false),
            values.Get("bUseRoundConfiguration", false) ? RoundOptions(package, values, contents) : null, volumes);
    }

    /// <summary>The classes and counts the spawner uses in some rounds, or <see langword="null"/> without any.</summary>
    private List<DynamicLootRoundOption>? RoundOptions(CookedPackage package, PropertyBag values, Contents contents)
    {
        List<DynamicLootRoundOption> options = [];
        foreach (PropertyBag option in values.Get<object[]>("RoundOptions", []).Cast<PropertyBag>())
        {
            string[] rounds = [.. ActivityTreeReader.RoundNames(option.Get<string[]>("ContentTags", []))];
            if (rounds.Length == 0 || options.Any(other => other.Rounds.Intersect(rounds, StringComparer.Ordinal).Any()))
            {
                throw new InvalidDataException("a round option for every round, or two for one round");
            }

            options.Add(new DynamicLootRoundOption(rounds, Classes(package, option, contents), Count(option)));
        }

        return options.Count == 0 ? null : options;
    }

    // The classes a spawner draws from. One that places all of them at one spot is known only for a single carried object among
    // others; what the other modes place is not known.
    private DynamicLootClass[] Classes(CookedPackage package, PropertyBag values, Contents contents)
    {
        DynamicLootClass[] classes = [.. Weighted(values)
            .Select(entry => new DynamicLootClass(ClassPath(package, entry.Get("ActorType", default(ObjectReference))) ?? "", Weight(entry)))];
        byte mode = values.Get("SpawnerMode", RandomActor);
        if (mode != AllActorsAtOneLocation || contents != Contents.Carryables)
        {
            return mode != RandomActor ? throw new InvalidDataException($"spawner mode {mode}")
                : classes.Length > 0 ? classes
                : throw new InvalidDataException("no weighted class");
        }

        classes = [.. classes.Where(entry => _carryables.Contains(entry.Class))];
        return classes.Length == 1 ? classes : throw new InvalidDataException($"{classes.Length} carried objects at one location");
    }

    private static DynamicLootVolumePlacement ReadVolumes(PropertyBag values, Transform world)
    {
        DynamicLootVolume[] volumes = [.. values.Get<object[]>("Volumes", []).Cast<PropertyBag>().Select(volume => ReadVolume(volume, world))];
        bool onNavigationMesh = values.Get("bSpawnOnNavmeshInVolume", false);
        bool avoidOverlap = values.Get("bBoundingBoxOverlapCheck", true);
        if (volumes.Length == 0 || (onNavigationMesh && Array.Exists(volumes, volume => volume.Shape != DynamicLootVolumeShape.Cylinder)))
        {
            throw new InvalidDataException("a volume placement without volumes, or on the navigation mesh in a box");
        }

        if (values.Contains("VolumeNavmeshToUse") || values.Contains("BoundingBoxOverlapLeeway"))
        {
            throw new InvalidDataException("a volume placement with its own navigation mesh or overlap leeway");
        }

        return new DynamicLootVolumePlacement(volumes, onNavigationMesh, values.Get("MaxAllowedSurfaceTiltAngle", DefaultMaxTilt),
            values.Get("MaxSpawnAttempts", DefaultAttempts), avoidOverlap, values.Get("bRotateToSurfaceNormal", false));
    }

    /// <summary>A volume of the spawner at <paramref name="world"/>: moved by the spawner's location only, not turned by its rotation.</summary>
    private static DynamicLootVolume ReadVolume(PropertyBag volume, Transform world)
    {
        byte shape = volume.Get<byte>("Type", 0);
        Vector3D half = volume.Get("HalfBounds", s_defaultHalfBounds);
        Transform own = volume.Contains("Transform") ? TransformMath.Read(volume.Get<PropertyBag>("Transform")) : new Transform(Quaternion.Identity, default, Vector3D.One);
        Rotator rotation = DecimalRounding.Round(TransformMath.ToRotator(own.Rotation), RotationDigits);
        if (own.Scale3D != Vector3D.One || rotation is not { Pitch: 0, Roll: 0 })
        {
            throw new InvalidDataException("a loot volume that is scaled, or turned other than around the vertical");
        }

        Vector3D centre = new(world.Translation.X + own.Translation.X, world.Translation.Y + own.Translation.Y, world.Translation.Z + own.Translation.Z);
        return shape <= (byte)DynamicLootVolumeShape.Box && half is { X: > 0, Y: > 0, Z: > 0 }
            ? new DynamicLootVolume((DynamicLootVolumeShape)shape, DecimalRounding.Round(centre, LocationDigits),
                rotation.Yaw, DecimalRounding.Round(half, LocationDigits))
            : throw new InvalidDataException($"a volume of type {shape} and half size {half}");
    }

    /// <summary>A point of a spawner's point list, in the world.</summary>
    /// <param name="point">The point as the list has it.</param>
    /// <param name="world">Where the spawner's root is.</param>
    /// <exception cref="InvalidDataException">Its weight is negative.</exception>
    internal static DynamicLootPoint ReadPoint(PropertyBag point, Transform world) =>
        Point(TransformMath.Compose(TransformMath.Read(point.Get<PropertyBag>("Transform")), world), Weight(point));

    /// <summary>The weight of a point or a class of a spawner's lists.</summary>
    /// <param name="entry">The entry of the list.</param>
    /// <exception cref="InvalidDataException">It is negative.</exception>
    internal static double Weight(PropertyBag entry) => NotNegative(entry.Get("Weight", DefaultWeight));

    private static DynamicLootPoint Point(Transform place, double weight) =>
        new(DecimalRounding.Round(place.Translation, LocationDigits), DecimalRounding.Round(TransformMath.ToRotator(place.Rotation), RotationDigits), weight);

    private static int? Count(PropertyBag values) => values.Contains("RandomActorCount") ? values.Get<int>("RandomActorCount") : null;

    private static double NotNegative(double weight) => weight >= 0 ? weight : throw new InvalidDataException($"a weight of {weight}");

    // A random rotation is a random yaw over the full turn, the default range.
    private static void ExpectFullTurn(PropertyBag values)
    {
        if (values.Contains("RandomRotationRange") && values.Get<PropertyBag>("RandomRotationRange") is { } range
            && (range.Get("Minimum", default(Rotator)) != default || range.Get("Maximum", s_fullTurn) != s_fullTurn))
        {
            throw new InvalidDataException("a random rotation other than a full turn");
        }
    }

    private static IEnumerable<PropertyBag> Weighted(PropertyBag values) => values.Get<object[]>("WeightedActorTypes", []).Cast<PropertyBag>();

    private static bool IsContainer(string path) => LootContainerBlueprintMembers.BlueprintPrefixes.Any(prefix => path.AsSpan(path.LastIndexOf('/') + 1).StartsWith(prefix, StringComparison.Ordinal));

    /// <summary>The Blueprint class path (<c>Package.Name_C</c>) of an imported class reference, or <see langword="null"/> when it is not a package import.</summary>
    private static string? ClassPath(CookedPackage package, ObjectReference reference)
    {
        if (!package.IsImportReference(reference.Value) || package.Header.Imports[-reference.Value - 1] is not { Kind: PackageObjectKind.PackageImport } import)
        {
            return null;
        }

        string path = package.Header.ImportedPackageNames[import.ImportedPackageIndex];
        return $"{path}.{path[(path.LastIndexOf('/') + 1)..]}_C";
    }
}
