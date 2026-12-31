using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.Structs.Game.World;

namespace Ares.Common.GameData;

/// <summary>
/// The rows of one map's tables (<see cref="MapTables"/>), as read from <c>maps/&lt;map&gt;/</c> or written by hand for
/// a test. <see cref="GameDataSet.Create"/> checks and indexes them into a <see cref="MapData"/>.
/// </summary>
/// <remarks>Each member is named after its table and holds its rows in the table's order.</remarks>
public sealed record MapContent
{
    /// <summary>The one row of <see cref="MapTables.World"/>; its world name names the map.</summary>
    public required MapWorldObjects World { get; init; }

    /// <summary>The one row of <see cref="MapTables.GameMode"/>.</summary>
    public required MapGameMode GameMode { get; init; }

    /// <summary><see cref="MapTables.StreamingCells"/>.</summary>
    public ImmutableArray<string> StreamingCells { get; init; } = [];

    /// <summary><see cref="MapTables.LevelCopies"/>, empty when the table is missing.</summary>
    public ImmutableArray<LevelCopy> LevelCopies { get; init; } = [];

    /// <summary><see cref="MapTables.PlacedLevels"/>, empty when the table is missing.</summary>
    public ImmutableArray<PlacedLevel> PlacedLevels { get; init; } = [];

    /// <summary><see cref="MapTables.CellLevels"/>, empty when the table is missing.</summary>
    public ImmutableArray<PlacedLevel> CellLevels { get; init; } = [];

    /// <summary><see cref="MapTables.DataLayers"/>.</summary>
    public ImmutableArray<DataLayer> DataLayers { get; init; } = [];

    /// <summary><see cref="MapTables.LootSocketMeshes"/>.</summary>
    public ImmutableArray<LootSocketMesh> LootSocketMeshes { get; init; } = [];

    /// <summary><see cref="MapTables.LootSockets"/>.</summary>
    public ImmutableArray<LootSocket> LootSockets { get; init; } = [];

    /// <summary><see cref="MapTables.LooseItemSockets"/>.</summary>
    public ImmutableArray<LooseItemSocket> LooseItemSockets { get; init; } = [];

    /// <summary><see cref="MapTables.PlacedLoot"/>.</summary>
    public ImmutableArray<PlacedLootContainer> PlacedLoot { get; init; } = [];

    /// <summary><see cref="MapTables.PlayerStarts"/>.</summary>
    public ImmutableArray<PlayerStart> PlayerStarts { get; init; } = [];

    /// <summary><see cref="MapTables.Ladders"/>.</summary>
    public ImmutableArray<LadderPlacement> Ladders { get; init; } = [];

    /// <summary>The row of <see cref="MapTables.LadderLogic"/>, or null for a map without ladders.</summary>
    public ArchetypeClass? LadderLogic { get; init; }

    /// <summary><see cref="MapTables.ZiplineLines"/>.</summary>
    public ImmutableArray<ZiplinePlacement> ZiplineLines { get; init; } = [];

    /// <summary><see cref="MapTables.ZiplineLaunchers"/>.</summary>
    public ImmutableArray<ActivatableZiplinePlacement> ZiplineLaunchers { get; init; } = [];

    /// <summary><see cref="MapTables.PointsOfInterest"/>.</summary>
    public ImmutableArray<PointOfInterest> PointsOfInterest { get; init; } = [];

    /// <summary><see cref="MapTables.LootLimiters"/>.</summary>
    public ImmutableArray<LootLimiter> LootLimiters { get; init; } = [];

    /// <summary><see cref="MapTables.DynamicLootSpawners"/>.</summary>
    public ImmutableArray<DynamicLootSpawner> DynamicLootSpawners { get; init; } = [];

    /// <summary><see cref="MapTables.DynamicLootGroups"/>; their spawner indices index <see cref="DynamicLootSpawners"/>.</summary>
    public ImmutableArray<DynamicLootGroupEntry> DynamicLootGroups { get; init; } = [];

    /// <summary><see cref="MapTables.CarryableSpawners"/>.</summary>
    public ImmutableArray<DynamicLootSpawner> CarryableSpawners { get; init; } = [];

    /// <summary><see cref="MapTables.CarryableGroups"/>; their spawner indices index <see cref="CarryableSpawners"/>.</summary>
    public ImmutableArray<DynamicLootGroupEntry> CarryableGroups { get; init; } = [];

