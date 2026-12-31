using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads a map's climbable ladders (<see cref="LadderPlacement"/>): the actors of the persistent level and the generated
/// cells that have a component of <see cref="LadderLogic.SpawningComponentClass"/>, with the top of their root spline
/// component and that spline's relative transform (it has no attach parent, so this is the ladder's world transform, and
/// the transform of the climbable actor the server spawns attached to it). The spline's curves, its transform and the
/// logic data come from the ladder itself or else from its Blueprint's component templates. Read every cell with
/// <see cref="ReadCell"/>, then <see cref="Build"/>.
/// </summary>
internal sealed class LadderReader
{
    private const string ClassDefaultPrefix = "Default__";
    private const double MaxSplineOffset = 10;
    private const double MaxSplineTop = 10000;
    private const double MaxCoordinate = 1e7;

    /// <summary>A pitch or roll up to this, in degrees, is what is left of rounding on an upright ladder.</summary>
    private const double UprightTilt = 1e-6;

    private const double LengthTolerance = 0.01;

    private static readonly PackageObjectIndex s_spawningComponent = PackageObjectIndex.FromScriptPath(LadderLogic.SpawningComponentClass);
    private static readonly PackageObjectIndex s_splineComponent = PackageObjectIndex.FromScriptPath(SplineComponentMembers.ClassPath);

    private readonly MapRuleSources _sources;
    private readonly SceneResolver _scenes;
    private readonly List<LadderPlacement> _ladders = [];
    private readonly HashSet<ArchetypeClass> _blueprintLogic = [];
    private readonly Dictionary<string, ArchetypeClass> _logicOfData = new(StringComparer.Ordinal);

    /// <summary>A reader over <paramref name="sources"/> that reads component transforms with <paramref name="scenes"/>.</summary>
    public LadderReader(MapRuleSources sources, SceneResolver scenes)
    {
        _sources = sources;
        _scenes = scenes;
    }

    /// <summary>Reads the ladders placed in <paramref name="cell"/>.</summary>
    /// <exception cref="InvalidDataException">A ladder has no spline, or its spline, transform or logic data does not decode.</exception>
    public void ReadCell(MapCell cell, CookedPackage package)
    {
        HashSet<int> levels = PlacedActors.Levels(package);
        foreach (ZenExport component in package.Exports.Where(export => export.Class == s_spawningComponent))
        {
            if (PlacedActors.ActorOf(package, component, levels) is not { } actor)
            {
                continue;
            }

            try
            {
                _ladders.Add(Read(cell, package, actor, component));
            }
            catch (InvalidDataException error)
            {
                throw new InvalidDataException($"{package.Header.ExportPath(actor.Index)}: {error.Message}", error);
            }
        }
    }

    /// <summary>
    /// The ladders ordered by cell and actor name (ordinal), and the class the logic data of the ladders' Blueprints names
    /// with its class default (<see langword="null"/> for a map without ladders).
    /// </summary>
    /// <exception cref="InvalidDataException">Two ladders share a cell and name, or the ladder Blueprints name several classes.</exception>
    public (ImmutableArray<LadderPlacement> Ladders, ArchetypeClass? Logic) Build()
    {
        if (_ladders.Count == 0)
        {
            return ([], null);
        }

        if (_ladders.GroupBy(row => (row.Cell, row.Actor)).FirstOrDefault(group => group.Count() > 1) is { } repeated)
        {
            throw new InvalidDataException($"{repeated.Count()} ladders are {repeated.Key.Cell} {repeated.Key.Actor}");
        }

        if (_blueprintLogic.Count != 1)
        {
            throw new InvalidDataException($"The ladder Blueprints name several logic classes: {string.Join(", ", _blueprintLogic.Select(logic => logic.Class).Order(StringComparer.Ordinal))}");
        }

        ArchetypeClass shared = _blueprintLogic.Single();
        return ([.. _ladders
            .Select(row => row.Logic == shared ? row with { Logic = null } : row)
            .OrderBy(row => row.Cell, StringComparer.Ordinal).ThenBy(row => row.Actor, StringComparer.Ordinal)], shared);
    }

