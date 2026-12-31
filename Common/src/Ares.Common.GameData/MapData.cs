using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.Structs.Core;
using Ares.Structs.Game.World;

namespace Ares.Common.GameData;

/// <summary>
/// One map's data, named like its tables (<see cref="MapTables"/>).
/// </summary>
public sealed class MapData
{
    private readonly MapContent _content;

    internal MapData(MapContent content)
    {
        _content = content;
        World = content.World;
        string levelScriptClass = World.LevelScriptClass;
        int dot = levelScriptClass.IndexOf('.', StringComparison.Ordinal);
        MapPackage = dot > 0 ? levelScriptClass[..dot]
            : throw Malformed($"its level script class '{levelScriptClass}' is not an object path");
        GameMode = content.GameMode;
        StreamingCells = content.StreamingCells;
        LevelCopies = content.LevelCopies;
        PlacedLevels = GameDataIndex.Unique(content.PlacedLevels.Select(level => (level.Package, level)), $"placed level of {WorldName}");
        CellLevels = content.CellLevels;
        DataLayers = content.DataLayers;
        LootSocketMeshes = content.LootSocketMeshes;
        LootSockets = content.LootSockets;
        if (LootSockets.FirstOrDefault(socket => (uint)socket.Mesh >= (uint)LootSocketMeshes.Length) is { } socketWithoutMesh)
        {
            throw Malformed($"loot socket {socketWithoutMesh.Actor}.{socketWithoutMesh.Socket} names mesh {socketWithoutMesh.Mesh} of {LootSocketMeshes.Length}");
        }

        LooseItemSockets = content.LooseItemSockets;
        PlacedLoot = content.PlacedLoot;
        PlayerStarts = content.PlayerStarts;
        Ladders = content.Ladders;
        LadderLogic = content.LadderLogic;
        if (Ladders.Length > 0 && LadderLogic is null)
        {
            throw Malformed("it places ladders but has no ladder logic class");
        }

        ZiplineLines = content.ZiplineLines;
        ZiplineLaunchers = content.ZiplineLaunchers;
        PointsOfInterest = content.PointsOfInterest;
        LootLimiters = content.LootLimiters;
        DynamicLootSpawners = content.DynamicLootSpawners;
        DynamicLootGroups = Resolved(content.DynamicLootGroups, DynamicLootSpawners);
        CarryableSpawners = content.CarryableSpawners;
        CarryableGroups = Resolved(content.CarryableGroups, CarryableSpawners);
        CrashedArcSpawners = content.CrashedArcSpawners;
        CrashedArcGroups = Resolved(content.CrashedArcGroups, CrashedArcSpawners);
        HashSet<string> areas = [.. PointsOfInterest.Select(area => area.Actor)];
        if (content.DynamicLootValues.FirstOrDefault(group => group.Areas.Any(area => !areas.Contains(area.Actor))) is { } groupWithoutArea)
        {
            throw Malformed($"dynamic loot value group {groupWithoutArea.Id} names an area that is no point of interest");
        }

        DynamicLootValues = content.DynamicLootValues;
        ArcSpawnNodes = ArcSpawnTables.Problem(content.ArcSpawnNodes) is { } spawnProblem ? throw Malformed(spawnProblem) : content.ArcSpawnNodes;
        Doors = content.Doors;
        ExploitPreventionAreas = content.ExploitPreventionAreas;
        SplinePaths = content.SplinePaths;
        PlayableAreas = content.PlayableAreas;
        IndoorVolumes = content.IndoorVolumes;
        StormPoints = content.StormPoints;
        FrigatePoses = content.FrigatePoses;
        HiddenBunker = content.HiddenBunker;
        Onboarding = content.Onboarding;
        PowerCircuits = content.PowerCircuits;
        PowerGenerators = content.PowerGenerators;
        PowerStations = content.PowerStations;
        SignalCircuits = content.SignalCircuits;
        Harvesters = content.Harvesters;
        LandedExtractors = content.LandedExtractors;
        ProbeLandings = content.ProbeLandings;
        BeaconPanels = content.BeaconPanels;
        LaunchTowerBoxes = content.LaunchTowerBoxes;
        Husks = content.Husks;
        SupplyDepots = content.SupplyDepots;
        FlashFreezes = content.FlashFreezes;
        IceBlockers = content.IceBlockers;
        QuestUses = content.QuestObjects;
        QuestObjects =
        [
            .. from item in QuestUses
               let limited = item.Interactions.Where(interaction => interaction.Limited).ToImmutableArray()
               where !limited.IsEmpty
               select item with { Interactions = limited },
        ];
        QuestAreas = MapQuestAreas.Of(content.QuestAreas, PointsOfInterest)
            ?? throw Malformed("a quest area without a shape is no point of interest");
        QuestPhotoTargets = content.QuestPhotoTargets;
        Bridges = content.Bridges;
        Lifts = content.Lifts;
        BirdFlocks = content.BirdFlocks;
        DistantLandings = content.DistantLandings;
        Rounds = content.Rounds;
        LightingScenarios = content.LightingScenarios;
        RaidLightings = [.. LightingScenarios.Where(row => row.Weight > 0)];
        // Gameplay tags ignore case, and maps do spell a group differently from the round configuration that names it.
        RoundLightingGroups = GameDataIndex.Unique(content.RoundLightingGroups.Select(group => (group.Tag, group.Choices)), $"round lighting group of {WorldName}",
            StringComparer.OrdinalIgnoreCase);
        SelectableLightings = [.. LightingScenarios.Where(row => row.Weight > 0 || !RoundLightingGroups.Values.Any(group => group.Any(choice => choice.Tag == row.Tag)))];
        ExtractionModels = GameDataIndex.Unique(content.ExtractionModels.Select(model => (model.Kind, model)), $"kind of extraction point of {WorldName}");
        ExtractionPoints = content.ExtractionPoints;
        if (ExtractionPoints.Where(point => !ExtractionModels.ContainsKey(point.Kind)).Select(point => point.Actor).FirstOrDefault() is { } unknown)
        {
            throw Malformed($"no extraction model describes the kind of extraction point {unknown}");
        }

        ExtractionHatch = content.ExtractionHatch;
        Hatches = content.Hatches;
        MultiProbeModel = content.MultiProbeModel;
        MultiProbes = content.MultiProbes;
        if (MultiProbes.FirstOrDefault(point => MultiProbeModel is null || point.LandingSpots.IsDefaultOrEmpty) is { } stranded)
        {
            throw Malformed($"MultiProbe point {stranded.Actor} has no model or no landing spot");
        }

        if (content.AirNavigation is { } air && air.MapName != WorldName)
        {
            throw Malformed($"its air navigation is for map {air.MapName}");
        }

        if (content.GroundNavigation is { } ground && ground.MapName != WorldName)
        {
            throw Malformed($"its ground navigation is for map {ground.MapName}");
        }

        if (content.VisibilityBlockers is { } blockers && blockers.MapName != WorldName)
        {
            throw Malformed($"its visibility blockers are for map {blockers.MapName}");
        }

        AirNavigation = content.AirNavigation ?? new MapAirNavigation(GameBuild.GameDataBuildId, WorldName, []);
        GroundNavigation = content.GroundNavigation ?? new MapGroundNavigation(GameBuild.GameDataBuildId, WorldName, []);
        VisibilityBlockers = content.VisibilityBlockers ?? new MapVisibilityBlockers(GameBuild.GameDataBuildId, WorldName, [], [], []);
    }

