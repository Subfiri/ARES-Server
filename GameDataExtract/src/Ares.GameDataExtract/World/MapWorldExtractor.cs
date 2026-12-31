using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Scripts;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>The world tables of one map (see <see cref="MapWorldExtractor"/>).</summary>
/// <param name="World">The map's persistent world objects.</param>
/// <param name="StreamingCells">The map's generated cell packages, in ordinal order.</param>
/// <param name="DataLayers">The map's runtime data layers, ordered by name.</param>
/// <param name="LootSocketMeshes">The meshes that carry loot container sockets, by path.</param>
/// <param name="LootSockets">The loot container sockets.</param>
/// <param name="LooseItemSockets">The loose item sockets.</param>
/// <param name="PlacedLoot">The loot container actors the map places.</param>
/// <param name="PlayerStarts">The authored player starts of the persistent level and the cells.</param>
/// <param name="Ladders">The climbable ladders placed in the persistent level and the cells.</param>
/// <param name="LadderLogic">The class the server spawns for each ladder that names none of its own, with its class default; none without ladders.</param>
/// <param name="ZiplineLines">The rideable ziplines placed in the persistent level and the cells.</param>
/// <param name="ZiplineLaunchers">The zipline launchers placed in the persistent level and the cells.</param>
internal sealed record MapWorldData(
    MapWorldObjects World,
    ImmutableArray<string> StreamingCells,
    ImmutableArray<DataLayer> DataLayers,
    ImmutableArray<LootSocketMesh> LootSocketMeshes,
    ImmutableArray<LootSocket> LootSockets,
    ImmutableArray<LooseItemSocket> LooseItemSockets,
    ImmutableArray<PlacedLootContainer> PlacedLoot,
    ImmutableArray<PlayerStart> PlayerStarts,
    ImmutableArray<LadderPlacement> Ladders,
    ArchetypeClass? LadderLogic,
    ImmutableArray<ZiplinePlacement> ZiplineLines,
    ImmutableArray<ActivatableZiplinePlacement> ZiplineLaunchers);

/// <summary>
/// Extracts a World Partition map's world tables from its map package and generated cell packages: the persistent world
/// objects, the cell list, the loot container and loose item sockets, the placed loot containers, the player starts, the ladders and the
/// ziplines.
/// </summary>
internal static partial class MapWorldExtractor
{
    /// <summary>Extracts a map's world tables.</summary>
    /// <param name="packages">The game's packages.</param>
    /// <param name="layouts">The script layouts cooked blocks are read by.</param>
    /// <param name="levels">The map's levels.</param>
    /// <exception cref="InvalidDataException">The map, a cell or a component the tables need does not decode.</exception>
    public static MapWorldData Extract(PackageCache packages, ScriptLayouts layouts, MapLevels levels)
    {
        MapWorldObjects world = MapWorldReader.Read(levels.Persistent);
        ComponentReader components = new(packages, levels.Places);
        LootSocketReader sockets = new(components, packages, levels.MapPackage);
        MapRuleSources sources = new(packages, layouts);
        PlacedLootReader placed = new(sources, components.Scenes, levels.MapPackage);
        LadderReader ladders = new(sources, components.Scenes);
        ZiplineReader ziplines = new(sources, components.Scenes);
        ImmutableArray<PlayerStart>.Builder starts = ImmutableArray.CreateBuilder<PlayerStart>();
        foreach (MapCell cell in levels.Cells)
        {
            CookedPackage package = packages.Load(cell.PackageName) ?? throw new InvalidDataException($"{cell.PackageName} is not in the game archives");
            sockets.ReadCell(cell, package);
            placed.ReadCell(cell, package);
            ladders.ReadCell(cell, package);
            ziplines.ReadCell(cell, package);
            starts.AddRange(PlayerStartReader.Read(cell, package, components.Scenes));
        }

        (ImmutableArray<LootSocketMesh> meshes, ImmutableArray<LootSocket> socketRows, ImmutableArray<LooseItemSocket> looseRows) = sockets.Build();
        (ImmutableArray<LadderPlacement> ladderRows, ArchetypeClass? ladderLogic) = ladders.Build();
        (ImmutableArray<ZiplinePlacement> lines, ImmutableArray<ActivatableZiplinePlacement> launchers) = ziplines.Build();
        return new MapWorldData(
            world,
            levels.StreamingCells,
            levels.DataLayers,
            meshes,
            socketRows,
            looseRows,
            placed.Build(),
            starts.ToImmutable(),
            ladderRows,
            ladderLogic,
            lines,
            launchers);
    }
}