    private LadderPlacement Read(MapCell cell, CookedPackage package, ZenExport actor, ZenExport component)
    {
        ZenExport[] splines = [.. package.ChildrenOf(actor.Index).Where(child => child.Class == s_splineComponent)];
        if (splines.Length != 1)
        {
            throw new InvalidDataException($"a ladder with {splines.Length} splines");
        }

        ExportRef spline = new(package, splines[0]);
        double top = SplineTop(spline);
        (Vector3D location, Rotator rotation) = SplineTransform(spline);
        return new LadderPlacement(cell.PackageName, actor.Name, top, location, rotation.Yaw)
        {
            Pitch = rotation.Pitch,
            Roll = rotation.Roll,
            Logic = Logic(new ExportRef(package, component)),
            DataLayer = MapCells.DataLayer(cell),
        };
    }

    /// <summary>
    /// The class of the ladder's climbable actor. The class its Blueprint names is noted, which the ladders of a map
    /// share; the ladder may name logic data of its own.
    /// </summary>
    private ArchetypeClass Logic(ExportRef component)
    {
        if (_sources.Flags(component, [LadderLogic.AllowAutoClimbOffTop]).GetValueOrDefault(LadderLogic.AllowAutoClimbOffTop, LadderParameters.AutoClimbOffTop) != LadderParameters.AutoClimbOffTop)
        {
            throw new InvalidDataException($"the ladder changes {LadderLogic.AllowAutoClimbOffTop}, which is not supported");
        }

        IReadOnlyList<ExportRef> chain = _sources.Archetypes(component);
        ArchetypeClass shared = LogicOf(chain.Skip(1)) ?? throw new InvalidDataException("the ladder's Blueprint names no logic data");
        _blueprintLogic.Add(shared);
        return LogicOf(chain.Take(1)) ?? shared;
    }

    /// <summary>The logic class of the first of <paramref name="components"/> that names logic data, if one does.</summary>
    private ArchetypeClass? LogicOf(IEnumerable<ExportRef> components)
    {
        foreach (ExportRef component in components)
        {
            PropertyBag own = _sources.Own(component, [LadderLogic.LogicData]);
            if (own.Contains(LadderLogic.LogicData))
            {
                return LogicClass(_sources.Packages.Reference(component.Package, own.Get<ObjectReference>(LadderLogic.LogicData).Value)
                    ?? throw new InvalidDataException("the ladder's logic data is null"));
            }
        }

        return null;
    }

    /// <summary>
    /// The class that logic data names, with its class default, which has the climb interaction components. The data must set
    /// nothing else: its other members keep the values ladders are climbed with (<see cref="LadderLogic.CycleHeight"/>).
    /// </summary>
    private ArchetypeClass LogicClass(ExportRef data)
    {
        if (_logicOfData.TryGetValue(data.Path, out ArchetypeClass known))
        {
            return known;
        }

        UnversionedHeader header = UnversionedHeader.Read(data.Package.Data, CookedPackage.StartOf(data.Export));
        PropertyBag members = _sources.Own(data, [LadderLogic.LadderClass]);
        if (header.Members.Count != 1 || !members.Contains(LadderLogic.LadderClass))
        {
            throw new InvalidDataException($"{data.Path} sets members {string.Join(", ", header.Members.Select(member => member.Index))}, expected only {LadderLogic.LadderClass}");
        }

        ExportRef type = _sources.Packages.Reference(data.Package, members.Get<ObjectReference>(LadderLogic.LadderClass).Value)
            ?? throw new InvalidDataException($"{data.Path} names no class");
        CookedPackage package = type.Package;
        string defaultName = ClassDefaultPrefix + type.Export.Name;
        ZenExport classDefault = package.Exports.SingleOrDefault(export => export.Outer.IsNull && export.Name == defaultName)
            ?? throw new InvalidDataException($"{package.Name} has no single {defaultName}");
        if (LadderLogic.InteractionComponents.FirstOrDefault(name => package.Child(classDefault.Index, name) is null) is { } missing)
        {
            throw new InvalidDataException($"{package.Name} has no {missing}");
        }

        ArchetypeClass logic = new(type.Path, package.Header.ExportPath(classDefault.Index));
        _logicOfData[data.Path] = logic;
        return logic;
    }

