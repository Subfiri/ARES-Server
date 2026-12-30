using System.Globalization;
using Ares.GameDataExtract.Animations;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads round configuration assets (<see cref="RoundConfiguration"/>): the values set on each asset itself, with its
/// native persistence identifier and asset id.
/// </summary>
internal static class RoundReader
{
    // The extraction point behavior and the choice of the points in service that are supported.
    private const long PointsShutDownInTurn = 0;
    private const long EveryPoint = 0;
    private const long NumberOfPoints = 1;

    // The mode of a raid of the players against the ARCs only. A modifier of the mode that stores none sets this one.
    private const long PvE = 1;

    private static readonly string[] s_members =
    [
        RoundConfigurationMembers.ConfigurationName,
        RoundConfigurationMembers.ContentFilterQuery,
        RoundConfigurationMembers.ContentFilterQueryPvE,
        RoundConfigurationMembers.FilterPlayerStarts,
        RoundConfigurationMembers.DataLayers,
        RoundConfigurationMembers.DataLayersToDeactivate,
        RoundConfigurationMembers.Tags,
        RoundConfigurationMembers.SessionTimeConfig,
        RoundConfigurationMembers.ExtractionPointShutdownSettings,
        RoundConfigurationMembers.ExtractionPointBehaviorSettings,
        RoundConfigurationMembers.CustomLightingScenarioGroup,
        RoundConfigurationMembers.MaxAiSpawnBudgetMultiplier,
        RoundConfigurationMembers.DisallowLateJoinsAfter,
        RoundConfigurationMembers.ActorsToSpawn,
        RoundConfigurationMembers.GrantComponentsToPlayers,
        RoundConfigurationMembers.SessionModifiers,
        RoundConfigurationMembers.Identifier,
        RoundConfigurationMembers.AssetId,
    ];

    /// <summary>The round configuration in package <paramref name="package"/>.</summary>
    /// <exception cref="InvalidDataException">The asset is missing or a value does not decode.</exception>
    public static RoundConfiguration Read(MapRuleSources sources, string package)
    {
        ExportRef asset = sources.Export(package, "." + package[(package.LastIndexOf('/') + 1)..]);
        PropertyBag bag = sources.Members(asset, s_members);

        // The id is a signed hash of the asset; 0 is none.
        long assetId = bag.Get<long>(RoundConfigurationMembers.AssetId);
        if (assetId == 0)
        {
            throw new InvalidDataException($"{asset.Path}: no asset id");
        }

        PropertyBag? session = bag.Get<PropertyBag?>(RoundConfigurationMembers.SessionTimeConfig, null);
        PropertyBag? shutdown = bag.Get<PropertyBag?>(RoundConfigurationMembers.ExtractionPointShutdownSettings, null);
        ObjectReference sound = shutdown?.Get(RoundConfigurationMembers.ShutdownAnnouncementAudio, default(ObjectReference)) ?? default;
        RoundDataLayer[] excluded = Layers(sources, asset, bag, RoundConfigurationMembers.DataLayersToDeactivate);
        (ExportRef Class, RoundActor Actor)[] actors = [.. bag.Get(RoundConfigurationMembers.ActorsToSpawn, Array.Empty<object>()).Cast<ObjectReference>()
            .Select(actor => Actor(sources, asset, actor))];
        ObjectReference[] components = [.. bag.Get(RoundConfigurationMembers.GrantComponentsToPlayers, Array.Empty<object>()).Cast<ObjectReference>()];
        return new RoundConfiguration(
            bag.Get<string>(RoundConfigurationMembers.ConfigurationName),
            package,
            MapRuleSources.Tag(bag.Get<PropertyBag>(RoundConfigurationMembers.Identifier)),
            assetId,
            bag.Get(RoundConfigurationMembers.FilterPlayerStarts, false),
            Query(bag.Get<PropertyBag>(RoundConfigurationMembers.ContentFilterQuery)),
            Query(bag.Get<PropertyBag>(RoundConfigurationMembers.ContentFilterQueryPvE)),
            Layers(sources, asset, bag, RoundConfigurationMembers.DataLayers),
            bag.Get(RoundConfigurationMembers.Tags, Array.Empty<string>()),
            session?.Get(RoundConfigurationMembers.MaxSessionLength, RoundSessionDefaults.MaxSessionLength) ?? RoundSessionDefaults.MaxSessionLength,
            session?.Get(RoundConfigurationMembers.GracePeriod, RoundSessionDefaults.GracePeriod) ?? RoundSessionDefaults.GracePeriod,
            shutdown?.Get(RoundConfigurationMembers.FirstExtractionPointShutdownTime, RoundSessionDefaults.FirstExtractionShutdown) ?? RoundSessionDefaults.FirstExtractionShutdown,
            sound.IsNull ? null : (sources.Packages.Reference(asset.Package, sound.Value) ?? throw new InvalidDataException($"{asset.Path}: unknown shutdown warning sound")).Path,
            bag.Get<PropertyBag?>(RoundConfigurationMembers.CustomLightingScenarioGroup, null) is { } lighting ? MapRuleSources.Tag(lighting) : null,
            ActiveExtractionPoints(asset, bag.Get<PropertyBag?>(RoundConfigurationMembers.ExtractionPointBehaviorSettings, null)),
            bag.Get(RoundConfigurationMembers.MaxAiSpawnBudgetMultiplier, RoundSessionDefaults.ArcBudgetFactor),
            bag.Get(RoundConfigurationMembers.DisallowLateJoinsAfter, RoundSessionDefaults.LateJoinSeconds),
            excluded.Length == 0 ? null : excluded,
            actors.Length == 0 ? null : [.. actors.Select(actor => actor.Actor)],
            components.Length == 0 ? null : [.. components.Select(component => sources.ClassPath(asset.Package, component))],
            Defaults(sources, asset, actors, ColdExposureMembers.ActorClass) is { } cold ? ColdExposureReader.Read(sources, cold) : null,
            Wind(sources, Defaults(sources, asset, actors, WindExposureMembers.ActorClass)),
            Frigate: FrigateReader.Arrival(sources, Defaults(sources, asset, actors, FrigateMembers.ActorClass)),
            PvE: bag.Get(RoundConfigurationMembers.SessionModifiers, Array.Empty<object>()).Cast<PropertyBag>().Any(entry => SetsPvE(sources, asset, entry)));
    }

