using System.Numerics;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.Tests.World.Navigation;

public sealed class GroundNavigationTests
{
    // A floor of 10 m by 10 m with a wall from (400, 0) to (600, 800).
    private static readonly GroundNavigationMesh s_walled = SyntheticGround.Build(
    [
        SyntheticGround.Rectangle(0, 0, 400, 800), SyntheticGround.Rectangle(0, 800, 400, 1000), SyntheticGround.Rectangle(400, 800, 600, 1000),
        SyntheticGround.Rectangle(600, 800, 1000, 1000), SyntheticGround.Rectangle(600, 0, 1000, 800),
    ]);

    [Fact]
    public void A_way_goes_around_the_wall_through_its_corners()
    {
        GroundNavigation navigation = new(new GroundMesh(s_walled));

        Assert.Equal([new Vector3D(400, 800, 0), new Vector3D(600, 800, 0), new Vector3D(900, 100, 0)], navigation.Find(new Vector3D(100, 100, 0), new Vector3D(900, 100, 0)));
        Assert.Equal([new Vector3D(600, 800, 0), new Vector3D(400, 800, 0), new Vector3D(100, 100, 0)], navigation.Find(new Vector3D(900, 100, 0), new Vector3D(100, 100, 0)));
        Assert.Equal(4, navigation.Expansions);
    }

    [Fact]
    public void A_clear_way_is_straight()
    {
        GroundNavigation navigation = new(new GroundMesh(Squares(8, 8, (_, _) => false)));

        Assert.Equal([new Vector3D(1510, 1130, 0)], navigation.Find(new Vector3D(30, 70, 0), new Vector3D(1510, 1130, 0)));
        Assert.Equal([new Vector3D(150, 20, 0)], navigation.Find(new Vector3D(30, 70, 0), new Vector3D(150, 20, 0)));
        Assert.Equal(0, navigation.Expansions);
    }

    [Fact]
    public void A_way_stays_on_the_mesh_and_a_finder_can_be_used_again()
    {
        // Every fourth column is a wall with its gap at one end, then at the other.
        GroundNavigationMesh mesh = Squares(16, 8, (column, row) => column % 4 == 3 && row != (column % 8 == 3 ? 7 : 0));
        GroundNavigation navigation = new(new GroundMesh(mesh));
        Vector3D from = new(100, 100, 0);
        Vector3D to = new(2900, 900, 0);
        IReadOnlyList<Vector3D> way = navigation.Find(from, to);

        // Two corners at each of the three gaps at least.
        Assert.True(way.Count >= 7);
        Assert.Equal(way.Count, way.Distinct().Count());
        Assert.Equal(to, way[^1]);
        Vector3D at = from;
        foreach (Vector3D corner in way)
        {
            for (double share = 0; share <= 1; share += 0.01)
            {
                Vector3D point = new(at.X + ((corner.X - at.X) * share), at.Y + ((corner.Y - at.Y) * share), 0);
                Assert.NotNull(navigation.Nearest(point, 0.001));
            }

            at = corner;
        }

        Assert.Empty(navigation.Find(from, new Vector3D(100_000, 0, 0)));
        Assert.Equal(way, navigation.Find(from, to));
    }

    [Fact]
    public void Ground_that_is_not_joined_cannot_be_reached()
    {
        // Two floors 20 m apart: no search is needed to tell.
        GroundMesh mesh = new(SyntheticGround.Build([SyntheticGround.Rectangle(0, 0, 500, 500), SyntheticGround.Rectangle(2500, 0, 3000, 500)]));
        GroundNavigation navigation = new(mesh);

        Assert.Equal(2, mesh.RegionCount);
        Assert.Empty(navigation.Find(new Vector3D(100, 100, 0), new Vector3D(2700, 100, 0)));
        Assert.Equal(0, navigation.Expansions);

        // A rock whose top is ground too: the way ends beside it.
        GroundNavigation rock = new(new GroundMesh(SyntheticGround.Build([SyntheticGround.Rectangle(0, 0, 500, 500), SyntheticGround.Rectangle(600, 200, 700, 300, 150)])));
        Assert.Equal([new Vector3D(500, 250, 0)], rock.Find(new Vector3D(100, 100, 0), new Vector3D(650, 250, 150)));
    }