    /// <summary><see cref="MapTables.CrashedArcSpawners"/>, empty when the table is missing. Data with crashed ARCs has to have it.</summary>
    public ImmutableArray<DynamicLootSpawner> CrashedArcSpawners { get; init; } = [];

    /// <summary><see cref="MapTables.CrashedArcGroups"/>; their spawner indices index <see cref="CrashedArcSpawners"/>.</summary>
    public ImmutableArray<DynamicLootGroupEntry> CrashedArcGroups { get; init; } = [];

    /// <summary><see cref="MapTables.DynamicLootValues"/>.</summary>
    public ImmutableArray<DynamicLootValueGroup> DynamicLootValues { get; init; } = [];

    /// <summary><see cref="MapTables.ArcSpawnNodes"/>; their subnode indices index the table itself.</summary>
    public ImmutableArray<ArcSpawnNode> ArcSpawnNodes { get; init; } = [];

    /// <summary><see cref="MapTables.Doors"/>.</summary>
    public ImmutableArray<DoorPlacement> Doors { get; init; } = [];

    /// <summary><see cref="MapTables.ExploitPreventionAreas"/>.</summary>
    public ImmutableArray<ExploitPreventionAreaPlacement> ExploitPreventionAreas { get; init; } = [];

    /// <summary><see cref="MapTables.SplinePaths"/>.</summary>
    public ImmutableArray<SplinePathPlacement> SplinePaths { get; init; } = [];

    /// <summary><see cref="MapTables.PlayableAreas"/>.</summary>
    public ImmutableArray<PlayableAreaPlacement> PlayableAreas { get; init; } = [];

    /// <summary><see cref="MapTables.IndoorVolumes"/>, empty when the table is missing. Data with map conditions has to have it.</summary>
    public ImmutableArray<IndoorVolumePlacement> IndoorVolumes { get; init; } = [];

    /// <summary><see cref="MapTables.StormPoints"/>, empty when the table is missing.</summary>
    public ImmutableArray<StormPoint> StormPoints { get; init; } = [];

    /// <summary><see cref="MapTables.FrigatePoses"/>, empty when the table is missing.</summary>
    public ImmutableArray<FrigatePose> FrigatePoses { get; init; } = [];

    /// <summary><see cref="MapTables.DistantLandings"/>, empty when the table is missing.</summary>
    public ImmutableArray<DistantLandingsPlacement> DistantLandings { get; init; } = [];

    /// <summary><see cref="MapTables.Rounds"/>.</summary>
    public ImmutableArray<RoundConfiguration> Rounds { get; init; } = [];

    /// <summary><see cref="MapTables.LightingScenarios"/>.</summary>
    public ImmutableArray<LightingScenario> LightingScenarios { get; init; } = [];

    /// <summary><see cref="MapTables.RoundLightingGroups"/>.</summary>
    public ImmutableArray<RoundLightingGroup> RoundLightingGroups { get; init; } = [];

    /// <summary><see cref="MapTables.ExtractionModels"/>.</summary>
    public ImmutableArray<ExtractionPointModel> ExtractionModels { get; init; } = [];

    /// <summary><see cref="MapTables.ExtractionPoints"/>.</summary>
    public ImmutableArray<ExtractionPointPlacement> ExtractionPoints { get; init; } = [];

    /// <summary>The one row of <see cref="MapTables.ExtractionHatch"/>.</summary>
    public required ExtractionHatch ExtractionHatch { get; init; }

    /// <summary><see cref="MapTables.Hatches"/>.</summary>
    public ImmutableArray<HatchPlacement> Hatches { get; init; } = [];

    /// <summary>The one row of <see cref="MapTables.Onboarding"/>, or null when the table is missing.</summary>
    public OnboardingRaid? Onboarding { get; init; }

    /// <summary>The one row of <see cref="MapTables.HiddenBunker"/>, or null when the table is missing.</summary>
    public HiddenBunker? HiddenBunker { get; init; }

    /// <summary><see cref="MapTables.PowerCircuits"/>, empty when the table is missing. Data with map conditions has to have it.</summary>
    public ImmutableArray<PowerCircuit> PowerCircuits { get; init; } = [];

