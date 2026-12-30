using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Cells;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Scripts;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>The gameplay tables of one map (see <see cref="MapRulesExtractor"/>).</summary>
/// <param name="GameMode">The map's game mode, game state and location tag.</param>
/// <param name="ArcSpawnNodes">The activity nodes that pick the map's ARC spawners.</param>
/// <param name="Doors">The regular doors placed in the persistent level and the cells.</param>
/// <param name="ExploitPreventionAreas">The exploit prevention areas placed in the persistent level and the cells.</param>
/// <param name="SplinePaths">The AI spline paths placed in the persistent level and the cells.</param>
/// <param name="PlayableAreas">The playable areas placed in the persistent level and the cells.</param>
/// <param name="IndoorVolumes">The boxes that tell indoors from outdoors placed in the persistent level and the cells.</param>
/// <param name="StormPoints">The places lightning storms stand over, placed in the persistent level and the cells.</param>
/// <param name="FrigatePoses">The places the Frigate can stay over, placed in the persistent level and the cells.</param>
/// <param name="HiddenBunker">The devices of the Hidden Bunker, or null on a map without one.</param>
/// <param name="PowerCircuits">The switches placed in the persistent level and the cells, with the doors they power.</param>
/// <param name="Bridges">The bridges that move placed in the persistent level and the cells, with their levers.</param>
/// <param name="Lifts">The lifts placed in the persistent level and the cells, with their buttons.</param>
/// <param name="PowerGenerators">The generators placed in the persistent level and the cells, with the doors they power.</param>
/// <param name="PowerStations">The power stations placed in the persistent level and the cells, with the doors they power.</param>
/// <param name="SignalCircuits">The signal circuits placed in the persistent level and the cells.</param>
/// <param name="Harvesters">The Harvesters placed in the persistent level and the cells.</param>
/// <param name="LandedExtractors">The places extractors can land at, placed in the persistent level and the cells.</param>
/// <param name="ProbeLandings">When and where ARC Probes land.</param>
/// <param name="BeaconPanels">The panels that hold an Emperor Beacon, or null on a map without any.</param>
/// <param name="LaunchTowerBoxes">The boxes on the launch towers, or null on a map without any.</param>
/// <param name="Husks">The wrecks of ARCs placed in the persistent level and the cells, or null on a map without any.</param>
/// <param name="SupplyDepots">The supply depots placed in the persistent level and the cells, or null on a map without any.</param>
/// <param name="BirdFlocks">The flocks of birds placed in the persistent level and the cells.</param>
/// <param name="FlashFreezes">The flash freezes, or null on a map without any.</param>
/// <param name="IceBlockers">The ice walls placed in the persistent level and the cells.</param>
/// <param name="QuestObjects">The objects whose use counts for a quest, placed in the persistent level and the cells.</param>
/// <param name="QuestAreas">The areas quests refer to, placed in the persistent level and the cells.</param>
/// <param name="QuestPhotoTargets">What photos for quests have to show, placed in the persistent level and the cells.</param>
/// <param name="DistantLandings">The distant ARC activity actors placed in the persistent level and the cells.</param>
/// <param name="Rounds">The map's round configurations.</param>
/// <param name="LightingScenarios">The scenarios of the map's lighting lookup.</param>
/// <param name="RoundLightingGroups">The round lighting groups.</param>
/// <param name="Extraction">The extraction points placed in the persistent level and the cells.</param>
/// <param name="Hatches">The raider hatches.</param>
/// <param name="MultiProbes">The MultiProbe extraction points.</param>
internal sealed record MapRulesData(
    MapGameMode GameMode,
    ImmutableArray<ArcSpawnNode> ArcSpawnNodes,
    ImmutableArray<DoorPlacement> Doors,
    ImmutableArray<ExploitPreventionAreaPlacement> ExploitPreventionAreas,
    ImmutableArray<SplinePathPlacement> SplinePaths,
    ImmutableArray<PlayableAreaPlacement> PlayableAreas,
    ImmutableArray<IndoorVolumePlacement> IndoorVolumes,
    ImmutableArray<StormPoint> StormPoints,
    ImmutableArray<FrigatePose> FrigatePoses,
    HiddenBunker? HiddenBunker,
    ImmutableArray<PowerCircuit> PowerCircuits,
    ImmutableArray<BridgeGroup> Bridges,
    MovableLiftData Lifts,
    ImmutableArray<PowerGenerator> PowerGenerators,
    ImmutableArray<PowerStation> PowerStations,
    ImmutableArray<SignalCircuit> SignalCircuits,
    ImmutableArray<Harvester> Harvesters,
    ImmutableArray<ExtractorLandings> LandedExtractors,
    ImmutableArray<ProbeLandings> ProbeLandings,
    BeaconPanels? BeaconPanels,
    LaunchTowerBoxes? LaunchTowerBoxes,
    Husks? Husks,
    SupplyDepots? SupplyDepots,
    ImmutableArray<BirdFlock> BirdFlocks,
    FlashFreezes? FlashFreezes,
    ImmutableArray<IceBlocker> IceBlockers,
    ImmutableArray<QuestObject> QuestObjects,
    ImmutableArray<QuestArea> QuestAreas,
    ImmutableArray<QuestPhotoTarget> QuestPhotoTargets,
    ImmutableArray<DistantLandingsPlacement> DistantLandings,
    ImmutableArray<RoundConfiguration> Rounds,
    ImmutableArray<LightingScenario> LightingScenarios,
    ImmutableArray<RoundLightingGroup> RoundLightingGroups,
    ExtractionData Extraction,
    HatchData Hatches,
    MultiProbeData MultiProbes);

