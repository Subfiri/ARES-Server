using Ares.Common.GameData;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Enemies;

namespace Ares.GameDataExtract.Enemies;

/// <summary>
/// Reads the queries an ARC finds places with. What they say about other ARCs and about ways over the ground is left out: the
/// raid only takes places the ARC gets to.
/// </summary>
internal sealed class ArcPlacesReader
{
    private const string Generators = "/Script/AIModule.EnvQueryGenerator_";
    private const string Tests = "/Script/AIModule.EnvQueryTest_";
    private const string ShapeClass = "/Script/EmbarkAI.EmbarkEnvQueryGenerator_DynamicShape";
    private const string LookAhead = "LookAheadTime";

    // Values of the engine's enums.
    private const byte AnyOfBestQuarter = 2;
    private const byte OnlyScores = 1;
    private const byte OnlyFilters = 0;
    private const byte ByMinimum = 0;
    private const byte ByMaximum = 1;
    private const byte Inverse = 2;
    private const byte ClampToValue = 1;
    private const byte ClampToFilter = 2;
    private const byte BetweenPoints = 0;
    private const byte AlongRotation = 1;
    private const double Quarter = 0.25;

    // How far from the middle of a shape that stores none the curves end, in centimetres.
    private const double DefaultSpan = 10000;

    // What else a test may compare a place with: those are about other ARCs.
    private static readonly HashSet<string> s_others = new(StringComparer.Ordinal) { "EQContext_FriendlyMoveRequests", "EQContext_RelevantFriendlyActors" };

    private static readonly Dictionary<string, ArcPlaceOf> s_points = new(StringComparer.Ordinal)
    {
        ["EnvQueryContext_Item"] = ArcPlaceOf.Place,
        ["EnvQueryContext_Querier"] = ArcPlaceOf.Self,
        ["EQContext_QuerierPawn"] = ArcPlaceOf.Self,
        ["EQContext_HomeLocation"] = ArcPlaceOf.Home,
        ["EQContext_LastKnownMostRelevantTargetLocation"] = ArcPlaceOf.Target,
        ["EQContext_MostRelevantTargetActor"] = ArcPlaceOf.Target,
        ["EQContext_RelevantTargetActors"] = ArcPlaceOf.Target,
        ["BP_EnvQueryContext_FrontOfQuerier_C"] = ArcPlaceOf.Ahead,
        ["BP_EnvQueryContext_LeftOfQuerier_C"] = ArcPlaceOf.LeftOf,
        ["BP_EnvQueryContext_RightOfQuerier_C"] = ArcPlaceOf.RightOf,
    };

    private readonly ItemSources _sources;
    private readonly ArcBlueprints _blueprints;

    /// <summary>A reader over <paramref name="sources"/>.</summary>
    public ArcPlacesReader(ItemSources sources) => (_sources, _blueprints) = (sources, new ArcBlueprints(sources));

    /// <summary>Reads how a place is found.</summary>
    /// <param name="query">The class that names the query.</param>
    /// <returns>The way.</returns>
    /// <exception cref="InvalidDataException">The query does not decode, or holds something that is not known.</exception>
    public ArcPlaces Read(ExportRef query)
    {
        PropertyBag asked = _blueprints.ScriptMembers(ArcBlueprints.ClassDefault(query));
        ExportRef asset = Reference(ArcBlueprints.ClassDefault(query), asked.Get<ObjectReference>("EnvQuery"));
        ExportRef[] options = Exports(asset, Values(asset, ArcBehaviorStructs.Query).Get<object[]>("Options"));
        if (options.Length != 1)
        {
            throw new InvalidDataException($"{asset.Path} has {options.Length} ways to find places");
        }

        PropertyBag option = Values(options[0], ArcBehaviorStructs.QueryOption);
        return new ArcPlaces(
            [.. Rings(Reference(options[0], option.Get<ObjectReference>("Generator")))],
            [.. Exports(options[0], option.Get<object[]>("Tests")).Select(Test).OfType<ArcPlaceTest>()])
        {
            AnyOf = asked.Get<byte>("QueryRunMode", 0) == AnyOfBestQuarter ? Quarter : 0,
        };
    }

