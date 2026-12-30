using System.Numerics;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.World;
using static Ares.Raid.Tests.World.Collision.SyntheticMaps;
using Quaternion = System.Numerics.Quaternion;

namespace Ares.Raid.Tests.World.Collision;

/// <summary>What comes down during a raid is in the way where it stands, and only while it stands there.</summary>
public sealed class ArrivalCollisionTests
{
    private const string Pod = "/Game/Pod";
    private const PlacementFlags Pawn = PlacementFlags.BlocksPawn;

    private static readonly Vector3D s_place = new(1000, 2000, 50);

    /// <summary>The pod is a beam along X, 100 cm in front of its place and 20 cm above it; at a quarter turn it lies along Y.</summary>
    [Fact]
    public void It_is_in_the_way_from_its_landing_until_it_leaves()
    {
        bool[] stands = [false];
        CollisionWorld world = World(new Arrival(Pod, s_place, new Rotator(0, 90, 0), () => stands[0]));
        Vector3D beam = new(s_place.X, s_place.Y + 100, s_place.Z + 20);
        Assert.Empty(world.TakeGone());
        Assert.False(Blocked(world, beam));

        stands[0] = true;
        Assert.Empty(world.TakeGone());
        Assert.True(Blocked(world, beam));
        Assert.True(Blocked(world, beam with { Y = beam.Y + 70 }));
        Assert.False(Blocked(world, beam with { X = beam.X + 70 }));
        Assert.True(Blocked(world.WithoutFoliage, beam));
        CollisionHit hit = world.Raycast(beam with { X = beam.X - 500 }, Vector3.UnitX, 1000, Pawn)!.Value;
        Assert.Equal((490.0, "pod", PhysicalSurfaceType.Metal), (Math.Round(hit.Distance, 3), world.HitName(hit), hit.Surface));
        Assert.Equal(beam.Z + 10, world.GroundHeight(beam.X, beam.Y, beam.Z + 300, 500, Pawn)!.Value, 3);

        // What rested on it is found by the placements that went away.
        stands[0] = false;
        IReadOnlyList<int> gone = world.TakeGone();
        Assert.False(Blocked(world, beam));
        Assert.True(world.Touches(gone, beam, beam, 5));
        Assert.False(world.Touches(gone, s_place, s_place, 5));
        Assert.Empty(world.TakeGone());
    }

    [Fact]
    public void SweepArrivals_hits_only_standing_arrivals()
    {
        bool[] stands = [false];
        CollisionWorld world = World(new Arrival(Pod, s_place, default, () => stands[0]));
        Vector3D start = new(s_place.X + 100, s_place.Y - 200, s_place.Z + 20);
        Vector3D end = new(s_place.X + 100, s_place.Y + 200, s_place.Z + 20);

        Assert.Null(world.SweepArrivals(start, end, 10, GameCollisionChannels.PlayerPawn));

        stands[0] = true;
        world.TakeGone();
        CollisionHit? hit = world.SweepArrivals(start, end, 10, GameCollisionChannels.PlayerPawn);
        Assert.NotNull(hit);
        Assert.InRange(hit.Value.Distance, 175, 185);

        stands[0] = false;
        world.TakeGone();
        Assert.Null(world.SweepArrivals(start, end, 10, GameCollisionChannels.PlayerPawn));
    }

    [Fact]
    public void Each_place_counts_for_itself()
    {
        bool[] stands = [false, true];
        CollisionWorld world = World([.. stands.Select((_, index) => new Arrival(Pod, s_place with { X = index * 5000 }, default, () => stands[index]))]);
        world.TakeGone();

        Assert.False(Blocked(world, new Vector3D(100, s_place.Y, s_place.Z + 20)));
        Assert.True(Blocked(world, new Vector3D(5100, s_place.Y, s_place.Z + 20)));
    }

