using Ares.Structs.Game.World;

namespace Ares.Common.GameData;

/// <summary>The per-map gameplay tables: game mode, doors, exploit prevention areas, spline paths, playable areas, rounds, lighting, extraction and shared defaults.</summary>
public static partial class MapTables
{
    /// <summary>The map's game mode with its data layers, game state and location tag (<see cref="MapGameMode"/>), one row.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string GameMode(string mapName) => GameDataFiles.MapFile(mapName, "game-mode.json");

    /// <summary>
    /// The regular doors, windows, gates and hatches the map's persistent level and cells place (<see cref="DoorPlacement"/>),
    /// ordered by cell and actor name (ordinal).
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string Doors(string mapName) => GameDataFiles.MapFile(mapName, "doors.json");

    /// <summary>
    /// The locked rooms' exploit prevention areas the map's cells place (<see cref="ExploitPreventionAreaPlacement"/>), ordered by
    /// cell and actor name (ordinal).
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string ExploitPreventionAreas(string mapName) => GameDataFiles.MapFile(mapName, "exploit-prevention-areas.json");

    /// <summary>
    /// The AI spline paths the map's persistent level and cells place (<see cref="SplinePathPlacement"/>), ordered by name
    /// (ordinal).
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string SplinePaths(string mapName) => GameDataFiles.MapFile(mapName, "spline-paths.json");

    /// <summary>
    /// The playable areas the map's persistent level and cells place (<see cref="PlayableAreaPlacement"/>), ordered by level
    /// and actor name (ordinal).
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string PlayableAreas(string mapName) => GameDataFiles.MapFile(mapName, "playable-areas.json");

    /// <summary>
    /// The boxes that tell indoors from outdoors the map's persistent level and cells place
    /// (<see cref="IndoorVolumePlacement"/>), ordered by level and actor name (ordinal), then by location.
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string IndoorVolumes(string mapName) => GameDataFiles.MapFile(mapName, "indoor-volumes.json");

    /// <summary>
    /// The places of the map a lightning storm stands over in rounds that have lightning (<see cref="StormPoint"/>), ordered
    /// by level and actor name (ordinal); missing on a map without any.
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string StormPoints(string mapName) => GameDataFiles.MapFile(mapName, "storm-points.json");

    /// <summary>
    /// The places of the map the Frigate can stay over in rounds that bring it (<see cref="FrigatePose"/>), ordered by level
    /// and actor name (ordinal); missing on a map without any.
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string FrigatePoses(string mapName) => GameDataFiles.MapFile(mapName, "frigate-poses.json");

    /// <summary>
    /// The distant ARC activity actors the map's persistent level and cells place (<see cref="DistantLandingsPlacement"/>),
    /// ordered by cell and actor name (ordinal).
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string DistantLandings(string mapName) => GameDataFiles.MapFile(mapName, "distant-landings.json");

    /// <summary>The map's round configurations (<see cref="RoundConfiguration"/>), in <see cref="RoundConfigurationAssets"/> order.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string Rounds(string mapName) => GameDataFiles.MapFile(mapName, "rounds.json");

    /// <summary>The scenarios of the map's lighting lookup (<see cref="LightingScenario"/>), in asset order.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string LightingScenarios(string mapName) => GameDataFiles.MapFile(mapName, "lighting-scenarios.json");

    /// <summary>The round lighting groups of the map's level script (<see cref="RoundLightingGroup"/>), in asset order.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string RoundLightingGroups(string mapName) => GameDataFiles.MapFile(mapName, "round-lighting-groups.json");

    /// <summary>What the map's extraction points of each kind share (<see cref="ExtractionPointModel"/>), one row per kind the map places.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string ExtractionModels(string mapName) => GameDataFiles.MapFile(mapName, "extraction-models.json");

    /// <summary>The extraction points the map places (<see cref="ExtractionPointPlacement"/>), ordered by cell and actor name (ordinal).</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string ExtractionPoints(string mapName) => GameDataFiles.MapFile(mapName, "extraction-points.json");

    /// <summary>What the map's raider hatches share (<see cref="ExtractionHatch"/>), one row.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string ExtractionHatch(string mapName) => GameDataFiles.MapFile(mapName, "extraction-hatch.json");

    /// <summary>The map's raider hatches (<see cref="HatchPlacement"/>), ordered by actor name (ordinal).</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string Hatches(string mapName) => GameDataFiles.MapFile(mapName, "hatches.json");

    /// <summary>The devices of the map's Hidden Bunker (<see cref="Structs.Game.World.HiddenBunker"/>), one row; missing on a map without one.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string HiddenBunker(string mapName) => GameDataFiles.MapFile(mapName, "hidden-bunker.json");

    /// <summary>
    /// The map's switches and the doors they power together (<see cref="PowerCircuit"/>), ordered by the level and actor name of
    /// their relay (ordinal); no rows on a map without any.
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string PowerCircuits(string mapName) => GameDataFiles.MapFile(mapName, "power-circuits.json");

