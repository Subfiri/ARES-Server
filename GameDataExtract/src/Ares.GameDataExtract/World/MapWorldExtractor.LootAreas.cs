using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Cells;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Scripts;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>The loot area tables of one map (see <see cref="MapWorldExtractor.ExtractLootAreas"/>).</summary>
/// <param name="PointsOfInterest">The named areas, with their loot value.</param>
/// <param name="LootLimiters">The loot placement limiters.</param>
/// <param name="DynamicLootSpawners">The spawners of free-standing loot containers.</param>
/// <param name="DynamicLootGroups">The activity groups that pick which spawners run.</param>
/// <param name="CarryableSpawners">The spawners of objects raiders carry.</param>
/// <param name="CarryableGroups">The activity groups that pick which of those run.</param>
/// <param name="CrashedArcSpawners">The spawners of crashed ARCs.</param>
/// <param name="CrashedArcGroups">The activity groups that pick which of those run.</param>
/// <param name="DynamicLootValues">The activity groups that pick which named areas get another loot value.</param>
internal sealed record MapLootAreaData(
    ImmutableArray<PointOfInterest> PointsOfInterest,
    ImmutableArray<LootLimiter> LootLimiters,
    ImmutableArray<DynamicLootSpawner> DynamicLootSpawners,
    ImmutableArray<DynamicLootGroupEntry> DynamicLootGroups,
    ImmutableArray<DynamicLootSpawner> CarryableSpawners,
    ImmutableArray<DynamicLootGroupEntry> CarryableGroups,
    ImmutableArray<DynamicLootSpawner> CrashedArcSpawners,
    ImmutableArray<DynamicLootGroupEntry> CrashedArcGroups,
    ImmutableArray<DynamicLootValueGroup> DynamicLootValues);

internal static partial class MapWorldExtractor
{
    /// <summary>
    /// Extracts the loot area tables of map package <paramref name="mapPackage"/>: points of interest, loot placement
    /// limiters and the spawners of loot, of carried objects and of crashed ARCs, with the activity groups that act on them. Member chains of the script
    /// classes come from <paramref name="layouts"/>.
    /// </summary>
    /// <param name="packages">The game's packages.</param>
    /// <param name="layouts">The script layouts.</param>
    /// <param name="mapPackage">The map package.</param>
    /// <param name="cellPackages">The map's generated cell packages.</param>
    /// <param name="dataLayers">The map's data layers; every layer a cell names must be one of them.</param>
    /// <param name="placedLevels">The levels the map places as a whole, if any.</param>
    /// <exception cref="InvalidDataException">The map, a cell, an actor or a script class the tables need does not decode.</exception>
    public static MapLootAreaData ExtractLootAreas(PackageCache packages, ScriptLayouts layouts, string mapPackage, IReadOnlyList<string> cellPackages,
        IReadOnlyList<DataLayer> dataLayers, IReadOnlyList<LevelInstance>? placedLevels = null)
    {
        IReadOnlyList<LevelInstance> placed = placedLevels ?? [];
        CookedPackage level = packages.Load(mapPackage) ?? throw new InvalidDataException($"The map package {mapPackage} is not in the game archives");
        IReadOnlyList<MapCell> cells = [.. MapCellReader.ReadCells(level, [mapPackage, .. cellPackages], dataLayers), .. placed.Select(instance => instance.Cell)];
        SceneResolver scenes = new ComponentReader(packages, placed).Scenes;
        LootLimiterReader limiters = new(scenes, layouts, mapPackage, placed);
        DynamicLootSpawnerReader spawners = new(scenes, new CarryableClasses(packages, layouts), layouts, mapPackage, placed);
        BuriedSpawnerReader buried = new(new MapRuleSources(packages, layouts), scenes, mapPackage, dataLayers, placed);
        PointOfInterestReader areas = new(scenes, layouts);
        List<CookedPackage> levels = [];
        foreach (MapCell cell in cells)
        {
            CookedPackage package = packages.Load(cell.PackageName) ?? throw new InvalidDataException($"{cell.PackageName} is not in the game archives");
            limiters.ReadCell(cell, package);
            spawners.ReadCell(cell, package);
            buried.ReadCell(cell, package);
            areas.ReadCell(cell, package);
            levels.Add(package);
        }

        ImmutableArray<DynamicLootSpawner> spawnerRows = spawners.Build(buried.Rows);
        ImmutableArray<DynamicLootSpawner> carryableRows = spawners.BuildCarryables();
        ImmutableArray<DynamicLootSpawner> crashedArcRows = spawners.BuildCrashedArcs();
        ActivityTreeLoot groups = new ActivityTreeReader(layouts, mapPackage).Read(levels, spawnerRows, carryableRows, crashedArcRows, areas.LootValueOf);
        return new MapLootAreaData(areas.Build(), limiters.Build(packages), spawnerRows, groups.Spawners, carryableRows, groups.Carryables, crashedArcRows, groups.CrashedArcs,
            groups.LootValues);
    }
}
