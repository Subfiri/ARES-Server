using System.Collections.Immutable;
using System.Text.Json.Serialization.Metadata;
using Ares.Common.Maps;
using Ares.Structs.Game;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.Common.GameData;

/// <summary>Reads the tables of a game data directory: the global tables and those of the selected maps its manifest lists.</summary>
internal static class GameDataReader
{
    private const string WorldFile = "world.json";

    private static readonly GameDataJsonContext s_json = GameDataJsonContext.Default;

    /// <summary>Reads the tables.</summary>
    /// <param name="directory">The game data directory.</param>
    /// <param name="maps">The maps to read.</param>
    /// <exception cref="GameDataException">
    /// A table is missing, changed since extraction, malformed, or a one-row table does not have one row. The files of a map
    /// left out are not looked at.
    /// </exception>
    public static GameDataContent Read(GameDataDirectory directory, MapSelection maps)
    {
        ImmutableArray<RaidMap> raidMaps = directory.ReadTable(GameTables.RaidMaps, s_json.RaidMap);

        // A map of level copies is no raid map: only a server that asks for it by name loads it, and no other hears of it.
        string[] extracted = [.. MapNames(directory.Manifest).Where(name => name == maps.World || !directory.Contains(MapTables.LevelCopies(name)))];
        string[] selected = [.. extracted.Where(name => maps.Includes(name, raidMaps.FirstOrDefault(map => map.World == name)?.Scenario))];
        return Global(directory) with
        {
            RaidMaps = raidMaps,
            Maps = [.. selected.Select(name => ReadMap(directory, name, maps.Navigation))],
            LeftOutMaps = [.. extracted.Except(selected)],
            OtherMaps = [.. extracted.Except(selected).Union(GameNames.Maps.All.Except(extracted))],
        };
    }