/// <summary>
/// Extracts a map's gameplay tables: the game mode, the ARC spawn nodes, the regular doors, the exploit prevention areas, the AI spline paths,
/// the playable areas, the indoor volumes, the storm points, the Frigate's places, the Hidden Bunker's devices, the power circuits, the bridges that move, the lifts, the generators, the Harvesters, the landed extractors, the ARC Probes that land, the panels with an Emperor Beacon,
/// the boxes on the launch towers, the wrecks of ARCs, the supply depots, the flash freezes, the ice walls, the objects, areas and photo targets of quests, the distant ARC activity, the round configurations, the lighting, the extraction points, the raider hatches and the MultiProbe points.
/// </summary>
internal static class MapRulesExtractor
{
    /// <summary>The gameplay tables of map package <paramref name="mapPackage"/>.</summary>
    /// <param name="packages">The game's packages.</param>
    /// <param name="layouts">The script layouts.</param>
    /// <param name="mapPackage">The map package.</param>
    /// <param name="world">The map's persistent world objects.</param>
    /// <param name="cellPackages">The map's generated cell packages.</param>
    /// <param name="dataLayers">The map's data layers; every layer a cell names must be one of them.</param>
    /// <param name="placedLevels">The levels the map places as a whole: their doors, exploit prevention areas, indoor volumes and what quests refer to are read like those of the cells.</param>
    /// <param name="rounds">The map's round configuration packages, in table order.</param>
    /// <exception cref="InvalidDataException">An object the tables need does not decode.</exception>
    public static MapRulesData Extract(
        PackageCache packages,
        ScriptLayouts layouts,
        string mapPackage,
        MapWorldObjects world,
        IReadOnlyList<string> cellPackages,
        IReadOnlyList<DataLayer> dataLayers,
        IReadOnlyList<LevelInstance> placedLevels,
        IReadOnlyList<string> rounds)
    {
        MapRuleSources sources = new(packages, layouts);
        ComponentReader components = new(packages, placedLevels);
        SceneResolver scenes = components.Scenes;
        (MapGameMode gameMode, ExportRef lighting, ExportRef roundLighting) = MapGameModeReader.Read(sources, mapPackage, world);
        DoorReader doors = new(sources, components);
        ExploitPreventionAreaReader areas = new(sources, components);
        SplinePathReader paths = new(sources, scenes);
        PlayableAreaReader playable = new(sources);
        IndoorVolumeReader indoor = new(packages, components);
        StormPointReader storms = new(sources, scenes);
        FrigateReader frigate = new(sources, scenes);
        SkyReader skies = new(sources, dataLayers);
        HiddenBunkerReader bunker = new(sources, components);
        PowerCircuitReader circuits = new(sources, scenes);
        MovableBridgeReader bridges = new(sources, scenes);
        MovableLiftReader lifts = new(sources, scenes);
        PowerGeneratorReader generators = new(sources, scenes);
        PowerStationReader powerStations = new(sources, scenes);
        SignalCircuitReader signalCircuits = new(sources, scenes);
        HarvesterReader harvesters = new(sources, scenes);
        LandedExtractorReader extractors = new(sources, scenes);
        ProbeLandingReader probes = new(sources, scenes, mapPackage);
        BeaconPanelReader beaconPanels = new(sources, components);
        LaunchTowerBoxReader towerBoxes = new(sources, scenes);
        HuskReader husks = new(sources, scenes);
        SupplyDepotReader depots = new(sources, scenes);
        BirdFlockReader birds = new(sources, scenes);
        FlashFreezeReader freezes = new(sources, components);
        IceBlockerReader iceBlockers = new(sources, scenes);
        QuestObjectReader questObjects = new(sources, scenes);
        QuestPlaceReader questPlaces = new(sources, components);
        DistantLandingsReader landings = new(sources, scenes);
        ExtractionReader extraction = new(sources, scenes);
        HatchReader hatches = new(sources, scenes);
        MultiProbeReader multiProbes = new(sources, components);
        CookedPackage persistent = sources.Load(mapPackage);
        foreach (LevelInstance level in placedLevels)
        {
            CookedPackage package = sources.Load(level.Cell.PackageName);
            doors.ReadLevel(level.Cell, package);
            areas.ReadCell(level.Cell, package);
            indoor.ReadLevel(level.Cell, package);
            circuits.ReadLevel(level.Cell, package);
            bridges.ReadLevel(level.Cell, package);
            generators.ReadLevel(level.Cell, package);
            powerStations.ReadLevel(level.Cell, package);
            signalCircuits.ReadLevel(level.Cell, package);
            questObjects.ReadLevel(level.Cell.PackageName, package);
            questPlaces.ReadLevel(level.Cell.PackageName, package);
        }

        foreach (MapCell cell in MapCellReader.ReadCells(persistent, [mapPackage, .. cellPackages], dataLayers))
        {
            CookedPackage package = sources.Load(cell.PackageName);
            doors.ReadLevel(cell, package);
            areas.ReadCell(cell, package);
            paths.ReadLevel(package);
            playable.ReadLevel(cell.PackageName, package);
            indoor.ReadLevel(cell, package);
            storms.ReadLevel(cell, package);
            frigate.ReadLevel(cell, package);
            skies.ReadLevel(cell, package);
            bunker.ReadLevel(cell, package);
            circuits.ReadLevel(cell, package);
            bridges.ReadLevel(cell, package);
            lifts.ReadLevel(cell, package);
            generators.ReadLevel(cell, package);
            powerStations.ReadLevel(cell, package);
            signalCircuits.ReadLevel(cell, package);
            harvesters.ReadLevel(cell, package);
            extractors.ReadLevel(cell, package);
            probes.ReadLevel(cell, package);
            beaconPanels.ReadLevel(cell, package);
            towerBoxes.ReadLevel(cell, package);
            husks.ReadLevel(cell, package);
            depots.ReadLevel(cell, package);
            birds.ReadLevel(cell, package);
            freezes.ReadLevel(cell, package);
            iceBlockers.ReadLevel(cell, package);
            questObjects.ReadLevel(cell.PackageName, package);
            questPlaces.ReadLevel(cell.PackageName, package);
            landings.ReadLevel(cell.PackageName, package);
            extraction.ReadLevel(cell.PackageName, package);
            hatches.ReadLevel(cell.PackageName, package);
            multiProbes.ReadLevel(cell.PackageName, package);
        }

        ImmutableArray<ExploitPreventionAreaPlacement> placedAreas = areas.Build();
        ImmutableArray<PowerCircuit> placedCircuits = circuits.Build();
        ImmutableArray<PowerGenerator> placedGenerators = generators.Build();
        ImmutableArray<PowerStation> placedStations = powerStations.Build();
        ImmutableArray<SignalCircuit> placedSignals = signalCircuits.Build();
        IEnumerable<PoweredDoor> poweredDoors = placedCircuits.SelectMany(circuit => circuit.Doors)
            .Concat(placedGenerators.SelectMany(generator => generator.Doors))
            .Concat(placedStations.SelectMany(station => station.Doors))
            .Concat(placedSignals.SelectMany(signal => signal.Doors));
        return new MapRulesData(
            gameMode,
            new ArcSpawnNodeReader(layouts).Read(persistent, cellPackages.Select(sources.Load)),
            doors.Build(placedAreas, poweredDoors),
            placedAreas,
            paths.Build(),
            playable.Build(),
            indoor.Build(),
            storms.Build(),
            frigate.Build(),
            bunker.Build(),
            placedCircuits,
            bridges.Build(),
            lifts.Build(),
            placedGenerators,
            placedStations,
            placedSignals,
            harvesters.Build(),
            extractors.Build(),
            probes.Build(),
            beaconPanels.Build(),
            towerBoxes.Build(),
            husks.Build(),
            depots.Build(),
            birds.Build(),
            freezes.Build(),
            iceBlockers.Build(),
            questObjects.Build(),
            questPlaces.Areas(),
            questPlaces.PhotoTargets(),
            landings.Build(),
            [.. rounds.Select(round => RoundReader.Read(sources, round))],
            LightingReader.Scenarios(sources, lighting, skies.Build()),
            LightingReader.Groups(sources, roundLighting),
            extraction.Build(),
            hatches.Build(),
            multiProbes.Build());
    }
}