    private IEnumerable<ArcPlaceRing> Rings(ExportRef generator)
    {
        switch (ScriptClass(generator))
        {
            case ShapeClass:
                PropertyBag shape = Values(generator, ArcBehaviorStructs.ShapeGenerator);
                return
                [
                    new ArcPlaceRing(
                        Point(generator, shape, "Center") ?? throw new InvalidDataException($"{generator.Path} lies around other ARCs"),
                        Point(generator, shape, "Toward") ?? throw new InvalidDataException($"{generator.Path} lies toward other ARCs"),
                        shape.Get("MaxDistance", (float)DefaultSpan),
                        Curve("InnerRadius"), Curve("OuterRadius"), Curve("ArcAngle"), Curve("Spacing")),
                ];

                // One without keys is allowed: an arc without them is the whole ring.
                IReadOnlyList<FloatCurveKey> Curve(string member) =>
                    [.. (shape.Get<PropertyBag?>(member, null)?.Get<PropertyBag?>("EditorCurveData", null)?.Get<object[]>("Keys", []) ?? []).Cast<FloatCurveKey>()];
            case Generators + "Composite":
                return Exports(generator, Values(generator, ArcBehaviorStructs.CompositeGenerator).Get<object[]>("Generators")).SelectMany(Rings);
            case Generators + "Donut":
                PropertyBag donut = Values(generator, ArcBehaviorStructs.DonutGenerator);
                double most = Provided<float>(donut, "OuterRadius", 0);
                double arc = Provided<float>(donut, "ArcAngle", 0);
                int turns = Provided(donut, "PointsPerRing", 0);
                (_, ArcPlacePoint toward) = Line(generator, donut.Get<PropertyBag>("ArcDirection"), BetweenPoints) ?? throw new InvalidDataException($"{generator.Path} lies toward other ARCs");
                return
                [
                    new ArcPlaceRing(
                        donut.Contains("Center") ? Point(generator, donut, "Center") ?? default : new ArcPlacePoint(ArcPlaceOf.Self),
                        toward, DefaultSpan, Always(Provided<float>(donut, "InnerRadius", 0)), Always(most), Always(arc), Always(most * arc * Math.PI / 180 / Math.Max(1, turns - 1))),
                ];
            default:
                throw new InvalidDataException($"{generator.Path} finds places in a way that is not known");
        }
    }

    private ArcPlaceTest? Test(ExportRef test)
    {
        switch (ScriptClass(test))
        {
            case Tests + "Distance":
                PropertyBag distance = Values(test, ArcBehaviorStructs.DistanceTest);
                return (distance.Contains("DistanceTo") ? Point(test, distance, "DistanceTo") : new ArcPlacePoint(ArcPlaceOf.Self)) is not { } to
                    ? null
                    : Limited(distance, new ArcPlaceTest(ArcPlaceMeasure.Distance, Scoring(distance)) { To = to });
            case Tests + "Dot":
                PropertyBag dot = Values(test, ArcBehaviorStructs.DotTest);
                return Line(test, dot.Get<PropertyBag?>("LineA", null), AlongRotation) is not var (from, along) || Line(test, dot.Get<PropertyBag?>("LineB", null), BetweenPoints) is not var (otherFrom, otherTo)
                    ? null
                    : Limited(dot, new ArcPlaceTest(ArcPlaceMeasure.Direction, Scoring(dot)) { Lines = new ArcPlaceLines(from, along, otherFrom, otherTo) });
            case Tests + "Trace":
                PropertyBag trace = Values(test, ArcBehaviorStructs.TraceTest);
                return Point(test, trace, "Context") is not { } context
                    ? null
                    : new ArcPlaceTest(ArcPlaceMeasure.Sight, null)
                    {
                        To = context,
                        Height = Provided<float>(trace, "ItemHeightOffset", 0),
                        AimHeight = Provided<float>(trace, "ContextHeightOffset", 0),
                    };
            default:
                return null;
        }
    }

    // Which places are none by the value of a test.
    private static ArcPlaceTest Limited(PropertyBag values, ArcPlaceTest test)
    {
        if (values.Get<byte>("TestPurpose", 2) == OnlyScores)
        {
            return test;
        }

        byte filter = values.Get<byte>("FilterType", 2);
        return test with
        {
            Least = filter != ByMaximum ? Provided<float>(values, "FloatValueMin", 0) : null,
            Most = filter != ByMinimum ? Provided<float>(values, "FloatValueMax", 0) : null,
        };
    }

