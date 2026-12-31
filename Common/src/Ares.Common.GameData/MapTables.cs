using Ares.Structs.Game.World;

namespace Ares.Common.GameData;

/// <summary>
/// File names of the per-map JSON tables (in <c>maps/&lt;map&gt;/</c>, see <see cref="GameDataFiles.MapFile"/>) and
/// their row types in <see cref="GameDataJsonContext"/>.
/// </summary>
public static partial class MapTables
{
    /// <summary>The map's persistent world objects (<see cref="MapWorldObjects"/>), one row.</summary>
    /// <param name="mapName">The map's world name, for example <c>TheDam_02_P</c>.</param>
    public static string World(string mapName) => GameDataFiles.MapFile(mapName, "world.json");

    /// <summary>The map's generated World Partition cell packages (strings), in ordinal order.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string StreamingCells(string mapName) => GameDataFiles.MapFile(mapName, "streaming-cells.json");

    /// <summary>
    /// The copies of levels a map without streaming cells gets for its player (<see cref="LevelCopy"/>), in the order the
    /// client loads them; missing on every other map. The map's other tables name such a level by its package, and what they
    /// list from it is where this copy puts it.
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string LevelCopies(string mapName) => GameDataFiles.MapFile(mapName, "level-copies.json");

    /// <summary>What only the onboarding raid has (<see cref="OnboardingRaid"/>), one row; missing on every other map.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string Onboarding(string mapName) => GameDataFiles.MapFile(mapName, "onboarding.json");

    /// <summary>
    /// The levels the map's persistent level, or a level it gets a copy of (<see cref="LevelCopies"/>), places as a whole
    /// (<see cref="PlacedLevel"/>), ordered by package (ordinal); missing on a map without any.
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string PlacedLevels(string mapName) => GameDataFiles.MapFile(mapName, "placed-levels.json");

    /// <summary>
    /// The levels the map's cells place as a whole (<see cref="PlacedLevel"/>), each once, ordered by package (ordinal): the
    /// Frigate, in the data layer of its map condition. Missing on a map without any.
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string CellLevels(string mapName) => GameDataFiles.MapFile(mapName, "cell-levels.json");

    /// <summary>The map's runtime data layers (<see cref="DataLayer"/>), ordered by name (ordinal).</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string DataLayers(string mapName) => GameDataFiles.MapFile(mapName, "data-layers.json");

    /// <summary>
    /// The static meshes that carry the map's loot container sockets (<see cref="LootSocketMesh"/>), ordered by path (ordinal);
    /// <see cref="LootSocket.Mesh"/> indexes this table.
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string LootSocketMeshes(string mapName) => GameDataFiles.MapFile(mapName, "loot-socket-meshes.json");

    /// <summary>
    /// The map's loot container sockets (<see cref="LootSocket"/>), ordered by cell, actor, component and socket name (ordinal).
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string LootSockets(string mapName) => GameDataFiles.MapFile(mapName, "loot-sockets.json");

    /// <summary>
    /// The map's loose item sockets (<see cref="LooseItemSocket"/>), ordered by cell, actor, component and socket name (ordinal).
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string LooseItemSockets(string mapName) => GameDataFiles.MapFile(mapName, "loose-item-sockets.json");

    /// <summary>
    /// The loot container actors the map places itself (<see cref="PlacedLootContainer"/>), ordered by cell and actor name (ordinal).
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string PlacedLoot(string mapName) => GameDataFiles.MapFile(mapName, "placed-loot.json");

    /// <summary>The authored player starts of the map's persistent level and cells (<see cref="PlayerStart"/>), in export order.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string PlayerStarts(string mapName) => GameDataFiles.MapFile(mapName, "player-starts.json");

    /// <summary>The climbable ladders the map's cells place (<see cref="LadderPlacement"/>), ordered by cell and actor name (ordinal).</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string Ladders(string mapName) => GameDataFiles.MapFile(mapName, "ladders.json");

