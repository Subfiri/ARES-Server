using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Loot;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Scripts;
using Ares.Structs.Game.World;
using B = Ares.Structs.Game.Loot.LootContainerBlueprintMembers;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads the places of a map extractors can land at, by the data layer they are in, and how an extractor works
/// (<see cref="ExtractorLandings"/>). Read the persistent level and every cell with <see cref="ReadLevel"/>, then
/// <see cref="Build"/>.
/// </summary>
/// <param name="sources">The packages and script layouts.</param>
/// <param name="scenes">Resolves scene components.</param>
internal sealed class LandedExtractorReader(MapRuleSources sources, SceneResolver scenes)
{
    private readonly List<(string DataLayer, Schedule Schedule, ExtractorSpot Spot)> _spots = [];

    /// <summary>Reads the places in <paramref name="package"/>, the level of <paramref name="cell"/>.</summary>
    /// <exception cref="InvalidDataException">A place does not decode as expected, is in no data layer, or is for something else than an extractor.</exception>
    public void ReadLevel(MapCell cell, CookedPackage package)
    {
        foreach (ZenExport actor in PlacedActors.Actors(package).Where(actor => IsSpot(package, actor.Class)))
        {
            ExportRef placed = new(package, actor);
            string layer = MapCells.DataLayer(cell) ?? throw new InvalidDataException($"{placed.Path} is in no data layer");
            PropertyBag spawned = sources.Members(sources.Asset(placed, ExtractorClasses.SpawnedAsset), ExtractorClasses.SpawnedExtractor, ExtractorClasses.SpawnedDescent);
            if (spawned.Get<SoftObjectPath>(ExtractorClasses.SpawnedExtractor).Path != ExtractorClasses.Extractor.Class
                || spawned.Get<SoftObjectPath>(ExtractorClasses.SpawnedDescent).Path != ExtractorClasses.Descent.Class)
            {
                throw new InvalidDataException($"{placed.Path} brings something else than the extractor");
            }

            PropertyBag waits = sources.Members(placed, ExtractorClasses.FirstWait, ExtractorClasses.PreSpawnDelay, ExtractorClasses.WaitBetween);
            Schedule schedule = new(waits.Get<double>(ExtractorClasses.FirstWait), waits.Get<double>(ExtractorClasses.PreSpawnDelay), waits.Get<double>(ExtractorClasses.WaitBetween));
            ZenExport root = package.Child(actor.Index, ExtractorClasses.SpotRoot) ?? throw new InvalidDataException($"{placed.Path} has no {ExtractorClasses.SpotRoot}");
            _spots.Add((layer, schedule, new ExtractorSpot(cell.PackageName, actor.Name, PlacedRoot.Read(scenes, new ExportRef(package, root), tilted: true).Location)));
        }
    }

    /// <summary>The landings of each data layer, ordered by its name (ordinal); none on a map without places.</summary>
    /// <exception cref="InvalidDataException">The places of a data layer have different times, or the extractor does not decode as expected.</exception>
    public ImmutableArray<ExtractorLandings> Build()
    {
        if (_spots.Count == 0)
        {
            return [];
        }

        ExtractorDesign design = Design();
        return
        [
            .. _spots.GroupBy(spot => spot.DataLayer, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal).Select(group =>
            {
                Schedule[] schedules = [.. group.Select(spot => spot.Schedule).Distinct()];
                return schedules is [var schedule]
                    ? new ExtractorLandings(group.Key, schedule.FirstSeconds, schedule.ApproachSeconds, schedule.IntervalSeconds, design,
                        [.. group.Select(spot => spot.Spot).OrderBy(spot => spot.Cell, StringComparer.Ordinal).ThenBy(spot => spot.Actor, StringComparer.Ordinal)])
                    : throw new InvalidDataException($"The extractors of {group.Key} have {schedules.Length} schedules");
            }),
        ];
    }

