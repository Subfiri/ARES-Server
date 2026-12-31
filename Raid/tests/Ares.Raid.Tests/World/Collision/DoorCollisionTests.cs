using System.Numerics;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;
using static Ares.Raid.Tests.World.Collision.SyntheticMaps;
using Quaternion = System.Numerics.Quaternion;

namespace Ares.Raid.Tests.World.Collision;

/// <summary>Barricades collide only while their door is barricaded, and leaves where their door has them.</summary>
public sealed class DoorCollisionTests
{
    private const string Cell = "/Game/Cell";
    private const PlacementFlags Pawn = PlacementFlags.BlocksPawn;

    [Fact]
    public void A_barricade_is_in_the_way_until_its_door_is_breached()
    {
        (CollisionWorld world, DoorStates doors) = Doorways(new DoorPlacement(Cell, "Door") { StartAsSealed = true });
        Assert.True(Blocked(world, 0));

        Assert.True(doors.StartBreach(0, 0));
        doors.Advance(1);
        Assert.True(Blocked(world, 0));
        Assert.Empty(world.Doors!.TakeGone());

        doors.Advance(DoorClasses.BreachAlignmentSeconds + DoorClasses.BreachHoldSeconds + 1);
        Assert.False(Blocked(world, 0));
        Assert.Equal([0], world.Doors.TakeGone());
    }

    /// <summary>The door of a puzzle is not in the map's tables, and it is never barricaded.</summary>
    [Fact]
    public void A_door_that_does_not_start_barricaded_has_no_barricade()
    {
        (CollisionWorld world, _) = Doorways(new DoorPlacement(Cell, "Door"), new DoorPlacement("/Game/Other", "Puzzle") { StartAsSealed = true });

        Assert.False(Blocked(world, 0));
        Assert.False(Blocked(world, 1));
        Assert.True(Blocked(world, 2));
    }

    /// <summary>The door says it moves until its animation ends, and its leaf is in the way for half of that.</summary>
    [Theory]
    [InlineData(null, 2.0)]
    [InlineData(0.8, 0.8)]
    [InlineData(80.0, 80.0)]
    public void A_door_takes_as_long_as_its_animation(double? animation, double seconds)
    {
        DoorStates states = new([new DoorPlacement(Cell, "Door") { OpeningSeconds = animation }], []);
        double now = 10;
        foreach ((DoorOpenState moving, DoorOpenState moved) in ((DoorOpenState, DoorOpenState)[])[(DoorOpenState.Opening, DoorOpenState.Open), (DoorOpenState.Closing, DoorOpenState.Closed)])
        {
            bool open = moved == DoorOpenState.Open;
            Assert.True(states.Press(0, now));
            foreach ((double share, bool swung, DoorOpenState state) in ((double, bool, DoorOpenState)[])[(0.49, false, moving), (0.51, true, moving), (0.99, true, moving), (1.01, true, moved)])
            {
                states.Advance(now + (share * seconds));
                Assert.Equal((state, swung ? open : !open), (states.Get(0).State.Open, states.IsOpen(0)));
            }

            now += 2 * seconds;
        }
    }

