using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.World;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.World;
using static Ares.GameDataExtract.Tests.PropertyBlocks;

namespace Ares.GameDataExtract.Tests;

/// <summary>The levels a map places as a whole, read from made-up levels, and where that puts what they hold.</summary>
public sealed class PlacedLevelReaderTests
{
    private const string Map = "/Game/Maps/Test";
    private const string Cave = "/Game/Levels/LI_Cave_04";
    private const string CaveWorld = "LI_Cave_04";
    private const string Tower = "/Game/Levels/LI_Tower";
    private const string TowerWorld = "LI_Tower";

    [Fact]
    public void A_level_instance_gives_its_level_and_place()
    {
        ImmutableArray<LevelInstance> levels = Read(MapWith((Tower, TowerWorld), (Cave, CaveWorld)));

        Assert.Equal([new PlacedLevel(Cave, CaveWorld), new PlacedLevel(Tower, TowerWorld)], levels.Select(level => level.Level));
        Assert.Equal(new Vector3D(1000, 2000, 300), levels[0].Place.Translation);
        Assert.True(levels[0].Cell.IsBaseMap);
        Assert.Equal(Cave, levels[0].Cell.PackageName);
    }

    [Fact]
    public void A_map_without_one_has_none() => Assert.Empty(Read(MapWith()));

    [Fact]
    public void A_level_in_a_level_that_is_placed_itself_moves_with_it()
    {
        LevelInstance itself = new(new PlacedLevel(Map, "Test"), TransformMath.FromParts(new Vector3D(200000, 200000, 150000), default, Vector3D.One));

        LevelInstance level = Assert.Single(PlacedLevelReader.Read(new PackageCache(_ => null, _ => null), MapWith((Cave, CaveWorld)), itself));

        Assert.Equal(new Vector3D(201000, 202000, 150300), level.Place.Translation);
    }

    [Fact]
    public void A_level_placed_twice_is_refused() =>
        Assert.Contains("more than once", Assert.Throws<InvalidDataException>(() => Read(MapWith((Cave, CaveWorld), (Cave, CaveWorld)))).Message, StringComparison.Ordinal);

    [Fact]
    public void The_levels_of_the_cells_are_read_once_each()
    {
        Dictionary<string, CookedPackage> cells = new() { ["/One"] = MapWith((Tower, TowerWorld)), ["/Two"] = MapWith(), ["/Three"] = MapWith((Cave, CaveWorld), (Tower, TowerWorld)) };
        PackageCache packages = new(cells.GetValueOrDefault, _ => null);

        Assert.Equal([new PlacedLevel(Cave, CaveWorld), new PlacedLevel(Tower, TowerWorld)], PlacedLevelReader.ReadCells(packages, [.. cells.Keys, "/Missing"]));
    }

    [Fact]
    public void What_a_placed_level_holds_is_where_the_map_puts_it()
    {
        // The level is turned a quarter; the box hangs off the root of its actor, which alone is moved with the level.
        byte[] root = SyntheticLevels.SceneBlock(LevelInstanceComponentMembers.ScenePart, Vector(100, 0, 0), Vector(0, 0, 0));
        byte[] box =
        [
            .. Header(BoxComponentMembers.ScenePart + SceneComponentMembers.AttachParent, BoxComponentMembers.ScenePart + SceneComponentMembers.RelativeLocation),
            .. SyntheticLevels.ExportReference(SyntheticLevels.FirstExport + 1), .. Vector(10, 0, 0), .. new byte[ComponentNativeData.HeadSize],
        ];
        CookedPackage level = CookedPackage.Parse(SyntheticArchives.Package(Cave,
        [
            .. SyntheticLevels.WorldAndLevel,
            ("Crate_1", SyntheticLevels.PersistentLevel, PackageObjectIndex.FromScriptPath("/Script/Engine.Actor"), 0, []),
            ("Root", PackageObjectIndex.FromExport(SyntheticLevels.FirstExport), PackageObjectIndex.FromScriptPath(LevelInstanceComponentMembers.ClassPath), 0, root),
            ("Box", PackageObjectIndex.FromExport(SyntheticLevels.FirstExport), PackageObjectIndex.FromScriptPath(BoxComponentMembers.ClassPath), 0, box),
        ]));
        PackageCache packages = new(_ => null, _ => null);
        ZenExport component = level.Exports[SyntheticLevels.FirstExport + 2];

        Assert.Equal(new Vector3D(110, 0, 0), new ComponentReader(packages).Scenes.WorldTransform(level, component).Translation);
        Vector3D placed = new ComponentReader(packages, Read(MapWith((Cave, CaveWorld)))).Scenes.WorldTransform(level, component).Translation;
        Assert.Equal((1000, 2110, 300), (Math.Round(placed.X, 6), Math.Round(placed.Y, 6), Math.Round(placed.Z, 6)));
    }

    [Fact]
    public void Cell_names_keep_placed_level_packages_and_reject_unknown_ones()
    {
        HashSet<string> placed = new(StringComparer.Ordinal) { Cave };

        Assert.Equal(string.Empty, MapCells.Name(new MapCell(Map, []), Map, placed));
        Assert.Equal("Cell_0", MapCells.Name(new MapCell($"{Map}/_Generated_/Cell_0", []), Map, placed));
        Assert.Equal(Cave, MapCells.Name(new MapCell(Cave, []), Map, placed));
        Assert.Throws<InvalidDataException>(() => MapCells.Name(new MapCell(Tower, []), Map, placed));
    }

    private static ImmutableArray<LevelInstance> Read(CookedPackage map) => PlacedLevelReader.Read(new PackageCache(_ => null, _ => null), map);

    // A persistent level that places the levels, each at the same place and turned a quarter.
    private static CookedPackage MapWith(params (string Package, string World)[] placed)
    {
        List<(string, PackageObjectIndex, PackageObjectIndex, ulong, byte[])> exports = [.. SyntheticLevels.WorldAndLevel];
        int firstName = 1 + exports.Count + (2 * placed.Length);
        foreach ((int index, _) in placed.Index())
        {
            int actor = exports.Count;
            byte[] block =
            [
                .. Header(0, 1), .. SyntheticLevels.ExportReference(actor + 1), .. Name(firstName + (2 * index)), .. Name(firstName + (2 * index) + 1), .. new byte[sizeof(int)],
            ];
            exports.Add(($"LevelInstance_{index}", SyntheticLevels.PersistentLevel, PackageObjectIndex.FromScriptPath(LevelInstanceMembers.ClassPath), 0, block));
            exports.Add(("Root", PackageObjectIndex.FromExport(actor), PackageObjectIndex.FromScriptPath(LevelInstanceComponentMembers.ClassPath), 0,
                SyntheticLevels.SceneBlock(LevelInstanceComponentMembers.ScenePart, Vector(1000, 2000, 300), Vector(0, 90, 0))));
        }

        return CookedPackage.Parse(SyntheticArchives.Package(Map, exports, extraNames: [.. placed.SelectMany(level => (string[])[level.Package, level.World])]));
    }
}