    private static ArcPlaceScoring? Scoring(PropertyBag values)
    {
        if (values.Get<byte>("TestPurpose", 2) == OnlyFilters)
        {
            return null;
        }

        byte equation = values.Get<byte>("ScoringEquation", 0);
        return equation is not (0 or Inverse)
            ? throw new InvalidDataException($"A test scores by equation {equation}, which is not known")
            : new ArcPlaceScoring(equation == Inverse, Provided<float>(values, "ScoringFactor", 1), Clamp("ClampMinType", "ScoreClampMin", "FloatValueMin"), Clamp("ClampMaxType", "ScoreClampMax", "FloatValueMax"));

        double? Clamp(string kind, string own, string filter) => values.Get<byte>(kind, 0) switch
        {
            ClampToValue => Provided<float>(values, own, 0),
            ClampToFilter => Provided<float>(values, filter, 0),
            _ => null,
        };
    }

    // A direction: the way the ARC faces, or from one point to another. Null when it is about other ARCs.
    private (ArcPlacePoint From, ArcPlacePoint To)? Line(ExportRef owner, PropertyBag? line, byte usual)
    {
        (ArcPlacePoint, ArcPlacePoint) none = usual == AlongRotation ? (new ArcPlacePoint(ArcPlaceOf.Self), new ArcPlacePoint(ArcPlaceOf.Ahead)) : (new ArcPlacePoint(ArcPlaceOf.Self), new ArcPlacePoint(ArcPlaceOf.Place));
        if (line is null || line.Get("DirMode", usual) == AlongRotation)
        {
            return none;
        }

        ArcPlacePoint? from = line.Contains("LineFrom") ? Point(owner, line, "LineFrom") : none.Item1;
        ArcPlacePoint? to = line.Contains("LineTo") ? Point(owner, line, "LineTo") : none.Item2;
        return from is { } start && to is { } end ? (start, end) : null;
    }

    // What a member points at; null for other ARCs.
    private ArcPlacePoint? Point(ExportRef owner, PropertyBag values, string member)
    {
        ObjectReference reference = values.Get(member, new ObjectReference(0));
        ExportRef? found = _sources.Packages.Reference(owner.Package, reference.Value);
        string name = found?.Export.Name ?? (owner.Package.IsImportReference(reference.Value) ? _sources.Packages.ScriptPath(owner.Package.Header.Imports[-reference.Value - 1]) ?? "" : "");
        name = name[(name.LastIndexOf('.') + 1)..];
        if (s_others.Contains(name))
        {
            return null;
        }

        if (s_points.TryGetValue(name, out ArcPlaceOf known))
        {
            return new ArcPlacePoint(known);
        }

        return found is { } context && _blueprints.ScriptMembers(ArcBlueprints.ClassDefault(context)) is var own && own.Contains(LookAhead)
            ? new ArcPlacePoint(ArcPlaceOf.Target, own.Get<double>(LookAhead))
            : throw new InvalidDataException($"{owner.Path}: {member} is {name}, which is not known");
    }

    private ExportRef[] Exports(ExportRef owner, object[] references) => [.. references.Cast<ObjectReference>().Select(reference => Reference(owner, reference))];

    private ExportRef Reference(ExportRef owner, ObjectReference reference) =>
        _sources.Packages.Reference(owner.Package, reference.Value) ?? throw new InvalidDataException($"{owner.Path} points at nothing");

    private string ScriptClass(ExportRef export) => _sources.Packages.ScriptPath(export.Export.Class) ?? "";

    private static PropertyBag Values(ExportRef export, StructSchema schema) => PropertyReader.ReadPrefix(export.Package, CookedPackage.StartOf(export.Export), schema, out _);

    private static T Provided<T>(PropertyBag values, string member, T otherwise)
        where T : notnull => values.Get<PropertyBag?>(member, null) is { } provided ? provided.Get("DefaultValue", otherwise) : otherwise;

    private static FloatCurveKey[] Always(double value) => [new(0, (float)value, CurveInterpolation.Linear, 0, 0)];
}