    // Whether a session modifier of a round makes the raid one of the players against the ARCs only.
    private static bool SetsPvE(MapRuleSources sources, ExportRef asset, PropertyBag entry)
    {
        ExportRef modifier = sources.Packages.Reference(asset.Package, entry.Get(RoundConfigurationMembers.ModifierAsset, default(ObjectReference)).Value)
            ?? throw new InvalidDataException($"{asset.Path}: a session modifier names no asset");
        ObjectReference reference = sources.Members(modifier, RoundConfigurationMembers.ModifierType).Get(RoundConfigurationMembers.ModifierType, default(ObjectReference));
        ExportRef type = sources.Packages.Reference(modifier.Package, reference.Value) ?? throw new InvalidDataException($"{modifier.Path}: no modifier type");
        if (sources.ScriptClassOf(type.Package, type.Export.Class, type.Path).Path != RoundConfigurationMembers.VsModeModifierClass)
        {
            return false;
        }

        PropertyBag mode = sources.Own(type, [RoundConfigurationMembers.VsMode]);
        return !mode.Contains(RoundConfigurationMembers.VsMode) || Number(mode, RoundConfigurationMembers.VsMode) == PvE;
    }

    // The Blueprint class of an actor the round adds to the raid.
    private static (ExportRef Class, RoundActor Actor) Actor(MapRuleSources sources, ExportRef asset, ObjectReference reference)
    {
        ExportRef blueprint = sources.Packages.Reference(asset.Package, reference.Value) ?? throw new InvalidDataException($"{asset.Path}: an actor to spawn is no Blueprint class");
        return (blueprint, new RoundActor(blueprint.Path, sources.ScriptClassOf(blueprint.Package, blueprint.Export.Super, blueprint.Path).Path));
    }

