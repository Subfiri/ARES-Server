using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads when and where ARC Probes land on a map (<see cref="ProbeLandings"/>): the activities of its trees that come back again
/// and again and drop a probe, and the places whose tags they ask for. Read the persistent level and every cell with
/// <see cref="ReadLevel"/>, then <see cref="Build"/>.
/// </summary>
/// <param name="sources">The packages and script layouts.</param>
/// <param name="scenes">Resolves scene components.</param>
/// <param name="mapPackage">The map package.</param>
internal sealed class ProbeLandingReader(MapRuleSources sources, SceneResolver scenes, string mapPackage)
{
    private static readonly PackageObjectIndex s_activity = PackageObjectIndex.FromScriptPath(LandedProbeClasses.ActivityClass);
    private static readonly PackageObjectIndex s_spot = PackageObjectIndex.FromScriptPath(LandedProbeClasses.SpotClass);

    private readonly ActivityTreeReader _trees = new(sources.Layouts, mapPackage);
    private readonly List<(Activity Activity, PropertyBag Settings, ExportRef Asset)> _activities = [];
    private readonly List<(ProbeSpot Spot, IReadOnlyList<string> Tags)> _spots = [];

    /// <summary>Reads the places and activities in <paramref name="package"/>, the level of <paramref name="cell"/>.</summary>
    /// <exception cref="InvalidDataException">One of them does not decode as expected.</exception>
    public void ReadLevel(MapCell cell, CookedPackage package)
    {
        foreach (ZenExport actor in PlacedActors.Actors(package).Where(actor => actor.Class == s_spot))
        {
            ExportRef placed = new(package, actor);
            ZenExport root = package.Child(actor.Index, LandedProbeClasses.SpotRoot) ?? throw new InvalidDataException($"{placed.Path} has no {LandedProbeClasses.SpotRoot}");
            _spots.Add((new ProbeSpot(cell.PackageName, MapCells.DataLayer(cell), actor.Name, PlacedRoot.Read(scenes, new ExportRef(package, root), tilted: true).Location),
                sources.Members(placed, LandedProbeClasses.SpotTags).Get<IReadOnlyList<string>>(LandedProbeClasses.SpotTags, [])));
        }

        foreach (Activity activity in _trees.Activities(package).Where(activity => activity.Container.Class == s_activity))
        {
            PropertyBag settings = sources.Members(new ExportRef(package, activity.Container), LandedProbeClasses.ActivityAsset, LandedProbeClasses.ActivityPlaces,
                LandedProbeClasses.OwnPeriod, LandedProbeClasses.OwnMinSeconds, LandedProbeClasses.OwnMaxSeconds);
            SoftObjectPath asset = settings.Get(LandedProbeClasses.ActivityAsset, SoftObjectPath.Null);
            _activities.Add((activity, settings, sources.Export(asset.PackageName, $".{asset.AssetName}")));
        }
    }

    /// <summary>The landings, ordered by <see cref="ProbeLandings.Id"/> (ordinal); none on a map without any.</summary>
    /// <exception cref="InvalidDataException">An activity drops something else than a probe, or is not as the raid expects.</exception>
    public ImmutableArray<ProbeLandings> Build() => [.. _activities.Select(entry => Landings(entry.Activity, entry.Settings, entry.Asset)).OrderBy(landings => landings.Id, StringComparer.Ordinal)];

    private ProbeLandings Landings(Activity activity, PropertyBag settings, ExportRef asset)
    {
        PropertyBag drop = sources.Members(asset, LandedProbeClasses.MinSeconds, LandedProbeClasses.MaxSeconds, LandedProbeClasses.ApproachSeconds);
        string probe = sources.Asset(asset, LandedProbeClasses.DroppedClass).Path;
        if (!LandedProbeClasses.Blueprints.Any(blueprint => probe.StartsWith(blueprint + ".", StringComparison.Ordinal))
            || sources.Asset(asset, LandedProbeClasses.DroppedBy).Path != LandedProbeClasses.Descent.Class)
        {
            throw new InvalidDataException($"{activity.Id} drops something else than a probe ({probe})");
        }

        if (activity.Selections().Length > 0)
        {
            throw new InvalidDataException($"{activity.Id}: a node above it activates only some of its subnodes");
        }

        bool own = settings.Get(LandedProbeClasses.OwnPeriod, false);
        double min = own ? settings.Get<double>(LandedProbeClasses.OwnMinSeconds) : drop.Get<double>(LandedProbeClasses.MinSeconds);
        double max = own ? settings.Get<double>(LandedProbeClasses.OwnMaxSeconds) : drop.Get<double>(LandedProbeClasses.MaxSeconds);
        GameplayTagQuery places = GameplayTagQuery.Of(settings.Get<PropertyBag>(LandedProbeClasses.ActivityPlaces));
        ImmutableArray<ProbeSpot> spots =
        [
            .. _spots.Where(spot => places.Matches(spot.Tags)).Select(spot => spot.Spot).OrderBy(spot => spot.Cell, StringComparer.Ordinal).ThenBy(spot => spot.Actor, StringComparer.Ordinal),
        ];
        return min > 0 && min <= max && !spots.IsEmpty
            ? new ProbeLandings(activity.Id, [.. activity.Rounds()], activity.Path.Select(entry => entry.Node.ActivationEvent).OfType<string>().LastOrDefault(), probe, min, max,
                drop.Get(LandedProbeClasses.ApproachSeconds, LandedProbeClasses.DefaultApproachSeconds), spots)
            : throw new InvalidDataException($"{activity.Id} drops a probe every {min} to {max} s at {spots.Length} places");
    }
}
