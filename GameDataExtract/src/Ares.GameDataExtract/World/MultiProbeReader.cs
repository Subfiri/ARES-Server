using System.Collections.Immutable;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Loot;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>The MultiProbe tables of a map (see <see cref="MultiProbeReader"/>).</summary>
/// <param name="Model">What the points share, or null on a map without any.</param>
/// <param name="Points">The points, ordered by cell and actor name (ordinal).</param>
internal sealed record MultiProbeData(MultiProbeModel? Model, ImmutableArray<MultiProbePlacement> Points);

/// <summary>
/// Reads the MultiProbe extraction points of a map: their consoles, each with the spawn points its capsule can land at, and
/// what they share, from the Blueprints of the console and the capsule and the settings asset. Read the persistent level
/// and every cell with <see cref="ReadLevel"/>, then <see cref="Build"/>.
/// </summary>
internal sealed class MultiProbeReader
{
    private const int LocationDigits = 4;

    // Degrees a part may lean from float noise.
    private const double UprightTolerance = 1e-3;

    private readonly MapRuleSources _sources;
    private readonly ComponentReader _components;
    private readonly List<MultiProbePlacement> _points = [];

    /// <summary>A reader over <paramref name="sources"/>.</summary>
    /// <exception cref="InvalidDataException">One of the enums the points replicate differs.</exception>
    public MultiProbeReader(MapRuleSources sources, ComponentReader components)
    {
        _sources = sources;
        _components = components;
        sources.CheckEnum(MultiProbeClasses.CapsuleStateEnum);
        sources.CheckEnum(MultiProbeClasses.DoorAnimationEnum);
        sources.CheckEnum(MultiProbeClasses.DirectionEnum);
    }

    /// <summary>Reads the consoles placed in the level package <paramref name="cell"/>.</summary>
    /// <exception cref="InvalidDataException">A console or a landing spot does not decode as expected.</exception>
    public void ReadLevel(string cell, CookedPackage package)
    {
        foreach (ZenExport actor in PlacedActors.Actors(package).Where(actor => IsPoint(package, actor.Class)))
        {
            ExportRef placed = new(package, actor);
            (Vector3D location, _) = Place(placed, MultiProbeMembers.PointRoot);
            ImmutableArray<MultiProbeLandingSpot> spots =
            [
                .. _sources.Own(placed, [MultiProbeMembers.LandingSpots]).Get(MultiProbeMembers.LandingSpots, Array.Empty<object>())
                    .Cast<ObjectReference>().Select(reference => LandingSpot(placed, reference)),
            ];
            _points.Add(spots.IsEmpty ? throw new InvalidDataException($"{placed.Path} has no landing spot") : new MultiProbePlacement(cell, actor.Name, location, spots));
        }
    }

    /// <summary>The consoles read so far, and what they share.</summary>
    /// <exception cref="InvalidDataException">The map has consoles and a Blueprint does not decode as expected.</exception>
    public MultiProbeData Build() => new(_points.Count == 0 ? null : Model(),
        [.. _points.OrderBy(point => point.Cell, StringComparer.Ordinal).ThenBy(point => point.Actor, StringComparer.Ordinal)]);

    private static string ObjectName(string path) => path[(path.LastIndexOf('.') + 1)..];

    private static double Seconds(PropertyBag settings, string member, double defaultSeconds) => settings.Get(member, defaultSeconds) is >= 0 and < 3600 and var seconds
        ? seconds
        : throw new InvalidDataException($"{member} is {settings.Get(member, defaultSeconds)} s");

    private bool IsPoint(CookedPackage package, PackageObjectIndex index)
    {
        return index.Kind == PackageObjectKind.PackageImport
            && index.ImportedPackageIndex < package.Header.ImportedPackageNames.Count
            && package.Header.ImportedPackageNames[index.ImportedPackageIndex] == MultiProbeClasses.PointPackage
            && _sources.Packages.Resolve(package, index)?.Path == MultiProbeClasses.Point.Class;
    }

    private MultiProbeLandingSpot LandingSpot(ExportRef console, ObjectReference reference)
    {
        // The spots are actors of the console's own level: a client that has the one knows where the other is.
        if (reference.Value <= 0 || reference.Value > console.Package.Exports.Count)
        {
            throw new InvalidDataException($"{console.Path}: a landing spot is not in its level");
        }

        ExportRef spot = new(console.Package, console.Package.Exports[reference.Value - 1]);
        (Vector3D location, Rotator rotation) = Place(spot, MultiProbeMembers.LandingSpotRoot);
        return new MultiProbeLandingSpot(spot.Export.Name, location, rotation);
    }

    /// <summary>Where the level places an actor, from its root component. It may stand tilted on the ground.</summary>
    private (Vector3D Location, Rotator Rotation) Place(ExportRef actor, string root)
    {
        ZenExport component = actor.Package.Child(actor.Export.Index, root) ?? throw new InvalidDataException($"{actor.Path} has no {root}");
        return PlacedRoot.Read(_components.Scenes, new ExportRef(actor.Package, component), tilted: true);
    }