    [Fact]
    public void Places_off_the_mesh_use_the_nearest_ground_within_reach()
    {
        GroundNavigation navigation = new(new GroundMesh(s_walled), endReach: 100);

        // Off the end, and off the start by less and by more than the mesh keeps from walls.
        Assert.Equal([new Vector3D(300, 0, 0)], navigation.Find(new Vector3D(100, 100, 0), new Vector3D(300, -90, 0)));
        Assert.Equal([new Vector3D(300, 100, 0)], navigation.Find(new Vector3D(100, -40, 0), new Vector3D(300, 100, 0)));
        Assert.Equal([new Vector3D(100, 0, 0), new Vector3D(300, 100, 0)], navigation.Find(new Vector3D(100, -60, 0), new Vector3D(300, 100, 0)));
        Assert.Empty(navigation.Find(new Vector3D(100, 100, 0), new Vector3D(300, -110, 0)));
        Assert.Empty(navigation.Find(new Vector3D(100, 100, 120), new Vector3D(300, 100, 0)));
        Assert.Empty(navigation.Find(new Vector3D(double.NaN, 100, 0), new Vector3D(300, 100, 0)));

        Assert.Equal(new Vector3D(400, 100, 0), navigation.Nearest(new Vector3D(450, 100, 30), 100));
        Assert.Null(navigation.Nearest(new Vector3D(500, 100, 0), 99));
        Assert.Equal(new Vector3D(0, 0, 0), navigation.Nearest(new Vector3D(-50_000, -50_000, 0), 100_000));
    }

    [Fact]
    public void A_large_arc_comes_back_onto_its_ground_and_as_near_to_a_place_off_it_as_it_can()
    {
        // A floor, and the top of a rock beside it that no way leads to.
        GroundNavigation navigation = new(new GroundMesh(SyntheticGround.Build([SyntheticGround.Rectangle(0, 0, 2000, 2000), SyntheticGround.Rectangle(2300, 0, 2500, 200, 100)])));

        Assert.Empty(navigation.Find(new Vector3D(100, 1900, 0), new Vector3D(100, 3000, 0)));
        Assert.Equal([new Vector3D(100, 2000, 0)], navigation.Approach(new Vector3D(100, 1900, 0), new Vector3D(100, 3000, 0), 1500));
        Assert.Empty(navigation.Approach(new Vector3D(100, 1900, 0), new Vector3D(100, 3600, 0), 1500));

        // Between the two it is nearer to the rock, but that does not lead to where it goes.
        Assert.Equal([new Vector3D(2000, 100, 0), new Vector3D(500, 100, 0)], navigation.Approach(new Vector3D(2200, 100, 0), new Vector3D(500, 100, 0), 1500));
        Assert.Empty(navigation.Approach(new Vector3D(-400, 100, 0), new Vector3D(500, 100, 0), 1500));
    }

    [Fact]
    public void A_search_gives_up_after_its_expansions()
    {
        GroundMesh mesh = new(Squares(20, 20, (_, _) => false));
        Vector3D to = new(3900, 3900, 0);
        Assert.NotEmpty(new GroundNavigation(mesh).Find(new Vector3D(100, 100, 0), to));
        GroundNavigation bounded = new(mesh, maxExpansions: 10);
        Assert.Empty(bounded.Find(new Vector3D(100, 100, 0), to));
        Assert.Equal(10, bounded.Expansions);
    }

    [Fact]
    public void Passages_are_crossed_where_their_edges_overlap()
    {
        // The second floor is wider than the first and starts 1 m along it: they meet from 100 to 500.
        GroundNavigation navigation = new(new GroundMesh(SyntheticGround.Build(
            [SyntheticGround.Rectangle(0, 0, 500, 500), SyntheticGround.Rectangle(500, 100, 1000, 900, 20)], [new GroundPassage(2, 4)])));

        IReadOnlyList<Vector3D> way = navigation.Find(new Vector3D(400, 0, 0), new Vector3D(900, 100, 20));
        Assert.Equal([(500, 100), (900, 100)], way.Select(corner => (corner.X, corner.Y)));
        Assert.Equal([(500, 500), (100, 400)], navigation.Find(new Vector3D(510, 890, 20), new Vector3D(100, 400, 0)).Select(corner => (corner.X, corner.Y)));
    }