    /// <summary>
    /// The class the server spawns to make a ladder climbable, with its class default (<see cref="ArchetypeClass"/>), for each
    /// ladder that names none of its own (<see cref="LadderPlacement.Logic"/>): one row, none for a map without ladders.
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string LadderLogic(string mapName) => GameDataFiles.MapFile(mapName, "ladder-logic.json");

    /// <summary>The rideable ziplines the map's cells place (<see cref="ZiplinePlacement"/>), ordered by cell and actor name (ordinal).</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string ZiplineLines(string mapName) => GameDataFiles.MapFile(mapName, "zipline-lines.json");

    /// <summary>
    /// The zipline launchers the map's cells place (<see cref="ActivatableZiplinePlacement"/>), ordered by cell and actor name
    /// (ordinal).
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string ZiplineLaunchers(string mapName) => GameDataFiles.MapFile(mapName, "zipline-launchers.json");

    /// <summary>
    /// The map's points of interest (<see cref="PointOfInterest"/>): its named areas with the loot value the map shows,
    /// ordered by actor name (ordinal).
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string PointsOfInterest(string mapName) => GameDataFiles.MapFile(mapName, "points-of-interest.json");

    /// <summary>The map's loot placement limiters (<see cref="LootLimiter"/>), ordered by cell and actor name (ordinal).</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string LootLimiters(string mapName) => GameDataFiles.MapFile(mapName, "loot-limiters.json");

    /// <summary>
    /// The map's spawners of free-standing loot containers (<see cref="DynamicLootSpawner"/>), ordered by cell and actor
    /// name (ordinal); <see cref="DynamicLootGroupEntry.Spawners"/> indexes this table.
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string DynamicLootSpawners(string mapName) => GameDataFiles.MapFile(mapName, "dynamic-loot-spawners.json");

    /// <summary>
    /// The groups that pick which of the map's dynamic loot spawners run (<see cref="DynamicLootGroupEntry"/>), ordered by
    /// activity container.
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string DynamicLootGroups(string mapName) => GameDataFiles.MapFile(mapName, "dynamic-loot-groups.json");

    /// <summary>
    /// The map's spawners of objects raiders carry (<see cref="GameTables.Carryables"/>), in the form of
    /// <see cref="DynamicLootSpawners"/>.
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string CarryableSpawners(string mapName) => GameDataFiles.MapFile(mapName, "carryable-spawners.json");

    /// <summary>The groups that pick which of those spawners run, in the form of <see cref="DynamicLootGroups"/>.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string CarryableGroups(string mapName) => GameDataFiles.MapFile(mapName, "carryable-groups.json");

    /// <summary>The map's spawners of crashed ARCs (<see cref="GameTables.CrashedArcs"/>), in the form of <see cref="DynamicLootSpawners"/>.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string CrashedArcSpawners(string mapName) => GameDataFiles.MapFile(mapName, "crashed-arc-spawners.json");

    /// <summary>The groups that pick which of those spawners run, in the form of <see cref="DynamicLootGroups"/>.</summary>
    /// <param name="mapName">The map's world name.</param>
    public static string CrashedArcGroups(string mapName) => GameDataFiles.MapFile(mapName, "crashed-arc-groups.json");

    /// <summary>
    /// The groups that pick which of the map's points of interest get another loot value for a raid
    /// (<see cref="DynamicLootValueGroup"/>), ordered by activity container; a directory without the table has none.
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string DynamicLootValues(string mapName) => GameDataFiles.MapFile(mapName, "dynamic-loot-values.json");

    /// <summary>
    /// The nodes of the map's activity tree that pick its ARC spawners (<see cref="ArcSpawnNode"/>), in the map's order;
    /// <see cref="ArcSpawnNode.Subnodes"/> indexes this table. Every subnode takes part in a node's draw, so those that lead
    /// to no spawner are listed too, without subnodes and containers.
    /// </summary>
    /// <param name="mapName">The map's world name.</param>
    public static string ArcSpawnNodes(string mapName) => GameDataFiles.MapFile(mapName, "arc-spawn-nodes.json");
}