    /// <summary>A pod with a hatch and something that can break: parts of it come and go while it stands, at once.</summary>
    [Fact]
    public void Its_parts_come_and_go_on_their_own()
    {
        bool[] stands = [false];
        Parts parts = new();
        CollisionWorld world = Boxes(stands, parts);
        world.TakeGone();
        Assert.Equal([false, false, false], InTheWay());

        stands[0] = true;
        world.TakeGone();
        Assert.Equal([true, false, true], InTheWay());

        parts.Open = true;
        Assert.Equal([false, true, true], InTheWay());
        parts.Gone.Add((1, DoorPartKind.ClosedLeaf));
        IReadOnlyList<int> gone = world.TakeGone();
        Assert.Equal(world.PartsOf(parts, 1, DoorPartKind.ClosedLeaf), gone);
        Assert.True(world.Touches(gone, At(0), At(0), 5));
        Assert.Empty(world.TakeGone());

        // What was hit says which part it is.
        CollisionHit hit = world.Raycast(At(1) with { Z = At(1).Z + 100 }, -Vector3.UnitZ, 200, Pawn)!.Value;
        Assert.Equal(("Hatch", DoorPartKind.OpenLeaf), world.ArrivalPart(hit));
        Assert.Empty(world.PartsOf(parts, 0, DoorPartKind.ClosedLeaf));
        return;

        bool[] InTheWay() => [.. Enumerable.Range(0, 3).Select(place => Blocked(world, At(place)))];
    }

    /// <summary>Nobody says anything about its parts, as with a door aboard the Frigate that nothing opens yet.</summary>
    [Fact]
    public void A_part_nothing_knows_is_as_it_was_placed()
    {
        CollisionWorld world = Boxes([true]);
        world.TakeGone();
        Assert.Equal([true, false, true], Enumerable.Range(0, 3).Select(place => Blocked(world, At(place))));
    }

    /// <summary>Game data from before the shapes were read still works, and something without shapes is never in the way.</summary>
    [Fact]
    public void Without_shapes_nothing_is_in_the_way()
    {
        Arrival pod = new(Pod, s_place, default, () => true);
        CollisionWorld none = new(new CollisionTrees(Ground()), arrivals: [pod]);
        CollisionWorld other = World(pod with { Package = "/Game/Other" });
        Assert.All((CollisionWorld[])[none, other], world =>
        {
            Assert.Empty(world.TakeGone());
            Assert.False(Blocked(world, new Vector3D(s_place.X + 100, s_place.Y, s_place.Z + 20)));
        });
    }

    /// <summary>The shapes of the game data stand on the ground: the feet of an extractor and the base of a capsule reach the place they land at.</summary>
    [Theory]
    [InlineData(ExtractorClasses.ExtractorPackage)]
    [InlineData(MultiProbeClasses.CapsulePackage)]
    public void The_real_ones_stand_on_the_ground(string package)
    {
        RealGameData.Require();
        MapCollision? shapes = MapCollisionLoader.LoadArrivals(RealGameData.Directory!, out string? problem);
        Assert.Null(problem);
        BodyPlacement[] parts = [.. shapes!.Placements.Where(part => shapes.Cells[part.CellIndex].PackageName == package)];
        Assert.InRange(parts.Min(part => part.Translation.Z + part.Bounds.Minimum.Z), -30, 30);
        Assert.InRange(parts.Max(part => part.Translation.Z + part.Bounds.Maximum.Z), 200, 1000);
        Assert.Contains(parts, part => part.Flags.Blocks(GameCollisionChannels.PlayerPawn) && part.Flags.Blocks(GameCollisionChannels.PlayerTraceProjectile));
    }

    /// <summary>The Frigate of the game data hangs high over every place it can stay over on The Dam, and stops shots from below and from above.</summary>
    [Fact]
    public void The_real_ship_hangs_over_the_map()
    {
        GameDataSet data = RealGameData.Require();
        MapData dam = data.Map(GameNames.Maps.Dam);
        MapCollision shapes = MapCollisionLoader.LoadArrivals(RealGameData.Directory!, out string? problem) ?? throw new InvalidOperationException(problem);
        MapCollision map = RealMaps.Collision(dam.WorldName);
        string ship = data.MapConditions["Frigate"].Frigate!.Level;
        Assert.Null(MapCollisionLoader.MissingShip(shapes, ship));
        CollisionTrees trees = new(map, shapes);
        Assert.NotEmpty(dam.FrigatePoses);
        Assert.All(dam.FrigatePoses, pose =>
        {
            CollisionWorld world = new(trees, arrivals: [new Arrival(ship, pose.Location, new Rotator(0, pose.Yaw, 0), () => true)]);
            PlacementFlags shots = CollisionChannelMask.Of(GameCollisionChannels.PlayerTraceProjectile);
            Vector3D sky = pose.Location with { Z = pose.Location.Z + 20000 };
            double ground = world.GroundHeight(sky.X, sky.Y, sky.Z, 80000, shots)!.Value;
            world.TakeGone();
            double top = world.GroundHeight(sky.X, sky.Y, sky.Z, 80000, shots)!.Value;
            double bottom = world.Raycast(sky with { Z = ground + 200 }, Vector3.UnitZ, 80000, shots)!.Value.Point.Z;
            Assert.InRange(bottom - ground, 5000, 25000);
            Assert.InRange(top - bottom, 1000, 10000);
        });
    }