    /// <summary>The leaf is at one of its two places, and goes to the other halfway through the two seconds this door takes to move.</summary>
    [Fact]
    public void A_leaf_is_where_its_door_has_it()
    {
        MapCollisionBuilder builder = Builder();
        int cell = builder.AddCell(Cell, []);
        int leaf = builder.AddBody(Body("leaf", boxes: [Box(new Vector3(5, 100, 100))]));
        foreach ((int index, string door) in ((string[])["Door", "Puzzle"]).Index())
        {
            builder.AddPlacement(leaf, cell, At(0, index * 20000, 0), Pawn);
            builder.MakeDoorPart(door, DoorPartKind.ClosedLeaf);
            builder.AddPlacement(leaf, cell, At(0, (index * 20000) + 10000, 0), Pawn);
            builder.MakeDoorPart(door, DoorPartKind.OpenLeaf);
        }

        MapCollision map = builder.Build();
        DoorPlacement[] doors = [new(Cell, "Door")];
        DoorStates states = new(doors, []);
        DoorCollision parts = new(map, doors, states);
        CollisionWorld world = new(map) { Doors = parts };
        AssertOpen(false);

        Assert.True(states.Press(0, 0));
        states.Advance(0.9);
        AssertOpen(false);
        Assert.Empty(parts.TakeGone());
        states.Advance(1);
        AssertOpen(true);
        Assert.Equal([0], parts.TakeGone());
        Assert.Empty(parts.TakeGone());
        states.Advance(10);
        AssertOpen(true);

        Assert.True(states.Press(0, 10));
        states.Advance(10.9);
        AssertOpen(true);
        states.Advance(11);
        AssertOpen(false);
        Assert.Equal([1], parts.TakeGone());
        return;

        // The door the raid has no state of stays closed.
        void AssertOpen(bool open) => Assert.Equal([!open, open, true, false], Enumerable.Range(0, 4).Select(place => Blocked(world, place)));
    }

