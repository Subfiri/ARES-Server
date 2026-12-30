using System.Collections.Immutable;
using System.Text;
using System.Text.RegularExpressions;
using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Scripts;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads a map's loot placement limiters (<see cref="LootLimiter"/>): the <c>ALootPlacementLimiter</c> actors of the
/// persistent level and the cells. An actor gives its <c>Limits</c> (gameplay tag to <c>FLootContainerLimitConfig</c>)
/// and its label; its gatherer component (<c>ULootPlacementLimiterComponent</c>, attached to the actor's <c>Root</c>)
/// the gathering method, radius and volumes, and the world transform: the component gathers around its own place, which
/// can be moved and turned from the actor's. The game tests a point against that place, rotation and radius only, so the
/// actor's scale does not matter. A member a block does not store stays unset. The volumes are actors of the persistent
/// level or of a cell, read as hulls (see <see cref="LootVolumeReader"/>); volumes stored with another gathering method
/// play no part and are left out. Locations are rounded to 2 decimal places and rotations to 3. Read every cell with
/// <see cref="ReadCell"/>, then <see cref="Build"/>.
/// </summary>
internal sealed partial class LootLimiterReader
{
    private const string LimiterClass = "ALootPlacementLimiter";
    private const string ComponentClass = "ULootPlacementLimiterComponent";
    private const string ConfigStruct = "FLootContainerLimitConfig";
    private const string MethodEnum = "EEnvironmentalLootSocketGatheringMethod";
    private const int LocationDigits = 2;
    private const int RotationDigits = 3;
    private const int MaxLimits = 64;
    private const int MaxVolumes = 64;
    private const int GameplayTagMembers = 1;

    private static readonly PackageObjectIndex s_limiter = PackageObjectIndex.FromScriptPath("/Script/Angelscript.LootPlacementLimiter");
    private static readonly PackageObjectIndex s_component = PackageObjectIndex.FromScriptPath("/Script/Angelscript.LootPlacementLimiterComponent");
    private static readonly PackageObjectIndex s_sceneComponent = PackageObjectIndex.FromScriptPath(SceneComponentMembers.ClassPath);

    /// <summary>The method names in <c>EEnvironmentalLootSocketGatheringMethod</c> order and the shape each gives.</summary>
    private static readonly (string Method, LootLimiterShape Shape)[] s_methods =
    [
        ("None", LootLimiterShape.None),
        ("WithinSphere", LootLimiterShape.Sphere),
        ("WithinBox", LootLimiterShape.Box),
        ("WithinVolume", LootLimiterShape.Volumes),
    ];

    // The scene members a gatherer component may store.
    private static readonly HashSet<int> s_componentSceneMembers =
        [SceneComponentMembers.AttachParent, SceneComponentMembers.RelativeLocation, SceneComponentMembers.RelativeRotation, SceneComponentMembers.RelativeScale3D];

    private readonly SceneResolver _scenes;
    private readonly string _mapPackage;
    private readonly Dictionary<string, string> _placedLevels;
    private readonly ScriptMemberChain _limiter;
    private readonly ScriptMemberChain _component;
    private readonly ScriptMemberChain _config;
    private readonly List<Row> _rows = [];

    /// <summary>
    /// A reader for the cells of map package <paramref name="mapPackage"/> and any <paramref name="placedLevels"/>, with the member chains of <paramref name="layouts"/>.
    /// </summary>
    /// <exception cref="InvalidDataException">A class, struct or enum the reader needs changed.</exception>
    public LootLimiterReader(SceneResolver scenes, ScriptLayouts layouts, string mapPackage, IReadOnlyList<LevelInstance>? placedLevels = null)
    {
        _scenes = scenes;
        _mapPackage = mapPackage;
        _placedLevels = (placedLevels ?? []).ToDictionary(level => level.Level.Package, level => level.Level.WorldName, StringComparer.Ordinal);
        _limiter = ScriptMemberChain.Of(layouts, LimiterClass, "Root", "LootContainerLimiterSocketGatherer", "Limits");
        _component = ScriptMemberChain.Of(layouts, ComponentClass, "SocketGatheringMethod", "SocketGatheringRadius", "Volumes");
        _config = ScriptMemberChain.Of(layouts, ConfigStruct, "bUnlimited", "Limit", "NumSpawned");
        ScriptMemberChain.ExpectEnum(layouts, MethodEnum, [.. s_methods.Select(method => method.Method)]);
    }