    /// <summary>
    /// The map's generators and the doors they power (<see cref="PowerGenerator"/>), ordered by level and actor name (ordinal);
    /// no rows on a map without any.
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string PowerGenerators(string mapName) => GameDataFiles.MapFile(mapName, "power-generators.json");

    /// <summary>
    /// The map's power stations and the doors they power (<see cref="PowerStation"/>), ordered by level and actor name (ordinal);
    /// missing on a map without any.
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string PowerStations(string mapName) => GameDataFiles.MapFile(mapName, "power-stations.json");

    /// <summary>
    /// The map's signal circuits (<see cref="SignalCircuit"/>), ordered by level and actor name (ordinal);
    /// missing on a map without any.
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string SignalCircuits(string mapName) => GameDataFiles.MapFile(mapName, "signal-circuits.json");

    /// <summary>The map's Harvesters (<see cref="Harvester"/>), ordered by level (ordinal); no rows on a map without any.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string Harvesters(string mapName) => GameDataFiles.MapFile(mapName, "harvesters.json");

    /// <summary>
    /// The extractors ARCs bring down to the map (<see cref="ExtractorLandings"/>), one row for each data layer with places for
    /// them, ordered by its name (ordinal); no rows on a map without any.
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string LandedExtractors(string mapName) => GameDataFiles.MapFile(mapName, "landed-extractors.json");

    /// <summary>
    /// When and where ARC Probes land on the map (<see cref="Structs.Game.World.ProbeLandings"/>), one row for each activity that
    /// brings them, ordered by its id (ordinal); missing on a map without any.
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string ProbeLandings(string mapName) => GameDataFiles.MapFile(mapName, "probe-landings.json");

    /// <summary>The map's panels that hold an Emperor Beacon (<see cref="Structs.Game.World.BeaconPanels"/>), one row; missing on a map without any.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string BeaconPanels(string mapName) => GameDataFiles.MapFile(mapName, "beacon-panels.json");

    /// <summary>The boxes on the map's launch towers (<see cref="Structs.Game.World.LaunchTowerBoxes"/>), one row; missing on a map without any.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string LaunchTowerBoxes(string mapName) => GameDataFiles.MapFile(mapName, "launch-tower-boxes.json");

    /// <summary>The wrecks of ARCs the map places (<see cref="Structs.Game.World.Husks"/>), one row; missing on a map without any.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string Husks(string mapName) => GameDataFiles.MapFile(mapName, "husks.json");

    /// <summary>The supply depots the map places (<see cref="Structs.Game.World.SupplyDepots"/>), one row; missing on a map without any.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string SupplyDepots(string mapName) => GameDataFiles.MapFile(mapName, "supply-depots.json");

    /// <summary>The map's flash freezes (<see cref="Structs.Game.World.FlashFreezes"/>), one row; missing on a map without any.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string FlashFreezes(string mapName) => GameDataFiles.MapFile(mapName, "flash-freezes.json");

    /// <summary>The ice blockers the map places (<see cref="IceBlocker"/>), ordered by cell and actor name (ordinal); missing on a map without any.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string IceBlockers(string mapName) => GameDataFiles.MapFile(mapName, "ice-blockers.json");

    /// <summary>The objects whose use counts for a quest (<see cref="QuestObject"/>), ordered by cell and actor name (ordinal); missing on a map without any.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string QuestObjects(string mapName) => GameDataFiles.MapFile(mapName, "quest-objects.json");

    /// <summary>The areas quests refer to (<see cref="QuestArea"/>), ordered by cell and actor name (ordinal); missing on a map without any.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string QuestAreas(string mapName) => GameDataFiles.MapFile(mapName, "quest-areas.json");

    /// <summary>What photos for quests have to show (<see cref="QuestPhotoTarget"/>), ordered by cell and actor name (ordinal); missing on a map without any.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string QuestPhotoTargets(string mapName) => GameDataFiles.MapFile(mapName, "quest-photo-targets.json");

    /// <summary>
    /// The map's bridges that move and their levers (<see cref="BridgeGroup"/>), ordered by the level and actor name of their
    /// first bridge (ordinal); missing on a map without any.
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string Bridges(string mapName) => GameDataFiles.MapFile(mapName, "bridges.json");

    /// <summary>The map's lifts with their buttons (<see cref="MovableLift"/>), ordered by level and actor name (ordinal); missing on a map without any.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string Lifts(string mapName) => GameDataFiles.MapFile(mapName, "lifts.json");

    /// <summary>The flocks of birds the map places (<see cref="BirdFlock"/>), ordered by level and actor name (ordinal); missing on a map without any.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string BirdFlocks(string mapName) => GameDataFiles.MapFile(mapName, "bird-flocks.json");

    /// <summary>What the map's MultiProbe extraction points share (<see cref="Structs.Game.World.MultiProbeModel"/>), one row; missing on a map without any.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string MultiProbeModel(string mapName) => GameDataFiles.MapFile(mapName, "multi-probe-model.json");

    /// <summary>The MultiProbe extraction points the map places (<see cref="MultiProbePlacement"/>), ordered by cell and actor name (ordinal); missing without any.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string MultiProbes(string mapName) => GameDataFiles.MapFile(mapName, "multi-probes.json");
}
