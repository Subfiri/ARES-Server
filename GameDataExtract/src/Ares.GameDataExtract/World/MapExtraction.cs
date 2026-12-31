using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.GameDataExtract.Collision;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Loot;
using Ares.GameDataExtract.Output;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Profiles;
using Ares.GameDataExtract.Scripts;
using Ares.Structs.Core;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Everything the extraction reads of one map: its collision, navigation and visibility blocker files and its world, loot
/// area and gameplay tables (see <see cref="MapTables"/>). A map is read whole before any of its files is written, so one
/// that cannot be read leaves nothing behind.
/// </summary>
internal sealed record MapExtraction
{
    /// <summary>The map's world name.</summary>
    public required string Name { get; init; }

    /// <summary>What the map brings to the global tables.</summary>
    public MapContribution Contribution => new(Name, ContainerClasses, Rules is not null
        ? [.. Rules.Extraction.Models.SelectMany(model => model.Buttons).Select(button => button.AnimationContainer)
            .Concat([Rules.Hatches.Hatch.Unlock.AnimationContainer, Rules.Hatches.Hatch.Extract.AnimationContainer])
            .Concat(Rules.MultiProbes.Model is { } probe
                ? ((MultiProbeInteraction[])[probe.Summon, probe.Enter, probe.Abort, probe.Reenter]).SelectMany(use => (string?[])[use.AnimationContainer, use.DownedAnimationContainer])
                : []).OfType<string>()]
        : []);

    public required ImmutableArray<string> ContainerClasses { get; init; }

    // Null when only the tables a synthetic game can give are extracted.
    private MapRulesData? Rules { get; init; }

    /// <summary>The copies of levels the map gets for its player.</summary>
    public required ImmutableArray<LevelCopy> Copies { get; init; }

    /// <summary>The levels the map, or a level it gets a copy of, places as a whole.</summary>
    public required ImmutableArray<PlacedLevel> PlacedLevels { get; init; }

    /// <summary>The levels the map's cells place as a whole.</summary>
    public required ImmutableArray<PlacedLevel> CellLevels { get; init; }

    public required MapCollision Collision { get; init; }

    public required CollisionSummary Summary { get; init; }

    public required MapWorldData World { get; init; }

    public required MapAirNavigation AirNavigation { get; init; }

    public required MapGroundNavigation GroundNavigation { get; init; }

    public required VisibilityBlockerData Blockers { get; init; }

    public required MapLootAreaData LootAreas { get; init; }

    public required TimeSpan CollisionTime { get; init; }

    public required TimeSpan ReadTime { get; init; }