    [Fact]
    public void Passages_are_not_crossed_where_they_are_a_ledge()
    {
        // The second floor meets the first at one end of their edge and is 8 m under it at the other: a step of 80 cm is 1 m along.
        Vector3[] falling = [new(500, 0, 0), new(500, 1000, -800), new(1000, 1000, -800), new(1000, 0, 0)];
        GroundNavigation navigation = new(new GroundMesh(SyntheticGround.Build([SyntheticGround.Rectangle(0, 0, 500, 1000), falling], [new GroundPassage(2, 4)])));

        IReadOnlyList<Vector3D> way = navigation.Find(new Vector3D(100, 900, 0), new Vector3D(900, 900, -720));
        Assert.Equal(2, way.Count);
        Assert.Equal((500, 100), (way[0].X, Math.Round(way[0].Y, 6)));
    }

    [Fact]
    public void Links_are_left_out_unless_asked_for()
    {
        GroundLink oneWay = new(new Vector3(490, 250, 0), new Vector3(910, 250, 0), 200, false, 2, 1);
        GroundNavigationMesh oneWayMesh = SyntheticGround.Build([SyntheticGround.Rectangle(0, 0, 500, 500), SyntheticGround.Rectangle(900, 0, 1400, 500)], links: [oneWay]);
        GroundNavigationMesh twoWayMesh = SyntheticGround.Build([SyntheticGround.Rectangle(0, 0, 500, 500), SyntheticGround.Rectangle(900, 0, 1400, 500)], links: [oneWay with { TwoWay = true }]);
        (Vector3D left, Vector3D right) = (new Vector3D(100, 100, 0), new Vector3D(1300, 100, 0));

        Assert.Empty(new GroundNavigation(new GroundMesh(twoWayMesh)).Find(left, right));
        GroundNavigation oneWayOnly = new(new GroundMesh(oneWayMesh, useLinks: true));
        Assert.Equal([new Vector3D(490, 250, 0), new Vector3D(910, 250, 0), right], oneWayOnly.Find(left, right));
        Assert.Empty(oneWayOnly.Find(right, left));
        Assert.Equal([new Vector3D(910, 250, 0), new Vector3D(490, 250, 0), left], new GroundNavigation(new GroundMesh(twoWayMesh, useLinks: true)).Find(right, left));
    }

    [Fact]
    public void Links_narrower_than_agent_radius_are_rejected()
    {
        GroundLink narrow = new(new Vector3(490, 250, 0), new Vector3(910, 250, 0), 20, true, 2, 1);
        GroundNavigationMesh narrowMesh = SyntheticGround.Build([SyntheticGround.Rectangle(0, 0, 500, 500), SyntheticGround.Rectangle(900, 0, 1400, 500)], links: [narrow]);
        (Vector3D left, Vector3D right) = (new Vector3D(100, 100, 0), new Vector3D(1300, 100, 0));

        Assert.True(narrow.Radius < narrowMesh.Agent.Radius);
        Assert.Empty(new GroundNavigation(new GroundMesh(narrowMesh, useLinks: true)).Find(left, right));
    }

    [Fact]
    public void Ground_without_flags_is_not_ground()
    {
        // The middle one of three squares in a row is closed.
        GroundMesh mesh = new(SyntheticGround.Build(
            [SyntheticGround.Rectangle(0, 0, 1000, 1000), SyntheticGround.Rectangle(1000, 0, 2000, 1000), SyntheticGround.Rectangle(2000, 0, 3000, 1000)], closed: [1]));

        Assert.Equal(2, mesh.RegionCount);
        Assert.Equal(new Vector3D(1000, 500, 0), mesh.Nearest(new Vector3D(1400, 500, 0), 500));
        Assert.Empty(new GroundNavigation(mesh).Find(new Vector3D(500, 500, 0), new Vector3D(2500, 500, 0)));
    }