    /// <summary>Reads the limiters placed in <paramref name="cell"/>.</summary>
    /// <exception cref="InvalidDataException">A limiter or its components do not decode as expected.</exception>
    public void ReadCell(MapCell cell, CookedPackage package)
    {
        string cellName = MapCells.Name(cell, _mapPackage, _placedLevels.Keys.ToHashSet(StringComparer.Ordinal));
        foreach (ZenExport export in package.Exports.Where(export => export.Class == s_limiter))
        {
            string actor = ExportChains.PlacedActorName(package, export) ?? throw new InvalidDataException($"{package.Header.ExportPath(export.Index)} is not a placed actor");
            try
            {
                _rows.Add(ReadLimiter(package, export, cellName, actor, MapCells.DataLayer(cell)));
            }
            catch (InvalidDataException error)
            {
                throw new InvalidDataException($"{package.Header.ExportPath(export.Index)}: {error.Message}", error);
            }
        }
    }

    /// <summary>
    /// The limiters ordered by cell and actor name (ordinal), with the hulls of their volumes from the levels of
    /// <paramref name="packages"/> that place them.
    /// </summary>
    /// <exception cref="InvalidDataException">A volume does not decode as expected.</exception>
    public ImmutableArray<LootLimiter> Build(PackageCache packages)
    {
        Dictionary<VolumeActor, LootVolumeHulls> volumes = [];
        foreach (IGrouping<string, VolumeActor> level in _rows.SelectMany(row => row.Volumes).Distinct().GroupBy(volume => volume.Package, StringComparer.Ordinal))
        {
            CookedPackage package = packages.Load(level.Key) ?? throw new InvalidDataException($"{level.Key} is not in the game archives");
            HashSet<string> names = [.. level.Select(volume => volume.Actor)];
            foreach ((string name, LootVolumeHulls hulls) in LootVolumeReader.Read(_scenes, package, names, skipFlat: false))
            {
                volumes[new VolumeActor(level.Key, name)] = hulls;
            }
        }

        return [.. _rows
            .OrderBy(row => row.Cell, StringComparer.Ordinal)
            .ThenBy(row => row.Actor, StringComparer.Ordinal)
            .Select(row => new LootLimiter(
                row.Cell,
                row.Actor,
                row.Label,
                row.DataLayer,
                row.Shape,
                row.Location,
                row.Rotation,
                row.Radius,
                [.. row.Volumes.Select(volume => new LootLimiterVolume(volume.Actor, volumes[volume].Hulls))],
                row.Limits))];
    }

