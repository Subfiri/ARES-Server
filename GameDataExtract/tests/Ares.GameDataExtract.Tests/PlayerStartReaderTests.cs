using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.World;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.World;
using static Ares.GameDataExtract.Tests.PropertyBlocks;
using static Ares.GameDataExtract.Tests.SyntheticLevels;

namespace Ares.GameDataExtract.Tests;

/// <summary>Player starts read from a made-up persistent level.</summary>
public sealed class PlayerStartReaderTests
{
    private const string MapPath = "/Game/Synthetic/Maps/Test";

    [Fact]
    public void A_leaning_start_keeps_its_whole_rotation_and_its_data_layer()
    {
        PlayerStart read = Read(new ComponentReader(NoPackages).Scenes);

        Assert.Equal((new Vector3D(100, 200, 300), new Rotator(3.786, -83.5, 0.332)), (read.RootLocation, read.RootRotation));
        Assert.Equal("DataLayer_A", read.DataLayer);
    }

    [Fact]
    public void A_start_in_a_level_the_map_places_is_where_that_puts_it()
    {
        LevelInstance placed = new(new PlacedLevel(MapPath, "Test"), TransformMath.FromParts(new Vector3D(200000, 200000, 150000), default, Vector3D.One));

        PlayerStart read = Read(new ComponentReader(NoPackages, [placed]).Scenes);

        Assert.Equal((new Vector3D(200100, 200200, 150300), new Rotator(3.786, -83.5, 0.332)), (read.RootLocation, read.RootRotation));
    }

    private static PackageCache NoPackages => new(_ => null, _ => null);

    private static PlayerStart Read(SceneResolver scenes)
    {
        byte[] start =
        [
            .. Header(EmbarkPlayerStartMembers.CapsuleComponent, EmbarkPlayerStartMembers.RootComponent), .. ExportReference(FirstExport + 1), .. ExportReference(FirstExport + 1),
            .. ActorTrailer("EmbarkPlayerStart"),
        ];
        CookedPackage level = CookedPackage.Parse(SyntheticArchives.Package(MapPath,
        [
            .. WorldAndLevel,
            ("Start_1", PersistentLevel, PackageObjectIndex.FromScriptPath(EmbarkPlayerStartMembers.ClassPath), 0, start),
            ("CollisionCapsule", PackageObjectIndex.FromExport(FirstExport), PackageObjectIndex.FromScriptPath(CapsuleComponentMembers.ClassPath), 0,
                SceneBlock(CapsuleComponentMembers.ScenePart, Vector(100, 200, 300), Vector(3.786, -83.5, 0.332))),
        ]));

        return Assert.Single(PlayerStartReader.Read(new MapCell(MapPath, ["DataLayer_A"]), level, scenes));
    }
}