    /// <summary>Reads a map.</summary>
    /// <param name="archive">The game's archives.</param>
    /// <param name="profiles">The collision profiles.</param>
    /// <param name="layouts">The script layouts cooked blocks are read by.</param>
    /// <param name="name">The map's world name.</param>
    /// <param name="gameplay">Whether to read the gameplay tables.</param>
    /// <returns>The map.</returns>
    /// <exception cref="InvalidDataException">The map is not in the archives, or something of it does not decode.</exception>
    public static MapExtraction Read(GameArchive archive, CollisionProfiles profiles, ScriptLayouts layouts, string name, bool gameplay)
    {
        long start = Stopwatch.GetTimestamp();

        // Each map has its own cache: together the maps' packages would not fit in memory.
        PackageCache packages = PackageCache.FromArchive(archive);
        string mapPackage = archive.MapPackage(name);
        IReadOnlyList<string> streamingCells = archive.PackagePathsUnder($"{mapPackage}/{RuntimeCellMembers.GeneratedFolder}");
        MapLevels levels = streamingCells.Count > 0
            ? MapLevels.Read(packages, mapPackage, streamingCells)
            : MapLevels.ReadCopies(new MapRuleSources(packages, layouts), mapPackage);
        long collisionStart = Stopwatch.GetTimestamp();
        (MapCollision collision, CollisionSummary summary) = CollisionExtractor.Extract(packages, profiles, layouts, levels);
        TimeSpan collisionTime = Stopwatch.GetElapsedTime(collisionStart);
        MapWorldData world = MapWorldExtractor.Extract(packages, layouts, levels);
        return new MapExtraction
        {
            Name = name,
            ContainerClasses = [.. LootDefinitionExtractor.MapContainerClasses(packages, levels.Packages)],
            Collision = collision,
            Summary = summary,
            World = world,
            AirNavigation = OctreeNavigationReader.Read(packages, new ComponentReader(packages, levels.Places).Scenes, GameBuild.GameDataBuildId, levels),
            GroundNavigation = GroundNavigationReader.Read(packages, GameBuild.GameDataBuildId, levels,
                [.. Arcs.All.Select(arc => arc.GroundAgent).OfType<string>().Distinct(StringComparer.Ordinal)]),
            Blockers = VisibilityBlockerReader.Read(packages, GameBuild.GameDataBuildId, levels),
            LootAreas = MapWorldExtractor.ExtractLootAreas(packages, layouts, levels),
            Rules = gameplay ? MapRulesExtractor.Extract(packages, layouts, levels, world.World, levels.Copies.IsEmpty ? RoundConfigurationAssets.Regular : RoundConfigurationAssets.Onboarding) : null,
            Copies = levels.Copies,
            PlacedLevels = [.. levels.Placed.Concat(levels.PlacedInCopies).Select(level => level.Level).OrderBy(level => level.Package, StringComparer.Ordinal)],
            CellLevels = PlacedLevelReader.ReadCells(packages, levels.StreamingCells),
            CollisionTime = collisionTime,
            ReadTime = Stopwatch.GetElapsedTime(start),
        };
    }

    /// <summary>Writes the map's files and tables.</summary>
    /// <param name="writer">The game data writer.</param>
    public void Write(GameDataWriter writer)
    {
        writer.WriteFile(GameDataFiles.CollisionPath(Name), stream => MapCollisionFile.Write(stream, Collision));
        writer.WriteFile(GameDataFiles.AirNavigationPath(Name), stream => MapAirNavigationFile.Write(stream, AirNavigation));
        writer.WriteFile(GameDataFiles.GroundNavigationPath(Name), stream => MapGroundNavigationFile.Write(stream, GroundNavigation));
        writer.WriteFile(GameDataFiles.VisibilityBlockersPath(Name), stream => MapVisibilityBlockersFile.Write(stream, Blockers.Blockers));
        WriteWorld(writer);
        WriteLootAreas(writer);
        if (Rules is not null)
        {
            WriteRules(writer, Rules);
        }
    }