    private static GameDataContent Global(GameDataDirectory directory) => new()
    {
        UsableItems = directory.ReadTable(GameTables.UsableItems, s_json.ItemDefinition),
        ItemValues = directory.ReadTable(GameTables.ItemValues, s_json.ItemValue),
        ItemDisplayTags = directory.ReadTable(GameTables.ItemDisplayTags, s_json.ItemDisplayTags),
        ItemDisplayNames = directory.ReadTable(GameTables.ItemDisplayNames, s_json.ItemDisplayName),
        WorldItemList = directory.ReadTable(GameTables.WorldItemList, s_json.String),
        Augments = directory.ReadTable(GameTables.Augments, s_json.AugmentDefinition),
        LoadoutFrames = directory.ReadTable(GameTables.LoadoutFrames, s_json.LoadoutFrameDefinition),
        Firearms = directory.ReadTable(GameTables.Firearms, s_json.FirearmDefinition),
        WeaponMods = directory.ReadTable(GameTables.WeaponMods, s_json.WeaponModDefinition),
        SpreadSettings = Single(directory, GameTables.SpreadSettings, s_json.SpreadSettings),
        AmmoTypes = directory.ReadTable(GameTables.AmmoTypes, s_json.String),
        Shields = directory.ReadTable(GameTables.Shields, s_json.ShieldDefinition),
        HealingItems = directory.ReadTable(GameTables.HealingItems, s_json.HealingItemDefinition),
        GadgetItems = directory.Contains(GameTables.GadgetItems) ? directory.ReadTable(GameTables.GadgetItems, s_json.GadgetItemDefinition) : [],
        Cameras = directory.Contains(GameTables.Cameras) ? directory.ReadTable(GameTables.Cameras, s_json.CameraItemDefinition) : [],
        JumpMines = directory.Contains(GameTables.JumpMines) ? directory.ReadTable(GameTables.JumpMines, s_json.JumpMineDefinition) : [],
        Barricades = directory.Contains(GameTables.Barricades) ? directory.ReadTable(GameTables.Barricades, s_json.BarricadeDefinition) : [],
        DeployableZiplines = directory.Contains(GameTables.DeployableZiplines) ? directory.ReadTable(GameTables.DeployableZiplines, s_json.DeployableZiplineDefinition) : [],
        DeployableTraps = directory.Contains(GameTables.DeployableTraps) ? directory.ReadTable(GameTables.DeployableTraps, s_json.DeployableTrapDefinition) : [],
        DoorBlockers = directory.Contains(GameTables.DoorBlockers) ? directory.ReadTable(GameTables.DoorBlockers, s_json.DoorBlockerDefinition) : [],
        Throwables = directory.Contains(GameTables.Throwables) ? directory.ReadTable(GameTables.Throwables, s_json.ThrowableDefinition) : [],
        GroundFires = directory.Contains(GameTables.GroundFires) ? directory.ReadTable(GameTables.GroundFires, s_json.GroundFireDefinition) : [],
        HealthSprays = directory.Contains(GameTables.HealthSprays) ? directory.ReadTable(GameTables.HealthSprays, s_json.HealthSprayDefinition) : [],
        FlameSprays = directory.Contains(GameTables.FlameSprays) ? directory.ReadTable(GameTables.FlameSprays, s_json.FlameSprayDefinition) : [],

        // Data with map conditions has to have them, since one of the conditions is about nothing else.
        EmperorBeacons = directory.Contains(GameTables.EmperorBeacons) || directory.Contains(GameTables.MapConditions)
            ? directory.ReadTable(GameTables.EmperorBeacons, s_json.EmperorBeaconDefinition)
            : [],
        MeleeAttacks = directory.ReadTable(GameTables.MeleeAttacks, s_json.MeleeAttackDefinition),
        PickupBodies = directory.Contains(GameTables.PickupBodies) ? directory.ReadTable(GameTables.PickupBodies, s_json.PickupBody) : [],

        // Without their classes, the maps would have no carried objects and nothing would say why.
        Carryables = directory.Contains(GameTables.Carryables) || MapNames(directory.Manifest).Any()
            ? directory.ReadTable(GameTables.Carryables, s_json.CarryableDefinition)
            : [],
        CrashedArcs = directory.Contains(GameTables.CrashedArcs) ? directory.ReadTable(GameTables.CrashedArcs, s_json.CrashedArc) : [],

        // The same goes for these: Prospecting Probes would be a plain raid without them.
        LandedProbes = directory.Contains(GameTables.LandedProbes) || directory.Contains(GameTables.MapConditions)
            ? directory.ReadTable(GameTables.LandedProbes, s_json.LandedProbe)
            : [],
        BuriedLoot = directory.Contains(GameTables.BuriedLoot) ? Single(directory, GameTables.BuriedLoot, s_json.BuriedLoot) : null,
        PingInfos = directory.Contains(GameTables.PingInfos) ? directory.ReadTable(GameTables.PingInfos, s_json.PingInfo) : [],
        ItemPingInfos = directory.Contains(GameTables.ItemPingInfos) ? directory.ReadTable(GameTables.ItemPingInfos, s_json.ItemPingInfo) : [],
        QuestTargets = directory.Contains(GameTables.QuestTargets) ? directory.ReadTable(GameTables.QuestTargets, s_json.QuestTarget) : [],
        QuestEnemies = directory.Contains(GameTables.QuestEnemies) ? directory.ReadTable(GameTables.QuestEnemies, s_json.QuestEnemy) : [],
        QuestItemGroups = directory.Contains(GameTables.QuestItemGroups) ? directory.ReadTable(GameTables.QuestItemGroups, s_json.QuestItemGroups) : [],
        QuestClasses = directory.Contains(GameTables.QuestClasses) ? directory.ReadTable(GameTables.QuestClasses, s_json.QuestClass) : [],
        MenuAugments = directory.ReadTable(GameTables.MenuAugments, s_json.MenuItem),
        MenuCurrency = directory.ReadTable(GameTables.MenuCurrency, s_json.MenuItem),
        MenuGadgets = directory.ReadTable(GameTables.MenuGadgets, s_json.MenuItem),
        MenuSalvage = directory.ReadTable(GameTables.MenuSalvage, s_json.MenuItem),
        MenuShields = directory.ReadTable(GameTables.MenuShields, s_json.MenuItem),
        MenuWeapons = directory.ReadTable(GameTables.MenuWeapons, s_json.MenuItem),
        DodgeRolls = directory.ReadTable(GameTables.DodgeRolls, s_json.DodgeRollSequence),
        VaultDefinitions = directory.ReadTable(GameTables.VaultDefinitions, s_json.VaultDefinitionSet),
        HeavyLandingLevels = directory.ReadTable(GameTables.HeavyLandingLevels, s_json.HeavyLandingLevel),
        RecoveryLandingLevels = directory.ReadTable(GameTables.RecoveryLandingLevels, s_json.HeavyLandingLevel),
        KnockbackLevels = directory.Contains(GameTables.KnockbackLevels) ? directory.ReadTable(GameTables.KnockbackLevels, s_json.KnockbackLevel) : [],
        Ram = directory.Contains(GameTables.Ram) ? Single(directory, GameTables.Ram, s_json.RamSequence) : null,
        GraphStateTags = directory.ReadTable(GameTables.GraphStateTags, s_json.String),
        CharacterGraph = directory.ReadTable(GameTables.CharacterGraph, s_json.String),
        GameplayTags = directory.ReadTable(GameTables.GameplayTags, s_json.String),
        SnapHookItem = Single(directory, GameTables.SnapHookItem, s_json.SnapHookItemDefaults),
        ZiplineDefaults = Single(directory, GameTables.ZiplineDefaults, s_json.ZiplineLineDefaults),
        SprintBurstCurve = directory.ReadTable(GameTables.SprintBurstCurve, s_json.WeightedCurveKey),
        LootContainerTypes = directory.ReadTable(GameTables.LootContainerTypes, s_json.LootContainerType),
        LootContainerClasses = directory.ReadTable(GameTables.LootContainerClasses, s_json.LootContainerClass),
        StaticValueLootTables = directory.ReadTable(GameTables.StaticValueLootTables, s_json.StaticValueLootTable),
        SkillLootTables = directory.ReadTable(GameTables.SkillLootTables, s_json.SkillLootTable),
        BreachItemLists = directory.ReadTable(GameTables.BreachItemLists, s_json.BreachItemList),
        InteractionAnimationContainers = directory.ReadTable(GameTables.InteractionAnimationContainers, s_json.InteractionAnimationContainer),
        TaggedInteractionAnimationContainers = directory.ReadTable(GameTables.TaggedInteractionAnimationContainers, s_json.TaggedInteractionAnimationContainer),
        InteractNodeContainers = directory.ReadTable(GameTables.InteractNodeContainers, s_json.InteractNodeContainer),
        ArcDamageModels = directory.ReadTable(GameTables.ArcDamageModels, s_json.ArcDamageModel),
        Cosmetics = directory.ReadTable(GameTables.Cosmetics, s_json.CosmeticItem),
        ArcWeapons = directory.ReadTable(GameTables.ArcWeapons, s_json.ArcWeaponSet),
        ArcExplosions = directory.ReadTable(GameTables.ArcExplosions, s_json.ArcExplosionSet),
        ArcFlames = directory.ReadTable(GameTables.ArcFlames, s_json.ArcFlameSet),
        ArcLasers = directory.Contains(GameTables.ArcLasers) ? directory.ReadTable(GameTables.ArcLasers, s_json.ArcLaserSet) : [],
        ArcRams = directory.ReadTable(GameTables.ArcRams, s_json.ArcRamSet),
        ArcShrapnel = directory.ReadTable(GameTables.ArcShrapnel, s_json.ArcShrapnelSet),
        ArcHazards = directory.Contains(GameTables.ArcHazards) ? directory.ReadTable(GameTables.ArcHazards, s_json.ArcHazardSet) : [],
        ArcJumps = directory.Contains(GameTables.ArcJumps) ? directory.ReadTable(GameTables.ArcJumps, s_json.ArcJumpSet) : [],
        ArcWalkers = directory.Contains(GameTables.ArcWalkers) ? directory.ReadTable(GameTables.ArcWalkers, s_json.ArcWalker) : [],
        ArcTrainedWalks = directory.Contains(GameTables.ArcTrainedWalks) ? directory.ReadTable(GameTables.ArcTrainedWalks, s_json.ArcTrainedWalk) : [],
        EnemyTables = directory.ReadTable(GameTables.EnemyTables, s_json.EnemyTable),
        ArcSpawnCosts = directory.ReadTable(GameTables.ArcSpawnCosts, s_json.ArcSpawnCost),
        PlayerHealth = Single(directory, GameTables.PlayerHealth, s_json.PlayerHealthDefinition),
        PlayerDowned = Single(directory, GameTables.PlayerDowned, s_json.PlayerDownedDefinition),
        Emotes = Single(directory, GameTables.Emotes, s_json.EmoteTable),
        ItemSkins = directory.Contains(GameTables.ItemSkins) ? Single(directory, GameTables.ItemSkins, s_json.ItemSkinTable) : ItemSkinTable.Empty,
        Experience = Single(directory, GameTables.ExperienceAssets, s_json.ExperienceAssets),
        CharacterSkills = directory.ReadTable(GameTables.CharacterSkills, s_json.CharacterSkillDefinition),
        DeathAnimations = directory.Contains(GameTables.DeathAnimations)
            ? Single(directory, GameTables.DeathAnimations, s_json.DeathAnimationTable)
            : DeathAnimationTable.Empty,
        MapConditions = directory.Contains(GameTables.MapConditions) ? directory.ReadTable(GameTables.MapConditions, s_json.RoundConfiguration) : [],
    };