    [Fact]
    public void A_start_is_where_most_places_can_be_reached()
    {
        // A small floor beside a large one, with a gap between them.
        GroundNavigation navigation = new(new GroundMesh(SyntheticGround.Build([SyntheticGround.Rectangle(0, 0, 500, 500), SyntheticGround.Rectangle(600, 0, 3000, 500)])));
        Vector3D small = new(400, 250, 0);
        Vector3D[] places = [new(300, 250, 0), new(1000, 250, 0), new(2500, 250, 0)];

        Assert.Equal(new Vector3D(600, 250, 0), navigation.Start(small, places, 300));
        Assert.Equal(small, navigation.Start(small, places[..1], 300));

        // Too far from the large floor, it starts at the nearest of the places there.
        Assert.Equal(places[1], navigation.Start(new Vector3D(100, 250, 0), places, 300));
        Assert.Null(navigation.Start(small, [new Vector3D(9000, 250, 0)], 300));
    }

    [Fact]
    public void Heights_follow_the_floors_and_their_height_points()
    {
        // A slope of 1 in 5 under a level floor 4 m up.
        Vector3[] slope = [new(0, 0, 0), new(0, 1000, 0), new(1000, 1000, 200), new(1000, 0, 200)];
        GroundNavigationMesh floors = SyntheticGround.Build([slope, SyntheticGround.Rectangle(0, 0, 1000, 1000, 400)]);
        GroundMesh mesh = new(floors);
        Assert.Equal(50, mesh.Nearest(new Vector3D(250, 600, 90), 300)!.Value.Z, 3);
        Assert.Equal(400, mesh.Nearest(new Vector3D(250, 600, 300), 300)!.Value.Z, 3);

        // A dip of 1 m in the middle of the upper floor.
        GroundNavigationMesh dipped = new(floors.Agent, floors.Vertices, floors.Polygons.SetItem(1, floors.Polygons[1] with { HeightPointCount = 1, TriangleCount = 4 }),
            floors.CornerVertices, floors.CornerNeighbours, [new Vector3(500, 500, 300)],
            [new GroundTriangle(0, 1, 4), new GroundTriangle(1, 2, 4), new GroundTriangle(2, 3, 4), new GroundTriangle(3, 0, 4)], [], []);
        Assert.Equal(300, new GroundMesh(dipped).Nearest(new Vector3D(500, 500, 400), 300)!.Value.Z, 3);
        Assert.Equal(350, new GroundMesh(dipped).Nearest(new Vector3D(250, 500, 400), 300)!.Value.Z, 3);
    }

    // Pieces of ground side by side do not quite agree on how high their edge is.
    [Fact]
    public void A_spot_is_looked_for_from_above_on_one_piece_of_the_ground()
    {
        GroundNavigation navigation = new(new GroundMesh(SyntheticGround.Build(
            [SyntheticGround.Rectangle(0, 0, 1000, 1000), SyntheticGround.Rectangle(1000, 0, 2000, 1000, 40), SyntheticGround.Rectangle(1000, 0, 2000, 1000, 400)])));
        Vector3D point = new(1020, 500, 0);

        GroundSpot spot = navigation.Spot(point, 300, null)!.Value;

        Assert.Equal(new Vector3D(1020, 500, 40), spot.Place);
        GroundSpot beside = navigation.Spot(new Vector3D(900, 500, 0), 300, null)!.Value;
        Assert.NotEqual(spot.Piece, beside.Piece);
        Assert.Equal(new Vector3D(1000, 500, 0), navigation.Spot(point, 300, beside.Piece)!.Value.Place);
        Assert.Null(navigation.Spot(point, 10, beside.Piece));

        // The floor above is another storey.
        Assert.Equal(400, navigation.Spot(point with { Z = 300 }, 300, null)!.Value.Place.Z);
        Assert.Null(navigation.Spot(point with { Z = 220 }, 300, null));
    }

    // A floor of 2 m squares without those that are blocked.
    private static GroundNavigationMesh Squares(int columns, int rows, Func<int, int, bool> blocked) => SyntheticGround.Build(
    [
        .. from column in Enumerable.Range(0, columns)
           from row in Enumerable.Range(0, rows)
           where !blocked(column, row)
           select SyntheticGround.Rectangle(column * 200, row * 200, (column + 1) * 200, (row + 1) * 200),
    ]);
}