    /// <summary>What the points share.</summary>
    private MultiProbeModel Model()
    {
        ExportRef point = _sources.Export(MultiProbeClasses.PointPackage, "." + ObjectName(MultiProbeClasses.Point.Archetype));
        ExportRef capsule = _sources.Export(MultiProbeClasses.CapsulePackage, "." + ObjectName(MultiProbeClasses.Capsule.Archetype));
        if (_sources.Asset(point, MultiProbeMembers.CapsuleType).Path is var type && type != MultiProbeClasses.Capsule.Class)
        {
            throw new InvalidDataException($"{point.Path} calls {type}, not {MultiProbeClasses.Capsule.Class}");
        }

        PropertyBag times = _sources.Members(point, MultiProbeMembers.ArrivalDelay, MultiProbeMembers.EarlyDepartureTime, MultiProbeMembers.WarningOffset,
            MultiProbeMembers.GracePeriod, MultiProbeMembers.MaxGracePeriod);
        PropertyBag delays = _sources.Members(capsule, MultiProbeMembers.AbortDelay, MultiProbeMembers.ReenterDelay, MultiProbeMembers.OutsideDelay);
        double extraction = Seconds(delays, MultiProbeMembers.OutsideDelay, MultiProbeDefaults.OutsideDelaySeconds);
        ExportRef departure = Component(capsule, MultiProbeMembers.DepartureAnimation);
        (Vector3D centre, double radius) = OutsideSphere(capsule, SequenceLengthReader.Offset(_sources, departure, extraction));
        return new MultiProbeModel(
            ScriptWiring.MultiProbeExtractionType,
            Interaction(Component(point, MultiProbeClasses.SummonComponent)),
            Seconds(times, MultiProbeMembers.ArrivalDelay, MultiProbeDefaults.ArrivalDelaySeconds),
            SequenceLengthReader.Seconds(_sources, Component(capsule, MultiProbeMembers.ArrivalAnimation)),
            OpenSeconds(point),
            Seconds(times, MultiProbeMembers.EarlyDepartureTime, MultiProbeDefaults.EarlyDepartureSeconds),
            Seconds(times, MultiProbeMembers.WarningOffset, MultiProbeDefaults.WarningSeconds),
            Seconds(times, MultiProbeMembers.GracePeriod, MultiProbeDefaults.GraceSeconds),
            Seconds(times, MultiProbeMembers.MaxGracePeriod, MultiProbeDefaults.MaxGraceSeconds),
            SequenceLengthReader.Seconds(_sources, departure),
            extraction,
            Seconds(delays, MultiProbeMembers.AbortDelay, MultiProbeDefaults.AbortDelaySeconds),
            Seconds(delays, MultiProbeMembers.ReenterDelay, MultiProbeDefaults.ReenterDelaySeconds),
            centre,
            radius,
            PodInteraction(capsule, MultiProbeClasses.EnterComponents),
            PodInteraction(capsule, MultiProbeClasses.AbortComponents),
            PodInteraction(capsule, MultiProbeClasses.ReenterComponents),
            [.. MultiProbeClasses.EnterComponents.Select(name => SeatYaw(capsule, name))],
            SequenceLengthReader.Tilt(_sources, departure));
    }

    /// <summary>
    /// The yaw a character in a pod faces, on a capsule that is not turned: its animations line it up with its back to the way
    /// the pod's interaction <paramref name="name"/> faces, and none of them turns it. The pod hangs on the part of the capsule
    /// that flies off.
    /// </summary>
    private double SeatYaw(ExportRef capsule, string name)
    {
        ExportRef interaction = Component(capsule, name);
        SceneMembers scene = _components.Scenes.Scene(interaction.Package, interaction.Export);
        SceneMembers pod = scene.Parent is > 0 and var parent ? _components.Scenes.Scene(capsule.Package, capsule.Package.Exports[parent - 1]) : scene;
        return Upright(scene) && Upright(pod) && pod.Parent == Component(capsule, MultiProbeMembers.MovingRoot).Export.Index + 1
            ? DecimalRounding.Round(TransformMath.NormalizeAxis((scene.Rotation?.Yaw ?? 0) + (pod.Rotation?.Yaw ?? 0) + 180), LocationDigits)
            : throw new InvalidDataException($"{interaction.Path} does not stand upright in a pod on {MultiProbeMembers.MovingRoot}");

        static bool Upright(SceneMembers part) => part.Rotation is not { } turned || (Math.Abs(turned.Pitch) < UprightTolerance && Math.Abs(turned.Roll) < UprightTolerance);
    }

    private ExportRef Component(ExportRef classDefault, string name) =>
        _sources.Export(classDefault.Package.Name, $".{classDefault.Export.Name}:{name}");