    /// <summary>Whether a small body at a place is in something.</summary>
    internal static bool Blocked(CollisionWorld world, Vector3D place) => world.OverlapCapsule(place, Quaternion.Identity, 5, 5, Pawn);

    /// <summary>The shapes of a package: a beam 100 cm in front of where it stands and 20 cm above it.</summary>
    internal static MapCollision Shapes(string package)
    {
        MapCollisionBuilder shapes = Builder();
        shapes.AddPlacement(shapes.AddBody(Body("/Game/Meshes/pod.pod", boxes: [Box(new Vector3(100, 10, 10))])), shapes.AddCell(package, []), SyntheticMaps.At(100, 0, 20), Pawn,
            PhysicalSurfaceType.Metal);
        return shapes.Build();
    }

    // Where the boxes of the pod with parts are: its hatch shut, its hatch open, and what can break.
    private static Vector3D At(int place) => s_place with { X = s_place.X + (place * 200) };

    // A pod of nothing but those boxes.
    private static CollisionWorld Boxes(bool[] stands, params IReadOnlyList<IArrivalParts> parts)
    {
        MapCollisionBuilder shapes = Builder();
        int cell = shapes.AddCell(Pod, []);
        (string Actor, DoorPartKind Kind)[] boxes = [("Hatch", DoorPartKind.ClosedLeaf), ("Hatch", DoorPartKind.OpenLeaf), ("Glass", DoorPartKind.Breakable)];
        foreach ((int place, (string actor, DoorPartKind kind)) in boxes.Index())
        {
            shapes.AddPlacement(shapes.AddBody(Body("box", boxes: [Box(new Vector3(20, 20, 20))])), cell, SyntheticMaps.At(place * 200, 0, 0), Pawn);
            shapes.MakeDoorPart(actor, kind);
        }

        return new CollisionWorld(new CollisionTrees(Ground(), shapes.Build()), arrivals: [new Arrival(Pod, s_place, default, () => stands[0]) { Parts = parts }]);
    }

    private static CollisionWorld World(params IReadOnlyList<Arrival> arrivals) => new(new CollisionTrees(Ground(), Shapes(Pod)), arrivals: arrivals);

    /// <summary>A map of nothing but a floor, 90 m to each side of the origin.</summary>
    internal static MapCollision Ground()
    {
        MapCollisionBuilder ground = Builder();
        ground.AddPlacement(ground.AddBody(Body("ground", boxes: [Box(new Vector3(9000, 9000, 50))])), ground.AddCell("/Game/Cell", []), SyntheticMaps.At(0, 0, -50), Pawn);
        return ground.Build();
    }

    // The parts of the pod: its hatch, and what can break.
    private sealed class Parts : IArrivalParts
    {
        public bool Open { get; set; }

        public List<(int Index, DoorPartKind Kind)> Gone { get; } = [];

        public int? Find(string actor) => actor switch
        {
            "Glass" => 0,
            "Hatch" => 1,
            _ => null,
        };

        public bool Stands(int index, DoorPartKind kind) => index == 0 || kind == (Open ? DoorPartKind.OpenLeaf : DoorPartKind.ClosedLeaf);

        public IReadOnlyList<(int Index, DoorPartKind Kind)> TakeGone()
        {
            (int Index, DoorPartKind Kind)[] gone = [.. Gone];
            Gone.Clear();
            return gone;
        }
    }
}