    /// <summary>The map with some of its tables changed, for raids that use only part of what the map has.</summary>
    /// <param name="change">Gives the changed content.</param>
    /// <returns>The changed map; this one stays as it is.</returns>
    public MapData With(Func<MapContent, MapContent> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        return new MapData(change(_content));
    }

    /// <summary>The map's world name, for example <c>TheDam_02_P</c>.</summary>
    public string WorldName => World.WorldName;

    /// <summary>
    /// The map's package, the package of its level script class, for example
    /// <c>/Game/Pioneer/Maps/TheDam_02/TheDam_02_P</c>.
    /// </summary>
    public string MapPackage { get; }

    /// <summary>
    /// The map's persistent world objects.
    /// </summary>
    public MapWorldObjects World { get; }

    /// <summary>The map's game mode, game state and location tag.</summary>
    public MapGameMode GameMode { get; }

    /// <summary>The generated World Partition cell packages, in ordinal order.</summary>
    public ImmutableArray<string> StreamingCells { get; }

    /// <summary>
    /// The copies of levels the map gets for its player, in the order the client loads them; empty on a map with streaming
    /// cells. What the other tables list from such a level is where this copy puts it.
    /// </summary>
    public ImmutableArray<LevelCopy> LevelCopies { get; }

    /// <summary>The levels the map places as a whole, by package: each client has one under a package name of its own. Empty on most maps.</summary>
    public IReadOnlyDictionary<string, PlacedLevel> PlacedLevels { get; }

