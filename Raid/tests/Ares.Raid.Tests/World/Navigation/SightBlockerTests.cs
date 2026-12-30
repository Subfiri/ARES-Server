using System.Collections.Frozen;
using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.World.Sight;
using Ares.Structs.Core;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;

namespace Ares.Raid.Tests.World.Navigation;

public sealed class SightBlockerTests
{
    private const string Small = GameNames.SocketTags.AiVisibilityBlocker + ".Sphere.Small";
    private const string Bush = GameNames.SocketTags.AiVisibilityBlocker + ".Bush_01_A";

    private static readonly VisibilityBlockerRadii s_radii = new(100,
        new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) { ["Sphere.Small"] = 50 }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase));

    [Fact]
    public void A_sight_line_crosses_the_chord_of_each_sphere_and_overlaps_count_once()
    {
        // A small sphere scaled by 2 (radius 100) at the origin, a default-sized one (radius 100) overlapping it, and one far off.
        VisibilityBlockerIndex index = new(Blockers(
            new VisibilityBlocker(0, MapVisibilityBlockers.BaseMap, Vector3.Zero, new Vector3(2, 1, 1)),
            new VisibilityBlocker(1, MapVisibilityBlockers.BaseMap, new Vector3(150, 0, 0), Vector3.One),
            new VisibilityBlocker(1, MapVisibilityBlockers.BaseMap, new Vector3(0, 50000, 0), Vector3.One)), s_radii);
        Assert.Equal(3, index.Count);

        Assert.Equal(200, index.CrossedLength(new Vector3D(-1000, 0, 0), new Vector3D(-1000 + 1100, 0, 0)), 6);
        Assert.Equal(350, index.CrossedLength(new Vector3D(-1000, 0, 0), new Vector3D(1000, 0, 0)), 6);
        Assert.Equal(350, index.CrossedLength(new Vector3D(1000, 0, 0), new Vector3D(-1000, 0, 0)), 6);
        Assert.Equal(0, index.CrossedLength(new Vector3D(-1000, 300, 0), new Vector3D(1000, 300, 0)));
        Assert.Equal(0, index.CrossedLength(new Vector3D(-1000, 0, 0), new Vector3D(-500, 0, 0)));
        // From inside a sphere the line counts from where it starts; a chord off-centre is shorter.
        Assert.Equal(100, index.CrossedLength(new Vector3D(0, 0, 0), new Vector3D(0, 0, 1000)), 6);
        Assert.Equal(2 * Math.Sqrt((100 * 100) - (50 * 50) - (60 * 60)), index.CrossedLength(new Vector3D(-50, 60, -2000), new Vector3D(-50, 60, 2000)), 6);
        // Across many grid columns.
        Assert.Equal(200, index.CrossedLength(new Vector3D(0, 60000, 0), new Vector3D(0, 40000, 0)), 6);
    }

    [Fact]
    public void Blockers_of_data_layers_the_raid_does_not_load_are_left_out()
    {
        MapVisibilityBlockers blockers = new(GameBuild.GameDataBuildId, "Test_P", [Small, Bush], ["DL_Event"],
            [new VisibilityBlocker(1, 0, Vector3.Zero, Vector3.One)]);
        Assert.Equal(0, new VisibilityBlockerIndex(blockers, s_radii).CrossedLength(new Vector3D(-1000, 0, 0), new Vector3D(1000, 0, 0)));
        Assert.Equal(200, new VisibilityBlockerIndex(blockers, s_radii, ["DL_Event"]).CrossedLength(new Vector3D(-1000, 0, 0), new Vector3D(1000, 0, 0)), 6);
    }

    [Fact]
    public void An_empty_blocker_index_reports_zero_count_and_zero_crossed_length()
    {
        VisibilityBlockerIndex empty = new(Blockers(), s_radii);
        Assert.Equal(0, empty.Count);
        Assert.Equal(0, empty.CrossedLength(new Vector3D(-1000, 0, 0), new Vector3D(1000, 0, 0)));
    }

    [RealDataFact]
    public void The_dam_s_blockers_answer_sight_lines_fast_enough_for_every_arc_and_player()
    {
        Common.GameData.MapData dam = RealGameData.Dam;
        VisibilityBlockerIndex index = new(dam.VisibilityBlockers, ShippedContent.Value.VisibilityBlockers(RealGameData.Data));
        Assert.InRange(index.Count, 30_000, 60_000);

        // Sight lines of up to 60 m from above each bush to around it: most cross some bush.
        VisibilityBlocker[] bushes = [.. dam.VisibilityBlockers.Blockers.Where(blocker => blocker.DataLayer == MapVisibilityBlockers.BaseMap).Take(2000)];
        Random random = new(5);
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        int crossing = bushes.Count(bush =>
        {
            Vector3D target = new(bush.Location.X, bush.Location.Y, bush.Location.Z);
            double angle = random.NextDouble() * 2 * Math.PI;
            Vector3D eye = new(target.X + (Math.Cos(angle) * 6000), target.Y + (Math.Sin(angle) * 6000), target.Z + 1000);
            return index.CrossedLength(eye, target) > 0;
        });

        Assert.Equal(bushes.Length, crossing);
        Assert.True(watch.Elapsed.TotalMilliseconds / bushes.Length < 0.2, $"{watch.Elapsed.TotalMilliseconds / bushes.Length:0.000} ms per sight line");
    }

    private static MapVisibilityBlockers Blockers(params VisibilityBlocker[] blockers) =>
        new(GameBuild.GameDataBuildId, "Test_P", [Small, Bush], [], [.. blockers]);
}