    /// <summary>Prints what was read and which components could not be decoded.</summary>
    /// <param name="output">Standard output.</param>
    public void Describe(TextWriter output)
    {
        output.WriteLine($"Map {Name}:");
        Summary.Write(output);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"World tables: {World.StreamingCells.Length:N0} streaming cells, {World.DataLayers.Length:N0} data layers, {World.LootSockets.Length:N0} loot sockets on {World.LootSocketMeshes.Length:N0} meshes, {World.LooseItemSockets.Length:N0} loose item sockets, {World.PlacedLoot.Length:N0} placed loot containers, {World.PlayerStarts.Length:N0} player starts, {World.Ladders.Length:N0} ladders, {World.ZiplineLines.Length:N0} ziplines, {World.ZiplineLaunchers.Length:N0} zipline launchers"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Air navigation: {(AirNavigation.Octrees.IsEmpty ? "no octree" : string.Join(", ", AirNavigation.Octrees.Select(octree => $"{octree.Name} ({octree.VoxelSize} cm voxels, depth {octree.Depth}, {octree.FirstChildren.Length:N0} nodes, {octree.Bricks.Length:N0} bricks)")))}"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Ground navigation: {(GroundNavigation.Meshes.IsEmpty ? "no mesh" : string.Join(", ", GroundNavigation.Meshes.Select(mesh => $"{mesh.Agent.Name} ({mesh.Polygons.Length:N0} polygons, {mesh.Links.Length:N0} links)")))}"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Visibility blockers: {Blockers.Blockers.Blockers.Length:N0} with {Blockers.Blockers.Tags.Length:N0} tags, {Blockers.Failures:N0} components not decoded"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Loot area tables: {LootAreas.PointsOfInterest.Length:N0} points of interest, {LootAreas.LootLimiters.Length:N0} loot limiters, {LootAreas.DynamicLootSpawners.Length:N0} dynamic loot spawners in {LootAreas.DynamicLootGroups.Length:N0} groups, {LootAreas.CarryableSpawners.Length:N0} carried object spawners in {LootAreas.CarryableGroups.Length:N0} groups, {LootAreas.CrashedArcSpawners.Length:N0} crashed ARC spawners in {LootAreas.CrashedArcGroups.Length:N0} groups, {LootAreas.DynamicLootValues.Length:N0} loot value groups"));
        if (Rules is not null)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Gameplay tables: {Rules.ArcSpawnNodes.Length:N0} ARC activity nodes, {Rules.Doors.Length:N0} doors, {Rules.ExploitPreventionAreas.Length:N0} exploit prevention areas, {Rules.SplinePaths.Length:N0} spline paths, {Rules.PlayableAreas.Length:N0} playable areas, {Rules.IndoorVolumes.Length:N0} indoor volumes, {Rules.DistantLandings.Sum(actor => actor.Landings.Length):N0} distant landings, {Rules.Rounds.Length:N0} round configurations, {Rules.LightingScenarios.Length:N0} lighting scenarios, {Rules.RoundLightingGroups.Length:N0} round lighting groups, {Rules.Extraction.Points.Length:N0} extraction points, {Rules.Hatches.Placements.Length:N0} raider hatches, {Rules.MultiProbes.Points.Length:N0} MultiProbe points, {Rules.QuestObjects.Length:N0} quest objects, {Rules.Lifts.Lifts.Length:N0} lifts"));
            foreach (SkippedLift lift in Rules.Lifts.Skipped)
            {
                output.WriteLine($"Warning: lift not extracted: {lift.Path}: {lift.Reason}");
            }
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Phase times: read in {ReadTime.TotalSeconds:F1} s (collision {CollisionTime.TotalSeconds:F1} s)"));
    }

    private void WriteWorld(GameDataWriter writer)
    {
        GameDataJsonContext json = GameDataJsonContext.Default;
        writer.WriteTable(MapTables.World(Name), [World.World], json.MapWorldObjects);
        writer.WriteTable(MapTables.StreamingCells(Name), World.StreamingCells, json.String);
        if (!Copies.IsEmpty)
        {
            writer.WriteTable(MapTables.LevelCopies(Name), Copies, json.LevelCopy);
        }

        if (!PlacedLevels.IsEmpty)
        {
            writer.WriteTable(MapTables.PlacedLevels(Name), PlacedLevels, json.PlacedLevel);
        }

        if (!CellLevels.IsEmpty)
        {
            writer.WriteTable(MapTables.CellLevels(Name), CellLevels, json.PlacedLevel);
        }

        writer.WriteTable(MapTables.DataLayers(Name), World.DataLayers, json.DataLayer);
        writer.WriteTable(MapTables.LootSocketMeshes(Name), World.LootSocketMeshes, json.LootSocketMesh);
        writer.WriteTable(MapTables.LootSockets(Name), World.LootSockets, json.LootSocket);
        writer.WriteTable(MapTables.LooseItemSockets(Name), World.LooseItemSockets, json.LooseItemSocket);
        writer.WriteTable(MapTables.PlacedLoot(Name), World.PlacedLoot, json.PlacedLootContainer);
        writer.WriteTable(MapTables.PlayerStarts(Name), World.PlayerStarts, json.PlayerStart);
        writer.WriteTable(MapTables.Ladders(Name), World.Ladders, json.LadderPlacement);
        writer.WriteTable(MapTables.LadderLogic(Name), World.LadderLogic is { } logic ? [logic] : [], json.ArchetypeClass);
        writer.WriteTable(MapTables.ZiplineLines(Name), World.ZiplineLines, json.ZiplinePlacement);
        writer.WriteTable(MapTables.ZiplineLaunchers(Name), World.ZiplineLaunchers, json.ActivatableZiplinePlacement);
    }

    private void WriteLootAreas(GameDataWriter writer)
    {
        GameDataJsonContext json = GameDataJsonContext.Default;
        writer.WriteTable(MapTables.PointsOfInterest(Name), LootAreas.PointsOfInterest, json.PointOfInterest);
        writer.WriteTable(MapTables.LootLimiters(Name), LootAreas.LootLimiters, json.LootLimiter);
        writer.WriteTable(MapTables.DynamicLootSpawners(Name), LootAreas.DynamicLootSpawners, json.DynamicLootSpawner);
        writer.WriteTable(MapTables.DynamicLootGroups(Name), LootAreas.DynamicLootGroups, json.DynamicLootGroupEntry);
        writer.WriteTable(MapTables.CarryableSpawners(Name), LootAreas.CarryableSpawners, json.DynamicLootSpawner);
        writer.WriteTable(MapTables.CarryableGroups(Name), LootAreas.CarryableGroups, json.DynamicLootGroupEntry);
        writer.WriteTable(MapTables.CrashedArcSpawners(Name), LootAreas.CrashedArcSpawners, json.DynamicLootSpawner);
        writer.WriteTable(MapTables.CrashedArcGroups(Name), LootAreas.CrashedArcGroups, json.DynamicLootGroupEntry);
        writer.WriteTable(MapTables.DynamicLootValues(Name), LootAreas.DynamicLootValues, json.DynamicLootValueGroup);
    }

    private void WriteRules(GameDataWriter writer, MapRulesData rules)
    {
        GameDataJsonContext json = GameDataJsonContext.Default;
        writer.WriteTable(MapTables.ArcSpawnNodes(Name), rules.ArcSpawnNodes, json.ArcSpawnNode);
        writer.WriteTable(MapTables.GameMode(Name), [rules.GameMode], json.MapGameMode);
        writer.WriteTable(MapTables.Doors(Name), rules.Doors, json.DoorPlacement);
        writer.WriteTable(MapTables.ExploitPreventionAreas(Name), rules.ExploitPreventionAreas, json.ExploitPreventionAreaPlacement);
        writer.WriteTable(MapTables.SplinePaths(Name), rules.SplinePaths, json.SplinePathPlacement);
        writer.WriteTable(MapTables.PlayableAreas(Name), rules.PlayableAreas, json.PlayableAreaPlacement);
        writer.WriteTable(MapTables.IndoorVolumes(Name), rules.IndoorVolumes, json.IndoorVolumePlacement);
        if (!rules.StormPoints.IsEmpty)
        {
            writer.WriteTable(MapTables.StormPoints(Name), rules.StormPoints, json.StormPoint);
        }

        if (!rules.FrigatePoses.IsEmpty)
        {
            writer.WriteTable(MapTables.FrigatePoses(Name), rules.FrigatePoses, json.FrigatePose);
        }

        if (rules.HiddenBunker is { } bunker)
        {
            writer.WriteTable(MapTables.HiddenBunker(Name), [bunker], json.HiddenBunker);
        }

        if (rules.Onboarding is { } onboarding)
        {
            writer.WriteTable(MapTables.Onboarding(Name), [onboarding], json.OnboardingRaid);
        }

        if (rules.BeaconPanels is { } beaconPanels)
        {
            writer.WriteTable(MapTables.BeaconPanels(Name), [beaconPanels], json.BeaconPanels);
        }

        if (rules.LaunchTowerBoxes is { } towerBoxes)
        {
            writer.WriteTable(MapTables.LaunchTowerBoxes(Name), [towerBoxes], json.LaunchTowerBoxes);
        }

        if (rules.Husks is { } husks)
        {
            writer.WriteTable(MapTables.Husks(Name), [husks], json.Husks);
        }

        if (rules.SupplyDepots is { } depots)
        {
            writer.WriteTable(MapTables.SupplyDepots(Name), [depots], json.SupplyDepots);
        }

        if (rules.FlashFreezes is { } freezes)
        {
            writer.WriteTable(MapTables.FlashFreezes(Name), [freezes], json.FlashFreezes);
        }

        if (!rules.IceBlockers.IsEmpty)
        {
            writer.WriteTable(MapTables.IceBlockers(Name), rules.IceBlockers, json.IceBlocker);
        }

        if (!rules.QuestObjects.IsEmpty)
        {
            writer.WriteTable(MapTables.QuestObjects(Name), rules.QuestObjects, json.QuestObject);
        }

        if (!rules.QuestAreas.IsEmpty)
        {
            writer.WriteTable(MapTables.QuestAreas(Name), rules.QuestAreas, json.QuestArea);
        }

        if (!rules.QuestPhotoTargets.IsEmpty)
        {
            writer.WriteTable(MapTables.QuestPhotoTargets(Name), rules.QuestPhotoTargets, json.QuestPhotoTarget);
        }

        if (!rules.BirdFlocks.IsEmpty)
        {
            writer.WriteTable(MapTables.BirdFlocks(Name), rules.BirdFlocks, json.BirdFlock);
        }

        if (!rules.Bridges.IsEmpty)
        {
            writer.WriteTable(MapTables.Bridges(Name), rules.Bridges, json.BridgeGroup);
        }

        if (!rules.Lifts.Lifts.IsEmpty)
        {
            writer.WriteTable(MapTables.Lifts(Name), rules.Lifts.Lifts, json.MovableLift);
        }

        writer.WriteTable(MapTables.PowerCircuits(Name), rules.PowerCircuits, json.PowerCircuit);
        writer.WriteTable(MapTables.PowerGenerators(Name), rules.PowerGenerators, json.PowerGenerator);
        if (!rules.PowerStations.IsEmpty)
        {
            writer.WriteTable(MapTables.PowerStations(Name), rules.PowerStations, json.PowerStation);
        }

        if (!rules.SignalCircuits.IsEmpty)
        {
            writer.WriteTable(MapTables.SignalCircuits(Name), rules.SignalCircuits, json.SignalCircuit);
        }
        writer.WriteTable(MapTables.Harvesters(Name), rules.Harvesters, json.Harvester);
        writer.WriteTable(MapTables.LandedExtractors(Name), rules.LandedExtractors, json.ExtractorLandings);
        if (!rules.ProbeLandings.IsEmpty)
        {
            writer.WriteTable(MapTables.ProbeLandings(Name), rules.ProbeLandings, json.ProbeLandings);
        }

        writer.WriteTable(MapTables.DistantLandings(Name), rules.DistantLandings, json.DistantLandingsPlacement);
        writer.WriteTable(MapTables.Rounds(Name), rules.Rounds, json.RoundConfiguration);
        writer.WriteTable(MapTables.LightingScenarios(Name), rules.LightingScenarios, json.LightingScenario);
        writer.WriteTable(MapTables.RoundLightingGroups(Name), rules.RoundLightingGroups, json.RoundLightingGroup);
        writer.WriteTable(MapTables.ExtractionModels(Name), rules.Extraction.Models, json.ExtractionPointModel);
        writer.WriteTable(MapTables.ExtractionPoints(Name), rules.Extraction.Points, json.ExtractionPointPlacement);
        writer.WriteTable(MapTables.ExtractionHatch(Name), [rules.Hatches.Hatch], json.ExtractionHatch);
        writer.WriteTable(MapTables.Hatches(Name), rules.Hatches.Placements, json.HatchPlacement);
        if (rules.MultiProbes.Model is not { } probe)
        {
            return;
        }

        writer.WriteTable(MapTables.MultiProbeModel(Name), [probe], json.MultiProbeModel);
        writer.WriteTable(MapTables.MultiProbes(Name), rules.MultiProbes.Points, json.MultiProbePlacement);
    }
}