    /// <summary>The levels the map's cells place as a whole, which clients have only in a raid that turns their data layer on: the Frigate's.</summary>
    public ImmutableArray<PlacedLevel> CellLevels { get; }

    /// <summary>The runtime data layers: the parts of the map a raid turns on, by its lighting and its round.</summary>
    public ImmutableArray<DataLayer> DataLayers { get; }

    /// <summary>The static meshes that carry loot sockets; <see cref="LootSocket.Mesh"/> indexes them.</summary>
    public ImmutableArray<LootSocketMesh> LootSocketMeshes { get; }

    /// <summary>The loot container sockets.</summary>
    public ImmutableArray<LootSocket> LootSockets { get; }

    /// <summary>The loose item sockets.</summary>
    public ImmutableArray<LooseItemSocket> LooseItemSockets { get; }

    /// <summary>The loot container actors the map places itself.</summary>
    public ImmutableArray<PlacedLootContainer> PlacedLoot { get; }

    /// <summary>The authored player starts of the persistent level and the cells.</summary>
    public ImmutableArray<PlayerStart> PlayerStarts { get; }

    /// <summary>The climbable ladders.</summary>
    public ImmutableArray<LadderPlacement> Ladders { get; }

    /// <summary>The class spawned to make a ladder climbable that names none of its own, null without ladders.</summary>
    public ArchetypeClass? LadderLogic { get; }

    /// <summary>The rideable ziplines.</summary>
    public ImmutableArray<ZiplinePlacement> ZiplineLines { get; }

    /// <summary>The zipline launchers.</summary>
    public ImmutableArray<ActivatableZiplinePlacement> ZiplineLaunchers { get; }

    /// <summary>The points of interest.</summary>
    public ImmutableArray<PointOfInterest> PointsOfInterest { get; }

    /// <summary>The loot placement limiters.</summary>
    public ImmutableArray<LootLimiter> LootLimiters { get; }

    /// <summary>The spawners of free-standing loot containers.</summary>
    public ImmutableArray<DynamicLootSpawner> DynamicLootSpawners { get; }

    /// <summary>The groups that pick which dynamic loot spawners run, with their spawners resolved.</summary>
    public ImmutableArray<DynamicLootGroup> DynamicLootGroups { get; }

    /// <summary>The spawners of objects raiders carry.</summary>
    public ImmutableArray<DynamicLootSpawner> CarryableSpawners { get; }

    /// <summary>The groups that pick which of those run, with their spawners resolved.</summary>
    public ImmutableArray<DynamicLootGroup> CarryableGroups { get; }

    /// <summary>The spawners of crashed ARCs; none in game data older than them.</summary>
    public ImmutableArray<DynamicLootSpawner> CrashedArcSpawners { get; }

    /// <summary>The groups that pick which of those run, with their spawners resolved.</summary>
    public ImmutableArray<DynamicLootGroup> CrashedArcGroups { get; }

    /// <summary>The groups that pick which points of interest get another loot value for a raid.</summary>
    public ImmutableArray<DynamicLootValueGroup> DynamicLootValues { get; }

    /// <summary>
    /// The nodes of the activity tree that pick the ARC spawners, as trees: <see cref="ArcSpawnNode.Subnodes"/> indexes this
    /// list, and the nodes no other lists are the roots.
    /// </summary>
    public ImmutableArray<ArcSpawnNode> ArcSpawnNodes { get; }

    /// <summary>The regular doors.</summary>
    public ImmutableArray<DoorPlacement> Doors { get; }

    /// <summary>The locked rooms' exploit prevention areas.</summary>
    public ImmutableArray<ExploitPreventionAreaPlacement> ExploitPreventionAreas { get; }

    /// <summary>The AI spline paths, ordered by name (ordinal); a path's name is how the actors that use it name it.</summary>
    public ImmutableArray<SplinePathPlacement> SplinePaths { get; }

    /// <summary>The playable areas: the outlines players are kept inside, each for the game modes its tags name.</summary>
    public ImmutableArray<PlayableAreaPlacement> PlayableAreas { get; }

    /// <summary>The boxes that tell indoors from outdoors, which the cold of a map condition goes by; empty in game data older than them.</summary>
    public ImmutableArray<IndoorVolumePlacement> IndoorVolumes { get; }

