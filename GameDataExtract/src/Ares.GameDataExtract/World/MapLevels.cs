using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Cells;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>The levels a map is made of, which the readers of its tables go through.</summary>
/// <remarks>
/// A map has streaming cells, or copies of levels (<see cref="LevelCopy"/>). Everything the readers find in a copy is moved
/// to the place the map's first player gets, as if the map placed it there itself: a Raid process runs one raid with one
/// copy, its other tables, its collision and its navigation are all in world coordinates, and nothing has to know then which
/// numbers are still a level's own. A place holds no rotation or scale, so all there is to moving is an addition, and one
/// of doubles: 2 km from the world's origin they still tell places 10⁻⁹ cm apart.
/// </remarks>
/// <param name="Persistent">The map package: its persistent level.</param>
/// <param name="StreamingCells">The map's generated cell packages, in ordinal order.</param>
/// <param name="DataLayers">The map's data layers, ordered by name.</param>
/// <param name="Placed">The levels the persistent level places as a whole. Only some tables list what they hold.</param>
/// <param name="Cells">The levels every table is read from: the persistent level first, then the others with their data layers.</param>
internal sealed record MapLevels(
    CookedPackage Persistent,
    ImmutableArray<string> StreamingCells,
    ImmutableArray<DataLayer> DataLayers,
    ImmutableArray<LevelInstance> Placed,
    ImmutableArray<MapCell> Cells)
{
    /// <summary>The copies of levels the map gets for its player; none on a map with streaming cells.</summary>
    public ImmutableArray<LevelCopy> Copies { get; private init; } = [];

    /// <summary>The levels those copies place as a whole; <see cref="Cells"/> has them too.</summary>
    public ImmutableArray<LevelInstance> PlacedInCopies { get; private init; } = [];

    /// <summary>Every level that is not at the world's origin, with its place.</summary>
    public ImmutableArray<LevelInstance> Places => [.. Placed, .. Copies.Select(Instance), .. PlacedInCopies];

    /// <summary>The map package's name.</summary>
    public string MapPackage => Persistent.Name;

    /// <summary>The map's name: the last segment of its package.</summary>
    public string MapName => MapPackage[(MapPackage.LastIndexOf('/') + 1)..];

    /// <summary>The packages of the levels every table is read from, the map package first.</summary>
    public IEnumerable<string> Packages => Cells.Select(cell => cell.PackageName);

    /// <summary>The levels of the World Partition map <paramref name="mapPackage"/> with the generated cells <paramref name="streamingCells"/>.</summary>
    /// <param name="packages">The game's packages.</param>
    /// <param name="mapPackage">The map package.</param>
    /// <param name="streamingCells">The map's generated cell packages, in ordinal order.</param>
    /// <exception cref="InvalidDataException">The map is not in the game archives, or its data layers, its cells or the levels it places do not decode.</exception>
    public static MapLevels Read(PackageCache packages, string mapPackage, IReadOnlyList<string> streamingCells)
    {
        CookedPackage persistent = packages.Load(mapPackage) ?? throw new InvalidDataException($"The map package {mapPackage} is not in the game archives");
        ImmutableArray<DataLayer> dataLayers = DataLayerReader.Read(packages, persistent);
        return new MapLevels(persistent, [.. streamingCells], dataLayers, PlacedLevelReader.Read(packages, persistent),
            [.. MapCellReader.ReadCells(persistent, [mapPackage, .. streamingCells], dataLayers)]);
    }

    /// <summary>The levels of the map <paramref name="mapPackage"/>, which has no streaming cells: its persistent level and copies of others.</summary>
    /// <param name="sources">The game's packages and script layouts.</param>
    /// <param name="mapPackage">The map package.</param>
    /// <exception cref="InvalidDataException">The map is not in the game archives, or its game mode copies no levels.</exception>
    public static MapLevels ReadCopies(MapRuleSources sources, string mapPackage)
    {
        CookedPackage persistent = sources.Load(mapPackage);
        ImmutableArray<LevelCopy> copies = LevelCopyReader.Read(sources, persistent);
        ImmutableArray<LevelInstance> placed = [.. copies.SelectMany(copy => PlacedLevelReader.Read(sources.Packages, sources.Load(copy.Package), Instance(copy)))];
        return new MapLevels(persistent, [], [], PlacedLevelReader.Read(sources.Packages, persistent),
            [new MapCell(mapPackage, []), .. copies.Select(copy => Instance(copy).Cell), .. placed.Select(level => level.Cell)])
        {
            Copies = copies,
            PlacedInCopies = placed,
        };
    }

    private static LevelInstance Instance(LevelCopy copy) =>
        new(new PlacedLevel(copy.Package, copy.WorldName), TransformMath.FromParts(copy.Location, default, Vector3D.One));
}