    private ExtractorDesign Design()
    {
        ExportRef extractor = Default(ExtractorClasses.Extractor);
        PropertyBag values = sources.Members(extractor, ExtractorClasses.OpenDuration, ExtractorClasses.ClosedDuration, ExtractorClasses.Openings, ExtractorClasses.StartsOpen,
            ExtractorClasses.LaunchFractions);
        ImmutableArray<string> interactions = Interactions(Component($".{extractor.Export.Name}:{ExtractorClasses.QuestComponent}"));
        return new ExtractorDesign(LaunchMotionReader.Seconds(sources, ExtractorClasses.Descent, ExtractorClasses.Landing), values.Get(ExtractorClasses.StartsOpen, ExtractorClasses.DefaultStartsOpen), values.Get<double>(ExtractorClasses.OpenDuration),
            values.Get(ExtractorClasses.ClosedDuration, ExtractorClasses.DefaultClosedSeconds), values.Get<int>(ExtractorClasses.Openings),
            [.. values.Get<object[]>(ExtractorClasses.LaunchFractions).Cast<double>()], [.. ExtractorClasses.Hatches.Select(hatch => Hatch(hatch, interactions))],
            EnemyTables(Component($".{extractor.Export.Name}:{ExtractorClasses.WaveComponent}")));
    }

    private ExtractorHatch Hatch(ExtractorHatchParts parts, ImmutableArray<string> interactions)
    {
        ExportRef interaction = Component(parts.InteractionTemplate);
        PropertyBag search = sources.Members(interaction, B.HoldDuration, ExtractorClasses.PersistHoldProgress, B.EquipRaiderTool, B.AlignmentTime, ScriptTypeSchemas.RelativeLocation);
        PropertyBag container = sources.Members(Component(parts.ContainerTemplate), ItemContainerComponentMembers.LootType, ItemContainerComponentMembers.ItemLimit);
        return new ExtractorHatch(parts.Interaction, parts.Container, search.Get<Vector3D>(ScriptTypeSchemas.RelativeLocation),
            search.Contains(B.AlignmentTime) ? LootNumbers.Single(search.Get<float>(B.AlignmentTime)) : InteractionMovementParameters.DefaultAlignmentSeconds,
            LootNumbers.Single(search.Get<float>(B.HoldDuration)), search.Get(ExtractorClasses.PersistHoldProgress, false),
            search.Get(B.EquipRaiderTool, LootInteractionDefaults.EquipsRaiderTool), Asset(sources.Nearest(interaction, B.AnimationContainer), B.AnimationContainer),
            MapRuleSources.Tag(container.Get<PropertyBag>(ItemContainerComponentMembers.LootType)),
            container.Get(ItemContainerComponentMembers.ItemLimit, LootInteractionDefaults.SlotCount), interactions);
    }

    private string? Asset((PropertyBag Values, CookedPackage Package)? stored, string name) =>
        stored is { } nearest ? sources.Packages.Reference(nearest.Package, nearest.Values.Get<ObjectReference>(name).Value)?.Path : null;

    // Asset names of the interactions a search counts as.
    private ImmutableArray<string> Interactions(ExportRef component)
    {
        (PropertyBag values, CookedPackage package) = sources.Nearest(component, B.Quests) ?? throw new InvalidDataException($"{component.Path} has no {B.Quests}");
        return
        [
            .. values.Get<object[]>(B.Quests)
                .Select(quest => ItemSources.ImportedPackage(package, (ObjectReference)quest))
                .Select(path => path[(path.LastIndexOf('/') + 1)..]),
        ];
    }

    // The enemy group table of each class that spawns a wave.
    private ImmutableArray<string> EnemyTables(ExportRef component)
    {
        (PropertyBag values, CookedPackage package) = sources.Nearest(component, ExtractorClasses.Waves) ?? throw new InvalidDataException($"{component.Path} has no {ExtractorClasses.Waves}");
        return
        [
            .. values.Get<object[]>(ExtractorClasses.Waves).Cast<ObjectReference>()
                .Select(wave => sources.Packages.Reference(package, wave.Value) ?? throw new InvalidDataException($"{component.Path} names a wave of no Blueprint"))
                .Select(type => BunkerEnemyTable.Of(sources, type)),
        ];
    }

    private ExportRef Component(string template) => sources.Export(PackageOf(ExtractorClasses.Extractor.Archetype), template);

    private ExportRef Default(ArchetypeClass type) => sources.Export(PackageOf(type.Archetype), type.Archetype[type.Archetype.LastIndexOf('.')..]);

    private static string PackageOf(string path) => path[..path.LastIndexOf('.')];

    private static bool IsSpot(CookedPackage package, PackageObjectIndex index) =>
        index.Kind == PackageObjectKind.PackageImport
        && index.ImportedPackageIndex < package.Header.ImportedPackageNames.Count
        && package.Header.ImportedPackageNames[index.ImportedPackageIndex] == ExtractorClasses.SpotPackage;

    private sealed record Schedule(double FirstSeconds, double ApproachSeconds, double IntervalSeconds);
}