    /// <summary>The places a lightning storm stands over in rounds that have lightning; empty on most maps.</summary>
    public ImmutableArray<StormPoint> StormPoints { get; }

    /// <summary>The places the Frigate can stay over in rounds that bring it; empty on a map it does not come to.</summary>
    public ImmutableArray<FrigatePose> FrigatePoses { get; }

    /// <summary>The distant ARC activity actors: the raid's big landings, sky lights and smoke column.</summary>
    public ImmutableArray<DistantLandingsPlacement> DistantLandings { get; }

    /// <summary>The round configurations.</summary>
    public ImmutableArray<RoundConfiguration> Rounds { get; }

    /// <summary>The scenarios of the lighting lookup.</summary>
    public ImmutableArray<LightingScenario> LightingScenarios { get; }

    /// <summary>The scenes a regular raid draws its lighting from by weight, in lookup order: those with a weight.</summary>
    public ImmutableArray<LightingScenario> RaidLightings { get; }

    /// <summary>
    /// The scenes an operator can set for a regular raid, in lookup order: <see cref="RaidLightings"/> and those nothing draws.
    /// A scene that only comes with a map condition, such as Night Raid's, is none of them.
    /// </summary>
    public ImmutableArray<LightingScenario> SelectableLightings { get; }

    /// <summary>The lighting choices of each round lighting group, in asset order.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<WeightedLighting>> RoundLightingGroups { get; }

    /// <summary>Whether a round configuration specifies lighting choices of its own on this map.</summary>
    /// <param name="round">The raid's round configuration.</param>
    /// <returns>True when <paramref name="round"/> names a lighting group with at least one valid weighted choice on this map.</returns>
    public bool HasRoundLightings(RoundConfiguration round)
    {
        ArgumentNullException.ThrowIfNull(round);
        return round.LightingGroup is { } group
            && RoundLightingGroups.TryGetValue(group, out IReadOnlyList<WeightedLighting>? choices)
            && choices.Any(choice => choice.Weight > 0 && LightingScenarios.Any(row => row.Tag == choice.Tag));
    }

    /// <summary>
    /// What a raid under a round configuration draws its lighting from: the choices of its lighting group, or the map's
    /// <see cref="RaidLightings"/> when it names none or the map has no choice for it.
    /// </summary>
    /// <param name="round">The raid's round configuration.</param>
    /// <returns>The lightings with their weights, each one of <see cref="LightingScenarios"/> with a weight.</returns>
    public IReadOnlyList<WeightedLighting> LightingsOf(RoundConfiguration round)
    {
        ArgumentNullException.ThrowIfNull(round);
        WeightedLighting[] own = round.LightingGroup is { } group && RoundLightingGroups.TryGetValue(group, out IReadOnlyList<WeightedLighting>? choices)
            ? [.. choices.Where(choice => choice.Weight > 0 && LightingScenarios.Any(row => row.Tag == choice.Tag))]
            : [];
        return own.Length > 0 ? own : [.. RaidLightings.Select(row => new WeightedLighting(row.Tag, row.Weight))];
    }

    /// <summary>What the extraction points of each kind the map places share.</summary>
    public IReadOnlyDictionary<ExtractionPointKind, ExtractionPointModel> ExtractionModels { get; }

    /// <summary>The extraction points the map places, but for its raider hatches and its MultiProbe points.</summary>
    public ImmutableArray<ExtractionPointPlacement> ExtractionPoints { get; }

    /// <summary>What the raider hatches share.</summary>
    public ExtractionHatch ExtractionHatch { get; }

    /// <summary>The raider hatches: those the levels place, and the places the server spawns one at.</summary>
    public ImmutableArray<HatchPlacement> Hatches { get; }

    /// <summary>What only the onboarding raid has; null on a raid map.</summary>
    public OnboardingRaid? Onboarding { get; }

    /// <summary>The devices of the Hidden Bunker in rounds that open it; null on a map without one.</summary>
    public HiddenBunker? HiddenBunker { get; }

    /// <summary>The switches players turn on and the doors they power together; most belong to one map condition.</summary>
    public ImmutableArray<PowerCircuit> PowerCircuits { get; }

    /// <summary>The generators players start with an object they carry, and the doors they power; most belong to one map condition.</summary>
    public ImmutableArray<PowerGenerator> PowerGenerators { get; }

    /// <summary>The power stations that take carried objects directly and power doors; empty in game data older than them.</summary>
    public ImmutableArray<PowerStation> PowerStations { get; }