    private Row ReadLimiter(CookedPackage package, ZenExport export, string cell, string actor, string? dataLayer)
    {
        UnversionedHeader header = UnversionedHeader.Read(package.Data, CookedPackage.StartOf(export));
        int rootComponentIndex = _limiter.Count + ActorMembers.RootComponent;
        int[] expected = [_limiter.Index("Root"), _limiter.Index("LootContainerLimiterSocketGatherer"), _limiter.Index("Limits"), rootComponentIndex];
        if (!header.Members.Select(member => member.Index).SequenceEqual(expected) || header.Members.Any(member => !member.IsNonZero))
        {
            throw new InvalidDataException($"actor members ({string.Join(", ", header.Members.Select(member => member.Index))})");
        }

        PlacedActorValues values = new(package, export, header);
        int rootValue = values.Reference();
        int componentValue = values.Reference();
        LootLimit[] limits = ReadLimits(values);
        int rootComponent = values.Reference();
        string label = values.ActorTrailer();
        ZenExport root = OwnExport(package, rootValue, "Root");
        ZenExport component = OwnExport(package, componentValue, "gatherer component");
        string[] own = [.. package.ChildrenOf(export.Index).Select(child => child.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        string[] expectedOwn = [.. new[] { root.Name, component.Name }.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        if (rootComponent != rootValue || root.Class != s_sceneComponent || component.Class != s_component || !own.SequenceEqual(expectedOwn, StringComparer.Ordinal)
            || !IsOwnedBy(root, export) || !IsOwnedBy(component, export))
        {
            throw new InvalidDataException($"unexpected components ({string.Join(", ", own)})");
        }

        (byte? method, double? radius, VolumeActor[] volumes, SceneMembers gatherer) = ReadComponent(package, component);
        if (gatherer.Parent != rootValue)
        {
            throw new InvalidDataException("the gatherer component is not attached to Root");
        }

        LootLimiterShape? shape = method is { } stored ? s_methods[stored].Shape : null;
        SceneMembers scene = _scenes.Scene(package, root);
        if (scene.Parent is { } rootParent && (rootParent != 0 || shape is not (LootLimiterShape.None or LootLimiterShape.Volumes)))
        {
            throw new InvalidDataException(rootParent != 0 ? "Root has an attach parent" : "a sphere or box limiter lost its attach parent in the cook");
        }

        Transform place = TransformMath.FromParts(gatherer.Location ?? default, gatherer.Rotation ?? default, gatherer.Scale ?? Vector3D.One);
        Transform world = TransformMath.Compose(place, _scenes.WorldTransform(package, root));
        if (shape == LootLimiterShape.Volumes && volumes.Length == 0)
        {
            throw new InvalidDataException("a volume limiter without volumes");
        }

        return new Row(cell, actor, label, dataLayer, shape, DecimalRounding.Round(world.Translation, LocationDigits),
            DecimalRounding.Round(TransformMath.ToRotator(world.Rotation), RotationDigits), radius, shape == LootLimiterShape.Volumes ? volumes : [], limits);
    }

    /// <summary>The <c>Limits</c> map: per gameplay tag, the members the entry stores (the others unset).</summary>
    private LootLimit[] ReadLimits(PlacedActorValues values)
    {
        int removed = values.Int32();
        int count = values.Int32();
        if (removed != 0 || count is <= 0 or > MaxLimits)
        {
            throw new InvalidDataException($"limits map header {removed}, {count}");
        }

        LootLimit[] limits = new LootLimit[count];
        int unlimitedIndex = _config.Index("bUnlimited");
        int limitIndex = _config.Index("Limit");
        for (int i = 0; i < count; i++)
        {
            UnversionedHeader tag = values.StructHeader(GameplayTagMembers);
            if (tag.Members is not [{ Index: 0, IsNonZero: true }])
            {
                throw new InvalidDataException("unexpected gameplay tag members");
            }

            string name = values.Name();
            UnversionedHeader config = values.StructHeader(_config.Count);
            if (config.Members.Any(member => member.Index != unlimitedIndex && member.Index != limitIndex))
            {
                throw new InvalidDataException($"limit config members ({string.Join(", ", config.Members.Select(member => member.Index))})");
            }

            // A member missing from the header stays unset; a zero-masked one is zero (false).
            bool? unlimited = config.Contains(unlimitedIndex) ? config.IsNonZero(unlimitedIndex) && Bool(values.Byte()) : null;
            int? limit = config.Contains(limitIndex) ? config.IsNonZero(limitIndex) ? values.Int32() : 0 : null;
            limits[i] = limit is not < 0 ? new LootLimit(name, unlimited, limit) : throw new InvalidDataException($"limit {limit}");
        }

        return limits;
    }

    /// <summary>Gathering method and radius (null when not stored), volume actors and scene members of a gatherer component.</summary>
    private (byte? Method, double? Radius, VolumeActor[] Volumes, SceneMembers Scene) ReadComponent(CookedPackage package, ZenExport export)
    {
        SceneMembers scene = ScenePart.Read(package, export, _component.Count, NativeTail.None);
        UnversionedHeader header = scene.Header;
        int methodIndex = _component.Index("SocketGatheringMethod");
        int radiusIndex = _component.Index("SocketGatheringRadius");
        int volumesIndex = _component.Index("Volumes");
        if (header.Members.Any(member => member.Index != methodIndex && member.Index != radiusIndex && member.Index != volumesIndex
            && !s_componentSceneMembers.Contains(member.Index - _component.Count)))
        {
            throw new InvalidDataException($"component members ({string.Join(", ", header.Members.Select(member => member.Index))})");
        }

        PlacedActorValues values = new(package, export, header);
        byte? method = header.Contains(methodIndex) ? header.IsNonZero(methodIndex) ? values.Byte() : (byte)0 : null;
        double? radius = header.Contains(radiusIndex) ? header.IsNonZero(radiusIndex) ? values.Double() : 0.0 : null;
        List<VolumeActor> volumes = [];
        int count = header.IsNonZero(volumesIndex) ? values.Count(MaxVolumes) : 0;
        for (int i = 0; i < count; i++)
        {
            string volumePackage = values.Name();
            string asset = values.Name();
            string subPath = SubPath(package, values);
            Match match = VolumePath().Match(subPath);
            bool isMapVolume = MapCells.IsLevel(volumePackage, _mapPackage) && asset == _mapPackage[(_mapPackage.LastIndexOf('/') + 1)..];
            bool isPlacedVolume = _placedLevels.TryGetValue(volumePackage, out string? worldName) && asset == worldName;
            if ((!isMapVolume && !isPlacedVolume) || !match.Success)
            {
                throw new InvalidDataException($"volume {volumePackage} {asset} {subPath} is not an actor of the map");
            }

            volumes.Add(new VolumeActor(volumePackage, match.Groups[1].Value));
        }

        return values.Offset == scene.ScenePartOffset && (method is null || method < s_methods.Length)
            ? (method, radius, [.. volumes], scene)
            : throw new InvalidDataException("the component block does not end where expected");
    }

    /// <summary>
    /// The sub-path string of a soft object path: an int32 byte length, then that many one-byte characters, trailing zeros
    /// dropped (the terminator may be missing).
    /// </summary>
    /// <exception cref="InvalidDataException">The length is negative or runs past the export.</exception>
    private static string SubPath(CookedPackage package, PlacedActorValues values)
    {
        int length = values.Int32();
        if (length < 0)
        {
            throw new InvalidDataException($"Unsupported sub-path length {length}");
        }

        int at = values.Offset;
        values.Skip(length);
        return Encoding.UTF8.GetString(package.Data.AsSpan(at, length).TrimEnd((byte)0));
    }

    private static bool IsOwnedBy(ZenExport child, ZenExport actor) => child.Outer.Kind == PackageObjectKind.Export && child.Outer.ExportIndex == actor.Index;

    private static bool Bool(byte value) => value switch
    {
        0 => false,
        1 => true,
        _ => throw new InvalidDataException($"bool byte {value}"),
    };

    private static ZenExport OwnExport(CookedPackage package, int value, string member)
    {
        return value > 0 && value <= package.Exports.Count ? package.Exports[value - 1] : throw new InvalidDataException($"{member} is not an export of the package");
    }

    [GeneratedRegex(@"^PersistentLevel\.([A-Za-z0-9_]+)$", RegexOptions.CultureInvariant)]
    private static partial Regex VolumePath();

    private sealed record Row(
        string Cell,
        string Actor,
        string Label,
        string? DataLayer,
        LootLimiterShape? Shape,
        Vector3D Location,
        Rotator Rotation,
        double? Radius,
        VolumeActor[] Volumes,
        LootLimit[] Limits);

    // A volume actor by the level package that places it.
    private readonly record struct VolumeActor(string Package, string Actor);
}