    // The class default of the actor of a round that derives from a script class, null without one.
    private static ExportRef? Defaults(MapRuleSources sources, ExportRef asset, (ExportRef Class, RoundActor Actor)[] actors, string scriptClass)
    {
        ExportRef[] found = [.. actors.Where(actor => actor.Actor.ScriptClass == scriptClass).Select(actor => actor.Class)];
        return found.Length switch
        {
            0 => null,
            1 => sources.Export(found[0].Package.Name, $".Default__{found[0].Export.Name}"),
            _ => throw new InvalidDataException($"{asset.Path}: more than one actor of {scriptClass}"),
        };
    }

    // The wind of the actor that brings a storm, null without one.
    private static WindExposure? Wind(MapRuleSources sources, ExportRef? storm)
    {
        if (storm is not { } actor)
        {
            return null;
        }

        ExportRef curve = sources.Asset(actor, WindExposureMembers.Intensity);
        IReadOnlyList<FloatCurveKey> intensity = CurveKeyReader.ReadUnweighted(curve.Package, curve.Export);
        PropertyBag bag = sources.Members(actor, WindExposureMembers.DrainsShields, WindExposureMembers.ShieldDrainPeriod, WindExposureMembers.ShieldDrainMagnitude,
            WindExposureMembers.IntensitySpeed, WindExposureMembers.IntensityOffset);
        (double speed, double offset) = (bag.Get(WindExposureMembers.IntensitySpeed, 1.0), bag.Get(WindExposureMembers.IntensityOffset, 0.0));
        if ((speed, offset) != (1.0, 0.0))
        {
            throw new InvalidDataException($"{actor.Path}: the wind's intensity runs {speed} times as fast and {offset} s ahead; the raid only knows it as it is");
        }

        WindExposure defaults = new(intensity);
        double period = bag.Get(WindExposureMembers.ShieldDrainPeriod, defaults.ShieldDrainSeconds);
        return defaults.Length > 0 && period > 0
            ? defaults with
            {
                ShieldDrain = bag.Get(WindExposureMembers.DrainsShields, true) ? bag.Get(WindExposureMembers.ShieldDrainMagnitude, defaults.ShieldDrain) : 0,
                ShieldDrainSeconds = period,
            }
            : throw new InvalidDataException($"{actor.Path}: the wind's intensity lasts {defaults.Length} s and its shield drain comes every {period} s");
    }

    // The number of extraction points a round leaves in service, null for all. A round whose points start up during the raid
    // or shut down together, or that names a share of them, is not supported; none does in this build.
    private static int? ActiveExtractionPoints(ExportRef asset, PropertyBag? behavior)
    {
        PropertyBag? shutdown = behavior?.Get<PropertyBag?>(RoundConfigurationMembers.GradualShutdownSettings, null);
        long schema = Number(behavior, RoundConfigurationMembers.SchemaType);
        long method = Number(shutdown, RoundConfigurationMembers.ActivePointsSelectionMethod);
        return (schema, method) switch
        {
            (PointsShutDownInTurn, EveryPoint) => null,
            (PointsShutDownInTurn, NumberOfPoints) => Math.Max((int)Number(shutdown, RoundConfigurationMembers.NumActiveExtractionPoints), 1),
            _ => throw new InvalidDataException($"{asset.Path}: unsupported extraction point behavior ({schema}, {method})"),
        };
    }

    private static long Number(PropertyBag? bag, string member) =>
        bag is not null && bag.Contains(member) ? Convert.ToInt64(bag.Get<object>(member), CultureInfo.InvariantCulture) : 0;

    private static RoundDataLayer[] Layers(MapRuleSources sources, ExportRef asset, PropertyBag bag, string member) =>
    [
        .. bag.Get(member, Array.Empty<object>()).Cast<ObjectReference>().Select(reference =>
        {
            (string layer, ulong hash) = sources.PublicExport(asset.Package, reference);
            return new RoundDataLayer(layer, hash);
        }),
    ];

    private static GameplayTagQuery Query(PropertyBag query)
    {
        string[] dictionary = [.. query.Get(RoundConfigurationMembers.TagDictionary, Array.Empty<object>()).Cast<PropertyBag>().Select(MapRuleSources.Tag)];
        byte[] tokens = [.. query.Get(RoundConfigurationMembers.QueryTokenStream, Array.Empty<object>()).Cast<byte>()];
        return new GameplayTagQuery(dictionary, tokens);
    }
}