    /// <summary>
    /// The world location and rotation of a ladder's root spline, which must have no attach parent and no scale: as the
    /// level stores them, or moved with the level where the map places it. A location is always stored; a rotation that is
    /// not is the template's.
    /// </summary>
    private (Vector3D Location, Rotator Rotation) SplineTransform(ExportRef spline)
    {
        IReadOnlyList<SceneMembers> chain = [.. _sources.Archetypes(spline).Select(current => _scenes.Scene(current.Package, current.Export))];
        if (chain.Any(scene => scene.Parent is not (null or 0)) || chain.Any(scene => scene.Scale is { } scale && scale != Vector3D.One) || chain[0].Location is not { } at)
        {
            throw new InvalidDataException($"spline transform members {string.Join(", ", chain[0].Header.Members.Select(member => member.Index))}");
        }

        Rotator turn = chain.Select(scene => scene.Rotation).FirstOrDefault(rotation => rotation is not null) ?? default;
        if (_scenes.IsPlaced(spline.Package))
        {
            (at, turn) = PlacedRoot.Composed(_scenes.WorldTransform(spline.Package, spline.Export));
        }

        return Math.Abs(at.X) < MaxCoordinate && Math.Abs(at.Y) < MaxCoordinate && Math.Abs(at.Z) < MaxCoordinate && double.IsFinite(turn.Pitch + turn.Yaw + turn.Roll)
            ? (new Vector3D(at.X + 0.0, at.Y + 0.0, at.Z + 0.0), new Rotator(Tilt(turn.Pitch), turn.Yaw + 0.0, Tilt(turn.Roll)))
            : throw new InvalidDataException($"implausible spline transform {at} {turn}");
    }

    private static double Tilt(double degrees) => Math.Abs(degrees) <= UprightTilt ? 0 : degrees;

    /// <summary>
    /// Local Z of the last point of a ladder's spline. Its segments must be straight and their lengths add up to the last
    /// distance of the reparameterization table, and the point must lie above the ladder's origin by a climb cycle or more.
    /// </summary>
    private double SplineTop(ExportRef spline)
    {
        PropertyBag members = _sources.Members(spline, SplineComponentMembers.SplineCurves);
        if (members.Get<byte[]>(SplineComponentMembers.Spline, []).Any(value => value != 0))
        {
            throw new InvalidDataException($"the spline stores its curves in {SplineComponentMembers.Spline}, which is not supported");
        }

        PropertyBag curves = members.Get<PropertyBag>(SplineComponentMembers.SplineCurves);
        IReadOnlyList<PropertyBag> points = Points(curves, SplineCurvesMembers.Position);
        IReadOnlyList<PropertyBag> distances = Points(curves, SplineCurvesMembers.ReparamTable);
        if (points.Any(point => point.Get<byte>(InterpCurveMembers.InterpMode) != InterpCurveMembers.LinearMode))
        {
            throw new InvalidDataException("non-linear spline segments");
        }

        IReadOnlyList<Vector3D> positions = [.. points.Select(point => point.Get<Vector3D>(InterpCurveMembers.OutVal))];
        double length = positions.Zip(positions.Skip(1), Distance).Sum();
        double stored = distances[^1].Get<float>(InterpCurveMembers.InVal);
        if (Math.Abs(length - stored) > LengthTolerance)
        {
            throw new InvalidDataException($"point distances {length} differ from the stored spline length {stored}");
        }

        Vector3D top = positions[^1];
        return Math.Abs(top.X) <= MaxSplineOffset && Math.Abs(top.Y) <= MaxSplineOffset && top.Z is >= LadderLogic.CycleHeight and < MaxSplineTop
            ? top.Z
            : throw new InvalidDataException($"last spline point {top} is not one climb cycle or more above the ladder origin");
    }

    private static PropertyBag[] Points(PropertyBag curves, string name)
    {
        PropertyBag[] points = [.. curves.Get<PropertyBag>(name).Get<object[]>(InterpCurveMembers.Points).Cast<PropertyBag>()];
        return points.Length >= 2 ? points : throw new InvalidDataException($"the spline's {name} curve has {points.Length} points");
    }

    private static double Distance(Vector3D a, Vector3D b)
    {
        double x = b.X - a.X;
        double y = b.Y - a.Y;
        double z = b.Z - a.Z;
        return Math.Sqrt((x * x) + (y * y) + (z * z));
    }
}