    /// <summary>The frame of the door new players are robbed at goes with it, and so does what blocks the way behind it.</summary>
    [Fact]
    public void A_door_that_is_taken_out_goes_whole_with_what_blocks_the_way_behind_it()
    {
        MapCollisionBuilder builder = Builder();
        int cell = builder.AddCell(Cell, []);
        int body = builder.AddBody(Body("part", boxes: [Box(new Vector3(5, 100, 100))]));
        (string Actor, DoorPartKind Kind)[] parts =
        [
            ("Door", DoorPartKind.Barricade), ("Door", DoorPartKind.ClosedLeaf), ("Door", DoorPartKind.OpenLeaf), ("Door", DoorPartKind.Breakable),
            ("Blocker", DoorPartKind.Breakable), ("Other", DoorPartKind.Breakable),
        ];
        foreach ((int index, (string actor, DoorPartKind kind)) in parts.Index())
        {
            builder.AddPlacement(body, cell, At(0, index * 10000, 0), Pawn);
            builder.MakeDoorPart(actor, kind);
        }

        MapCollision map = builder.Build();
        DoorPlacement[] doors = [new(Cell, "Door") { StartAsSealed = true }];
        DoorStates states = new(doors, []);
        AmbushDoor ambush = new(Cell, "Door", default, false, 14, "Blocker", default, default, 800);
        DoorCollision collision = new(map, doors, states, ambush: ambush);
        CollisionWorld world = new(map) { Doors = collision };
        Assert.Equal([true, true, false, true, true, true], Standing());

        states.Remove(0);
        states.Remove(0);

        Assert.Equal([false, false, false, false, false, true], Standing());
        Assert.Equal([0, 1, 2, 3, 4], collision.TakeGone().Order());
        Assert.False(states.Present(0) || states.Breachable(0));
        return;

        IEnumerable<bool> Standing() => Enumerable.Range(0, parts.Length).Select(place => Blocked(world, place));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_door_that_starts_open_has_its_leaf_there(bool open)
    {
        DoorStates states = new([new DoorPlacement(Cell, "Door") { StartAsOpened = open }], []);

        Assert.Equal(open, states.IsOpen(0));
    }

    /// <summary>A lowered barrier shuts again by itself after each press, whichever state that leaves its door in.</summary>
    [Fact]
    public void A_metro_barrier_is_in_the_way_while_it_is_down_and_nobody_has_just_pressed_its_button()
    {
        DoorStates states = new([new DoorPlacement(Cell, "Barrier") { MetroTag = "Eastern" }], []);
        Assert.True(states.IsOpen(0));

        states.SetRaised(0, raised: false);
        Assert.False(states.IsOpen(0));
        foreach (double pressed in (double[])[10, 20])
        {
            // It takes a second to open and one to shut, and is out of the way from the middle of the one to that of the other.
            Assert.True(states.Press(0, pressed));
            foreach ((double after, bool open) in ((double, bool)[])[(0.4, false), (0.5, true), (3.4, true), (3.5, false), (4, false)])
            {
                states.Advance(pressed + after);
                Assert.Equal(open, states.IsOpen(0));
            }
        }
    }

    /// <summary>Behind a barricade that is gone the wall is still there.</summary>
    [Fact]
    public void A_query_goes_on_behind_a_barricade_that_is_gone()
    {
        (CollisionWorld world, _) = Doorways(new DoorPlacement(Cell, "Door"));

        Assert.Equal(490, Assert.NotNull(world.Raycast(new Vector3D(-300, 0, 0), Vector3.UnitX, 1000, Pawn)).Distance, 3);
        Assert.Equal(480, Assert.NotNull(world.SweepSphere(new Vector3D(-300, 0, 0), new Vector3D(700, 0, 0), 10, Pawn)).Distance, 3);
    }

    /// <summary>On every map: the barricades of the doors that start barricaded are there, all the others are not.</summary>
    [Theory]
    [MemberData(nameof(ArcMapTests.Maps), MemberType = typeof(ArcMapTests))]
    public void Only_the_doors_that_start_barricaded_are_barricaded_when_a_raid_starts(string name)
    {
        MapData data = RealGameData.Require() is not null ? RealGameData.Data.Map(name) : throw new InvalidOperationException(name);
        MapCollision map = Only(RealMaps.Collision(name), DoorPartKind.Barricade);
        string[] layers = [.. data.DataLayers.Select(layer => layer.Name)];
        CollisionWorld all = new(map);
        CollisionWorld world = new(map) { Doors = new DoorCollision(map, data.Doors, new DoorStates(data.Doors, layers)) };
        HashSet<(string, string)> barricaded = [.. data.Doors.Where(door => door.StartAsSealed).Select(door => (door.Cell, door.Actor))];

        HashSet<(string, string)> found = [];
        foreach (DoorPart part in map.DoorParts)
        {
            BodyPlacement placement = map.Placements[part.Placement];
            (string, string) door = (map.Cells[placement.CellIndex].PackageName, part.Door);
            Assert.True(IsHit(all, placement), $"{door}: nothing reaches its barricade");
            bool hit = IsHit(world, placement);
            Assert.True(hit == barricaded.Contains(door), $"{door}: its barricade is {(hit ? "" : "not ")}there");
            if (hit)
            {
                found.Add(door);
            }
        }

        // A door of loose metal sheets has nothing in front of it: a breach pushes the sheets themselves aside.
        Assert.Equal(barricaded.Where(door => !door.Item2.StartsWith("BP_MetalSheet", StringComparison.Ordinal)).Order(), found.Order());
    }

    /// <summary>
    /// On every map: a player fits into each doorway whose door starts open. Many of these doors exist twice, open and closed in
    /// different data layers, so each is looked at in a raid with its own layer only.
    /// </summary>
    [Theory]
    [MemberData(nameof(ArcMapTests.Maps), MemberType = typeof(ArcMapTests))]
    public void The_doorways_of_doors_that_start_open_are_free(string name)
    {
        MapData data = RealGameData.Require() is not null ? RealGameData.Data.Map(name) : throw new InvalidOperationException(name);
        MapCollision map = RealMaps.Collision(name);
        CollisionTrees trees = new(map);
        ILookup<(string, string), BodyPlacement> barricades = map.DoorParts.Where(part => part.Kind == DoorPartKind.Barricade)
            .Select(part => (part.Door, Placement: map.Placements[part.Placement])).ToLookup(part => (map.Cells[part.Placement.CellIndex].PackageName, part.Door), part => part.Placement);
        DoorPlacement[] open = [.. data.Doors.Where(door => door is { StartAsOpened: true, StartAsSealed: false } && barricades.Contains((door.Cell, door.Actor)))];
        Assert.NotEmpty(open);
        List<string> blocked = [];
        foreach (IGrouping<string?, DoorPlacement> doors in open.GroupBy(door => door.DataLayer))
        {
            string[] layers = doors.Key is { } layer ? [layer] : [];
            CollisionWorld all = new(trees, layers);
            CollisionWorld world = new(trees, layers) { Doors = new DoorCollision(map, data.Doors, new DoorStates(data.Doors, layers)) };
            foreach (DoorPlacement door in doors)
            {
                Vector3D middle = Middle([.. barricades[(door.Cell, door.Actor)]]);
                Assert.True(IsIn(all, middle), $"{door.Actor}: its leaves and barricade are not in the doorway");
                if (IsIn(world, middle))
                {
                    blocked.Add($"{door.Actor} in {door.Cell}");
                }
            }
        }

        Assert.Empty(blocked);
    }

    /// <summary>
    /// On every map: a player does not fit into the doorway of a closed door because of its leaves alone. The barriers of metro
    /// stations start raised, out of the way, and close the doorway once they are down. A gate with a wall in its middle has a
    /// leaf on each side of that instead.
    /// </summary>
    [Theory]
    [MemberData(nameof(ArcMapTests.Maps), MemberType = typeof(ArcMapTests))]
    public void The_leaves_of_every_closed_door_are_in_its_doorway(string name)
    {
        MapData data = RealGameData.Require() is not null ? RealGameData.Data.Map(name) : throw new InvalidOperationException(name);
        MapCollision map = RealMaps.Collision(name);
        ILookup<(string, string, DoorPartKind), BodyPlacement> parts = map.DoorParts
            .ToLookup(part => (map.Cells[map.Placements[part.Placement].CellIndex].PackageName, part.Door, part.Kind), part => map.Placements[part.Placement]);
        MapCollision leaves = Only(map, DoorPartKind.ClosedLeaf, DoorPartKind.OpenLeaf);
        DoorStates states = new(data.Doors, [.. data.DataLayers.Select(layer => layer.Name)]);
        CollisionWorld world = new(leaves) { Doors = new DoorCollision(leaves, data.Doors, states) };
        DoorPlacement[] opened = [.. data.Doors.Select(door => door with { StartAsOpened = true, StartAsSealed = false })];
        CollisionWorld walls = new(map) { Doors = new DoorCollision(map, opened, new DoorStates(opened, [])) };
        List<string> open = [];
        foreach ((int index, DoorPlacement door) in data.Doors.Index().Where(door => !door.Item.StartAsOpened))
        {
            BodyPlacement[] closed = [.. parts[(door.Cell, door.Actor, DoorPartKind.ClosedLeaf)]];
            if (closed.Length == 0)
            {
                open.Add($"{door.Actor} in {door.Cell} has no leaf");
                continue;
            }

            // Where the barricade is, which does not move with the leaves, or else between the leaves.
            BodyPlacement[] boards = [.. parts[(door.Cell, door.Actor, DoorPartKind.Barricade)]];
            Vector3D middle = Middle(boards.Length > 0 ? boards : closed);
            if (door.MetroTag is not null)
            {
                Assert.False(IsIn(world, middle), $"{door.Actor}: the raised barrier is in the way");
                states.SetRaised(index, raised: false);
            }

            // The hatch of a gate that opens for good fills its doorway alone; what holds it is far behind it, with air between them.
            bool shut = IsIn(world, middle) || (IsIn(walls, middle) && closed.All(leaf => IsIn(world, Middle([leaf]))))
                || (door.OpensForGood && closed.Any(leaf => IsIn(world, Middle([leaf]))));
            if (!shut)
            {
                open.Add($"{door.Actor} in {door.Cell}");
            }
        }

        Assert.Empty(open);
    }

    // Whether a player is in the way of something there: a player's width, and less than their height, since the floor is not
    // always level.
    private static bool IsIn(CollisionWorld world, Vector3D place) => world.OverlapCapsule(place, Quaternion.Identity, 34, 60, Pawn);

    private static Vector3D Middle(BodyPlacement[] parts) => new(
        (parts.Min(part => part.WorldMinimum.X) + parts.Max(part => part.WorldMaximum.X)) / 2,
        (parts.Min(part => part.WorldMinimum.Y) + parts.Max(part => part.WorldMaximum.Y)) / 2,
        (parts.Min(part => part.WorldMinimum.Z) + parts.Max(part => part.WorldMaximum.Z)) / 2);

    // The map with nothing but the parts of doors of some kinds, so that no frame or wall in front of one takes a query's hit.
    private static MapCollision Only(MapCollision map, params DoorPartKind[] kinds)
    {
        MapCollisionBuilder builder = new(map.GameBuildId, map.MapName);
        Dictionary<int, int> cells = [];
        Dictionary<int, int> bodies = [];
        foreach ((int index, string door, DoorPartKind kind) in map.DoorParts.Where(part => kinds.Contains(part.Kind)))
        {
            (int bodyIndex, int cellIndex, Vector3D translation, Quaternion turn, Vector3 scale, PlacementFlags flags, _) = map.Placements[index];
            if (!cells.TryGetValue(cellIndex, out int cell))
            {
                cells.Add(cellIndex, cell = builder.AddCell(map.Cells[cellIndex].PackageName, []));
            }

            if (!bodies.TryGetValue(bodyIndex, out int body))
            {
                bodies.Add(bodyIndex, body = builder.AddBody(map.Bodies[bodyIndex]));
            }

            builder.AddPlacement(body, cell, new Transform(new Ares.Structs.Core.Geometry.Quaternion(turn.X, turn.Y, turn.Z, turn.W), translation, new Vector3D(scale.X, scale.Y, scale.Z)),
                flags);
            builder.MakeDoorPart(door, kind);
        }

        return builder.Build();
    }

    // Whether a sphere as wide as a placed body's bounds, moved up through them, hits anything.
    private static bool IsHit(CollisionWorld world, in BodyPlacement placement)
    {
        Vector3D low = placement.WorldMinimum;
        Vector3D high = placement.WorldMaximum;
        Vector3D bottom = new((low.X + high.X) / 2, (low.Y + high.Y) / 2, low.Z);
        return world.SweepSphere(bottom, bottom with { Z = high.Z }, Math.Max(high.X - low.X, high.Y - low.Y) / 2, placement.Flags) is not null;
    }

    // Three barricades 10000 cm apart, 10 cm thick, each with a wall 200 cm behind it: of a door, of one without a state, and a loose one.
    private static (CollisionWorld World, DoorStates Doors) Doorways(params DoorPlacement[] doors)
    {
        MapCollisionBuilder builder = Builder();
        int cell = builder.AddCell(Cell, []);
        int plank = builder.AddBody(Body("plank", boxes: [Box(new Vector3(5, 100, 100))]));
        int wall = builder.AddBody(Body("wall", boxes: [Box(new Vector3(10, 100, 100))]));
        foreach ((int index, string? door) in ((string?[])["Door", "Puzzle", null]).Index())
        {
            builder.AddPlacement(plank, cell, At(0, index * 10000, 0), Pawn);
            if (door is not null)
            {
                builder.MakeDoorPart(door, DoorPartKind.Barricade);
            }

            builder.AddPlacement(wall, cell, At(200, index * 10000, 0), Pawn);
        }

        MapCollision map = builder.Build();
        DoorStates states = new(doors, []);
        return (new CollisionWorld(map) { Doors = new DoorCollision(map, doors, states) }, states);
    }

    // Whether a barricade is in the way of every kind of query, also in the world that flying ARCs move in; they all agree.
    private static bool Blocked(CollisionWorld world, int doorway)
    {
        Vector3D before = new(-100, doorway * 10000, 0);
        Vector3D behind = new(100, doorway * 10000, 0);
        Vector3D middle = new(0, doorway * 10000, 0);
        bool[] blocked =
        [
            .. ((CollisionWorld[])[world, world.WithoutFoliage]).SelectMany(query => (bool[])
            [
                query.Raycast(before, Vector3.UnitX, 200, Pawn) is not null,
                query.SweepSphere(before, behind, 10, Pawn) is not null,
                query.SweepCapsule(before, behind, 10, 20, Pawn) is not null,
                query.OverlapCapsule(middle, Quaternion.Identity, 10, 20, Pawn),
                query.ComputePenetration(middle, Quaternion.Identity, 10, 20, Pawn) is not null,
            ]),
        ];
        return Assert.Single(blocked.Distinct());
    }
}