    /// <summary>World names of the maps the manifest has a world table for, ordered by name (ordinal).</summary>
    private static IEnumerable<string> MapNames(GameDataManifest manifest) => manifest.Files
        .Select(file => file.Name.Split('/'))
        .Where(segments => segments is [GameDataFiles.MapsDirectory, _, WorldFile])
        .Select(segments => segments[1])
        .Order(StringComparer.Ordinal);

    private static MapContent ReadMap(GameDataDirectory directory, string map, bool navigation)
    {
        directory.RequireMapFiles(map);
        ImmutableArray<ArchetypeClass> ladderLogic = directory.ReadTable(MapTables.LadderLogic(map), s_json.ArchetypeClass);
        return new MapContent
        {
            World = Single(directory, MapTables.World(map), s_json.MapWorldObjects),
            GameMode = Single(directory, MapTables.GameMode(map), s_json.MapGameMode),
            StreamingCells = directory.ReadTable(MapTables.StreamingCells(map), s_json.String),
            LevelCopies = directory.Contains(MapTables.LevelCopies(map)) ? directory.ReadTable(MapTables.LevelCopies(map), s_json.LevelCopy) : [],
            PlacedLevels = directory.Contains(MapTables.PlacedLevels(map)) ? directory.ReadTable(MapTables.PlacedLevels(map), s_json.PlacedLevel) : [],
            CellLevels = directory.Contains(MapTables.CellLevels(map)) ? directory.ReadTable(MapTables.CellLevels(map), s_json.PlacedLevel) : [],
            DataLayers = directory.ReadTable(MapTables.DataLayers(map), s_json.DataLayer),
            LootSocketMeshes = directory.ReadTable(MapTables.LootSocketMeshes(map), s_json.LootSocketMesh),
            LootSockets = directory.ReadTable(MapTables.LootSockets(map), s_json.LootSocket),
            LooseItemSockets = directory.ReadTable(MapTables.LooseItemSockets(map), s_json.LooseItemSocket),
            PlacedLoot = directory.ReadTable(MapTables.PlacedLoot(map), s_json.PlacedLootContainer),
            PlayerStarts = directory.ReadTable(MapTables.PlayerStarts(map), s_json.PlayerStart),
            Ladders = directory.ReadTable(MapTables.Ladders(map), s_json.LadderPlacement),
            LadderLogic = ladderLogic.Length switch
            {
                0 => null,
                1 => ladderLogic[0],
                _ => throw OneRowExpected(directory, MapTables.LadderLogic(map), ladderLogic.Length, "at most one row"),
            },
            ZiplineLines = directory.ReadTable(MapTables.ZiplineLines(map), s_json.ZiplinePlacement),
            ZiplineLaunchers = directory.ReadTable(MapTables.ZiplineLaunchers(map), s_json.ActivatableZiplinePlacement),
            PointsOfInterest = directory.ReadTable(MapTables.PointsOfInterest(map), s_json.PointOfInterest),
            LootLimiters = directory.ReadTable(MapTables.LootLimiters(map), s_json.LootLimiter),
            DynamicLootSpawners = directory.ReadTable(MapTables.DynamicLootSpawners(map), s_json.DynamicLootSpawner),
            DynamicLootGroups = directory.ReadTable(MapTables.DynamicLootGroups(map), s_json.DynamicLootGroupEntry),
            CarryableSpawners = directory.ReadTable(MapTables.CarryableSpawners(map), s_json.DynamicLootSpawner),
            CarryableGroups = directory.ReadTable(MapTables.CarryableGroups(map), s_json.DynamicLootGroupEntry),

            // Data with the kinds of crashed ARCs has to say where they lie, or none would and nothing would say why.
            CrashedArcSpawners = directory.Contains(GameTables.CrashedArcs) ? directory.ReadTable(MapTables.CrashedArcSpawners(map), s_json.DynamicLootSpawner) : [],
            CrashedArcGroups = directory.Contains(GameTables.CrashedArcs) ? directory.ReadTable(MapTables.CrashedArcGroups(map), s_json.DynamicLootGroupEntry) : [],
            DynamicLootValues = directory.ReadTable(MapTables.DynamicLootValues(map), s_json.DynamicLootValueGroup),
            ArcSpawnNodes = directory.ReadTable(MapTables.ArcSpawnNodes(map), s_json.ArcSpawnNode),
            Doors = directory.ReadTable(MapTables.Doors(map), s_json.DoorPlacement),
            ExploitPreventionAreas = directory.ReadTable(MapTables.ExploitPreventionAreas(map), s_json.ExploitPreventionAreaPlacement),
            SplinePaths = directory.ReadTable(MapTables.SplinePaths(map), s_json.SplinePathPlacement),
            PlayableAreas = directory.ReadTable(MapTables.PlayableAreas(map), s_json.PlayableAreaPlacement),

            // On a map without its boxes, the cold, the wind and the lightning of a condition would reach everyone indoors as well.
            IndoorVolumes = directory.Contains(MapTables.IndoorVolumes(map)) || directory.Contains(GameTables.MapConditions)
                ? directory.ReadTable(MapTables.IndoorVolumes(map), s_json.IndoorVolumePlacement)
                : [],
            StormPoints = directory.Contains(MapTables.StormPoints(map)) ? directory.ReadTable(MapTables.StormPoints(map), s_json.StormPoint) : [],
            FrigatePoses = directory.Contains(MapTables.FrigatePoses(map)) ? directory.ReadTable(MapTables.FrigatePoses(map), s_json.FrigatePose) : [],
            DistantLandings = directory.Contains(MapTables.DistantLandings(map))
                ? directory.ReadTable(MapTables.DistantLandings(map), s_json.DistantLandingsPlacement)
                : [],
            Rounds = directory.ReadTable(MapTables.Rounds(map), s_json.RoundConfiguration),
            LightingScenarios = directory.ReadTable(MapTables.LightingScenarios(map), s_json.LightingScenario),
            RoundLightingGroups = directory.ReadTable(MapTables.RoundLightingGroups(map), s_json.RoundLightingGroup),
            ExtractionModels = directory.ReadTable(MapTables.ExtractionModels(map), s_json.ExtractionPointModel),
            ExtractionPoints = directory.ReadTable(MapTables.ExtractionPoints(map), s_json.ExtractionPointPlacement),
            ExtractionHatch = Single(directory, MapTables.ExtractionHatch(map), s_json.ExtractionHatch),
            Hatches = directory.ReadTable(MapTables.Hatches(map), s_json.HatchPlacement),
            Onboarding = directory.Contains(MapTables.Onboarding(map)) ? Single(directory, MapTables.Onboarding(map), s_json.OnboardingRaid) : null,
            HiddenBunker = directory.Contains(MapTables.HiddenBunker(map)) ? Single(directory, MapTables.HiddenBunker(map), s_json.HiddenBunker) : null,

            // Without its circuits, the gate of a condition would stay shut and nobody could tell why.
            PowerCircuits = directory.Contains(MapTables.PowerCircuits(map)) || directory.Contains(GameTables.MapConditions)
                ? directory.ReadTable(MapTables.PowerCircuits(map), s_json.PowerCircuit)
                : [],

            // The same for the generators and the towers they open.
            PowerGenerators = directory.Contains(MapTables.PowerGenerators(map)) || directory.Contains(GameTables.MapConditions)
                ? directory.ReadTable(MapTables.PowerGenerators(map), s_json.PowerGenerator)
                : [],
            PowerStations = directory.Contains(MapTables.PowerStations(map))
                ? directory.ReadTable(MapTables.PowerStations(map), s_json.PowerStation)
                : [],
            SignalCircuits = directory.Contains(MapTables.SignalCircuits(map))
                ? directory.ReadTable(MapTables.SignalCircuits(map), s_json.SignalCircuit)
                : [],

            // And for what there is to loot in a Harvester.
            Harvesters = directory.Contains(MapTables.Harvesters(map)) || directory.Contains(GameTables.MapConditions)
                ? directory.ReadTable(MapTables.Harvesters(map), s_json.Harvester)
                : [],

            // Without its places, a condition that is about extractors would bring none.
            LandedExtractors = directory.Contains(MapTables.LandedExtractors(map)) || directory.Contains(GameTables.MapConditions)
                ? directory.ReadTable(MapTables.LandedExtractors(map), s_json.ExtractorLandings)
                : [],
            ProbeLandings = directory.Contains(MapTables.ProbeLandings(map)) ? directory.ReadTable(MapTables.ProbeLandings(map), s_json.ProbeLandings) : [],
            BeaconPanels = directory.Contains(MapTables.BeaconPanels(map)) ? Single(directory, MapTables.BeaconPanels(map), s_json.BeaconPanels) : null,
            LaunchTowerBoxes = directory.Contains(MapTables.LaunchTowerBoxes(map)) ? Single(directory, MapTables.LaunchTowerBoxes(map), s_json.LaunchTowerBoxes) : null,
            Husks = directory.Contains(MapTables.Husks(map)) ? Single(directory, MapTables.Husks(map), s_json.Husks) : null,
            SupplyDepots = directory.Contains(MapTables.SupplyDepots(map)) ? Single(directory, MapTables.SupplyDepots(map), s_json.SupplyDepots) : null,
            FlashFreezes = directory.Contains(MapTables.FlashFreezes(map)) ? Single(directory, MapTables.FlashFreezes(map), s_json.FlashFreezes) : null,
            IceBlockers = directory.Contains(MapTables.IceBlockers(map)) ? directory.ReadTable(MapTables.IceBlockers(map), s_json.IceBlocker) : [],
            QuestObjects = directory.Contains(MapTables.QuestObjects(map)) ? directory.ReadTable(MapTables.QuestObjects(map), s_json.QuestObject) : [],
            QuestAreas = directory.Contains(MapTables.QuestAreas(map)) ? directory.ReadTable(MapTables.QuestAreas(map), s_json.QuestArea) : [],
            QuestPhotoTargets = directory.Contains(MapTables.QuestPhotoTargets(map))
                ? directory.ReadTable(MapTables.QuestPhotoTargets(map), s_json.QuestPhotoTarget)
                : [],
            Bridges = directory.Contains(MapTables.Bridges(map)) ? directory.ReadTable(MapTables.Bridges(map), s_json.BridgeGroup) : [],
            Lifts = directory.Contains(MapTables.Lifts(map)) ? directory.ReadTable(MapTables.Lifts(map), s_json.MovableLift) : [],
            BirdFlocks = directory.Contains(MapTables.BirdFlocks(map)) ? directory.ReadTable(MapTables.BirdFlocks(map), s_json.BirdFlock) : [],
            MultiProbeModel = directory.Contains(MapTables.MultiProbeModel(map))
                ? Single(directory, MapTables.MultiProbeModel(map), s_json.MultiProbeModel)
                : null,
            MultiProbes = directory.Contains(MapTables.MultiProbes(map))
                ? directory.ReadTable(MapTables.MultiProbes(map), s_json.MultiProbePlacement)
                : [],
            AirNavigation = navigation ? ReadFile(directory, GameDataFiles.AirNavigationPath(map), MapAirNavigationFile.Read) : null,
            GroundNavigation = navigation ? ReadFile(directory, GameDataFiles.GroundNavigationPath(map), MapGroundNavigationFile.Read) : null,
            VisibilityBlockers = ReadFile(directory, GameDataFiles.VisibilityBlockersPath(map), MapVisibilityBlockersFile.Read),
        };
    }

    private static T ReadFile<T>(GameDataDirectory directory, string name, Func<Stream, T> read)
    {
        using FileStream stream = directory.OpenFile(name);
        try
        {
            return read(stream);
        }
        catch (MapFileFormatException error)
        {
            throw new GameDataException($"Game data file {directory.PathOf(name)} cannot be used: {error.Message} Run the ARES-GameDataExtract of this ARES version again.", error);
        }
    }

    private static TRow Single<TRow>(GameDataDirectory directory, string name, JsonTypeInfo<TRow> rowType)
    {
        ImmutableArray<TRow> rows = directory.ReadTable(name, rowType);
        return rows.Length == 1 ? rows[0] : throw OneRowExpected(directory, name, rows.Length, "one row");
    }

    private static GameDataException OneRowExpected(GameDataDirectory directory, string name, int rows, string expected) =>
        new($"Game data table {directory.PathOf(name)} holds {rows} rows, but ARES expects {expected}. Run the ARES-GameDataExtract of this ARES version again.");
}