    /// <summary>The circuits of signal drop zones or buttons that power doors directly or through a relay; empty in game data older than them.</summary>
    public ImmutableArray<SignalCircuit> SignalCircuits { get; }

    /// <summary>The Harvesters raiders can enter; a round has one at most.</summary>
    public ImmutableArray<Harvester> Harvesters { get; }

    /// <summary>The extractors ARCs bring down to the map, for each data layer with places for them; a round has one of these layers at most.</summary>
    public ImmutableArray<ExtractorLandings> LandedExtractors { get; }

    /// <summary>When and where ARC Probes land during raids, for each activity that brings them; none on a map without any.</summary>
    public ImmutableArray<ProbeLandings> ProbeLandings { get; }

    /// <summary>The panels that hold an Emperor Beacon in rounds with the Redirection condition; null on a map without any.</summary>
    public BeaconPanels? BeaconPanels { get; }

    /// <summary>The boxes on the launch towers in rounds with the Launch Tower Loot condition; null on a map without any, and in game data older than them.</summary>
    public LaunchTowerBoxes? LaunchTowerBoxes { get; }

    /// <summary>The wrecks of ARCs the map places; null on a map without any, and in game data older than them.</summary>
    public Husks? Husks { get; }

    /// <summary>The supply depots, which take field crates; null on a map without any, and in game data older than them.</summary>
    public SupplyDepots? SupplyDepots { get; }

    /// <summary>The blizzards that come and go in raids on the map; null on a map without any, and in game data older than them.</summary>
    public FlashFreezes? FlashFreezes { get; }

    /// <summary>The ice blocker walls placed on the map; empty on a map without any, and in game data older than them.</summary>
    public ImmutableArray<IceBlocker> IceBlockers { get; }

    /// <summary>The placed objects only players on a quest may use, with those interactions alone; none in game data older than them.</summary>
    public ImmutableArray<QuestObject> QuestObjects { get; }

    /// <summary>
    /// Every placed object whose use counts for a quest, <see cref="QuestObjects"/> and those everyone may use; only the former in
    /// game data older than the others.
    /// </summary>
    public ImmutableArray<QuestObject> QuestUses { get; }

    /// <summary>The areas quests refer to; none in game data older than them.</summary>
    public MapQuestAreas QuestAreas { get; }

    /// <summary>What photos for quests have to show; none in game data older than them.</summary>
    public ImmutableArray<QuestPhotoTarget> QuestPhotoTargets { get; }

    /// <summary>The bridges that move, with their levers; none on most maps, and in game data older than them.</summary>
    public ImmutableArray<BridgeGroup> Bridges { get; }

    /// <summary>The lifts, with their buttons; none in game data older than them.</summary>
    public ImmutableArray<MovableLift> Lifts { get; }

    /// <summary>The flocks of birds; empty on a map without any, and in game data older than them.</summary>
    public ImmutableArray<BirdFlock> BirdFlocks { get; }

    /// <summary>What the MultiProbe extraction points share, or null on a map without any.</summary>
    public MultiProbeModel? MultiProbeModel { get; }

    /// <summary>The MultiProbe extraction points the map places.</summary>
    public ImmutableArray<MultiProbePlacement> MultiProbes { get; }

    /// <summary>The air navigation octrees flying AI paths through; none for a map the game gives none.</summary>
    public MapAirNavigation AirNavigation { get; }

    /// <summary>The ground navigation meshes AI on the ground paths over; none for a map the game gives none.</summary>
    public MapGroundNavigation GroundNavigation { get; }

    /// <summary>Where bushes and tree canopies block AI sight.</summary>
    public MapVisibilityBlockers VisibilityBlockers { get; }

    // The groups with the spawners of their table.
    private ImmutableArray<DynamicLootGroup> Resolved(ImmutableArray<DynamicLootGroupEntry> groups, ImmutableArray<DynamicLootSpawner> spawners) =>
        groups.FirstOrDefault(group => group.Spawners.Any(index => (uint)index >= (uint)spawners.Length)) is { } groupWithoutSpawner
            ? throw Malformed($"spawner group {groupWithoutSpawner.Id} names a spawner beyond the {spawners.Length} spawners")
            : [.. groups.Select(group => group.Resolve(spawners))];

    private GameDataException Malformed(string problem) =>
        new($"The game data of map {World.WorldName} is inconsistent: {problem}. Run the ARES-GameDataExtract of this ARES version again.");
}