    /// <summary>The seconds the capsule stays when nobody gets in, from the settings asset the console's Blueprint names.</summary>
    private double OpenSeconds(ExportRef point)
    {
        ExportRef settings = _sources.Asset(point, HatchMembers.SettingsDataAsset);
        (_, string settingsClass) = _sources.ScriptClassOf(settings.Package, settings.Export.Class, settings.Path);
        PropertyBag times = settingsClass == HatchClasses.SettingsClass
            ? _sources.Members(settings, MultiProbeMembers.OpenTime)
            : throw new InvalidDataException($"{settings.Path} is a {settingsClass}, not a {HatchClasses.SettingsClass}");
        return times.Contains(MultiProbeMembers.OpenTime)
            ? Seconds(times, MultiProbeMembers.OpenTime, 0)
            : throw new InvalidDataException($"{settings.Path} sets no {MultiProbeMembers.OpenTime}");
    }

    /// <summary>
    /// The sphere in which players outside the pods are extracted, relative to the landing spot, once the capsule has moved
    /// by <paramref name="moved"/>: it hangs on the part of the capsule the departure animation moves.
    /// </summary>
    private (Vector3D Centre, double Radius) OutsideSphere(ExportRef capsule, Vector3D moved)
    {
        ExportRef sphere = Component(capsule, MultiProbeMembers.OutsideSphere);
        SceneMembers scene = _components.Scenes.Scene(sphere.Package, sphere.Export);
        ExportRef moving = Component(capsule, MultiProbeMembers.MovingRoot);
        SceneMembers root = _components.Scenes.Scene(moving.Package, moving.Export);
        if (scene.Parent != moving.Export.Index + 1 || scene is not { Rotation: null, Scale: null } || root is not { Location: null, Rotation: null, Scale: null })
        {
            throw new InvalidDataException($"{sphere.Path} is not a plain sphere on {MultiProbeMembers.MovingRoot}");
        }

        Vector3D at = scene.Location ?? default;
        return (DecimalRounding.Round(new Vector3D(at.X + moved.X, at.Y + moved.Y, at.Z + moved.Z), LocationDigits),
            _components.Shape(sphere.Package, sphere.Export, CollisionComponentKind.Sphere).Radius);
    }

    /// <summary>The interaction the components <paramref name="names"/> of the pods share.</summary>
    private MultiProbeInteraction PodInteraction(ExportRef capsule, ImmutableArray<string> names)
    {
        MultiProbeInteraction[] pods = [.. names.Select(name => Interaction(Component(capsule, name))).Distinct()];
        return pods.Length == 1 ? pods[0] : throw new InvalidDataException($"{capsule.Path}: the pods' {names[0]} … {names[^1]} differ");
    }

    /// <summary>An interaction template of a Blueprint over the standard interaction's class defaults.</summary>
    private MultiProbeInteraction Interaction(ExportRef template)
    {
        PropertyBag settings = _sources.Members(template, ExtractionMembers.InteractionType, ExtractionMembers.HoldDuration, ExtractionMembers.AlignmentTime,
            ExtractionMembers.AnimationContainer, MultiProbeMembers.TaggedAnimationContainers);
        StandardInteractionType type = (StandardInteractionType)settings.Get(ExtractionMembers.InteractionType, (byte)StandardInteractionDefaults.InteractionType);
        string? downed = settings.Get(MultiProbeMembers.TaggedAnimationContainers, Array.Empty<KeyValuePair<object, object>>()) switch
        {
            [] => null,
            [var entry] when MapRuleSources.Tag((PropertyBag)entry.Key) == MultiProbeMembers.DownedTag => Container(template, (ObjectReference)entry.Value),
            _ => throw new InvalidDataException($"{template.Path} has an animation container for another tag than {MultiProbeMembers.DownedTag}"),
        };

        return type is StandardInteractionType.Press or StandardInteractionType.Hold
            ? new MultiProbeInteraction(
                type,
                settings.Contains(ExtractionMembers.HoldDuration) ? LootNumbers.Single(settings.Get<float>(ExtractionMembers.HoldDuration)) : StandardInteractionDefaults.HoldSeconds,
                settings.Contains(ExtractionMembers.AlignmentTime)
                    ? LootNumbers.Single(settings.Get<float>(ExtractionMembers.AlignmentTime))
                    : InteractionMovementParameters.DefaultAlignmentSeconds,
                Container(template, settings.Get(ExtractionMembers.AnimationContainer, default(ObjectReference))),
                downed)
            : throw new InvalidDataException($"{template.Path} is a {type} interaction");
    }

    private string? Container(ExportRef template, ObjectReference reference) => reference.IsNull
        ? null
        : (_sources.Packages.Reference(template.Package, reference.Value) ?? throw new InvalidDataException($"{template.Path}: the animation container is a script object")).Package.Name;
}