    /// <summary><see cref="MapTables.PowerGenerators"/>, empty when the table is missing. Data with map conditions has to have it.</summary>
    public ImmutableArray<PowerGenerator> PowerGenerators { get; init; } = [];

    /// <summary><see cref="MapTables.PowerStations"/>, empty when the table is missing.</summary>
    public ImmutableArray<PowerStation> PowerStations { get; init; } = [];

    /// <summary><see cref="MapTables.SignalCircuits"/>, empty when the table is missing.</summary>
    public ImmutableArray<SignalCircuit> SignalCircuits { get; init; } = [];

    /// <summary><see cref="MapTables.Harvesters"/>, empty when the table is missing. Data with map conditions has to have it.</summary>
    public ImmutableArray<Harvester> Harvesters { get; init; } = [];

    /// <summary><see cref="MapTables.LandedExtractors"/>, empty when the table is missing. Data with map conditions has to have it.</summary>
    public ImmutableArray<ExtractorLandings> LandedExtractors { get; init; } = [];

    /// <summary><see cref="MapTables.ProbeLandings"/>, empty when the table is missing: no ARC Probes land on the map then.</summary>
    public ImmutableArray<ProbeLandings> ProbeLandings { get; init; } = [];

    /// <summary>The one row of <see cref="MapTables.BeaconPanels"/>, or null when the table is missing.</summary>
    public BeaconPanels? BeaconPanels { get; init; }

    /// <summary>The one row of <see cref="MapTables.LaunchTowerBoxes"/>, or null when the table is missing.</summary>
    public LaunchTowerBoxes? LaunchTowerBoxes { get; init; }

    /// <summary>The one row of <see cref="MapTables.Husks"/>, or null when the table is missing.</summary>
    public Husks? Husks { get; init; }

    /// <summary>The one row of <see cref="MapTables.SupplyDepots"/>, or null when the table is missing.</summary>
    public SupplyDepots? SupplyDepots { get; init; }

    /// <summary>The one row of <see cref="MapTables.FlashFreezes"/>, or null when the table is missing.</summary>
    public FlashFreezes? FlashFreezes { get; init; }

    /// <summary><see cref="MapTables.IceBlockers"/>, empty when the table is missing.</summary>
    public ImmutableArray<IceBlocker> IceBlockers { get; init; } = [];

    /// <summary><see cref="MapTables.QuestObjects"/>, empty when the table is missing.</summary>
    public ImmutableArray<QuestObject> QuestObjects { get; init; } = [];

    /// <summary><see cref="MapTables.QuestAreas"/>, empty when the table is missing.</summary>
    public ImmutableArray<QuestArea> QuestAreas { get; init; } = [];

    /// <summary><see cref="MapTables.QuestPhotoTargets"/>, empty when the table is missing.</summary>
    public ImmutableArray<QuestPhotoTarget> QuestPhotoTargets { get; init; } = [];

    /// <summary><see cref="MapTables.Bridges"/>, empty when the table is missing.</summary>
    public ImmutableArray<BridgeGroup> Bridges { get; init; } = [];

    /// <summary><see cref="MapTables.Lifts"/>, empty when the table is missing.</summary>
    public ImmutableArray<MovableLift> Lifts { get; init; } = [];

    /// <summary><see cref="MapTables.BirdFlocks"/>, empty when the table is missing.</summary>
    public ImmutableArray<BirdFlock> BirdFlocks { get; init; } = [];

    /// <summary>The one row of <see cref="MapTables.MultiProbeModel"/>, or null when the table is missing.</summary>
    public MultiProbeModel? MultiProbeModel { get; init; }

    /// <summary><see cref="MapTables.MultiProbes"/>, empty when the table is missing.</summary>
    public ImmutableArray<MultiProbePlacement> MultiProbes { get; init; } = [];

    /// <summary>The map's air navigation octrees (<see cref="GameDataFiles.AirNavigationPath"/>), or null when none are given.</summary>
    public MapAirNavigation? AirNavigation { get; init; }

    /// <summary>The map's ground navigation meshes (<see cref="GameDataFiles.GroundNavigationPath"/>), or null when none are given.</summary>
    public MapGroundNavigation? GroundNavigation { get; init; }

    /// <summary>The map's visibility blockers (<see cref="GameDataFiles.VisibilityBlockersPath"/>), or null when none are given.</summary>
    public MapVisibilityBlockers? VisibilityBlockers { get; init; }
}
