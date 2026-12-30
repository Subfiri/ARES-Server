using System.Numerics;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;
using static Ares.Raid.Tests.World.Collision.SyntheticMaps;

namespace Ares.Raid.Tests.World;

/// <summary>The doors of a made-up Frigate in a raid: who opens them, what clients are told, and what is in the way.</summary>
public sealed class FrigateDoorTests
{
    private const string Condition = "Frigate";
    private const double Seconds = 2;

    // A door with power, and one without.
    private const int Near = 0;
    private const int Unpowered = 1;

    private const PlacementFlags InTheWay = PlacementFlags.BlocksPawn | (PlacementFlags)(1u << (int)GameCollisionChannels.PlayerTraceProjectile);

    // In front of the first door, and away from both; from the ship.
    private static readonly Vector3D s_inFront = new(300, 0, 5);
    private static readonly Vector3D s_away = new(1500, 0, 5);
    private static readonly Vector3D s_inFrontOfOther = new(300, 2000, 5);

    [Fact]
    public void A_door_opens_for_who_stands_before_it_and_every_client_is_told()
    {
        ScriptedRaiders raid = Aboard();
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = Join(raid, 43);
        RoundFrigate frigate = player.Raid.Frigate!;
        FrigateDeviceStates devices = frigate.Devices!;
        FrigateDoors doors = player.Raid.FrigateDoors!;
        Assert.Equal(DoorOpenState.Closed, doors.Get(Near).State.Open);

        raid.StandAt(player, frigate.InWorld(s_inFront));
        raid.Run(Seconds + 0.5);
        Assert.Equal((DoorOpenState.Open, DoorOpenState.Closed), (doors.Get(Near).State.Open, doors.Get(Unpowered).State.Open));
        Assert.Equal(doors.Get(Near).State.Pack(), devices.DoorStates[Near]);
        Assert.All((ScriptedPlayer[])[player, other], seen => Assert.Equal(1, Count(seen, player.Raid.State.FrigateDoorStatesContent(devices))));

        // Whoever comes later has it open from the start.
        ScriptedPlayer late = Join(raid, 44);
        Assert.Equal(1, Count(late, player.Raid.State.FrigateArrivalContent(frigate, landed: true)));

        raid.StandAt(player, frigate.InWorld(s_away));
        raid.Run(Seconds + 0.5);
        Assert.Equal(DoorOpenState.Closed, doors.Get(Near).State.Open);
        Assert.Equal(doors.Get(Near).State.Pack(), devices.DoorStates[Near]);
    }

    [Fact]
    public void Nothing_opens_before_the_ship_is_down()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        raid.StandAt(player, player.Raid.Frigate!.InWorld(s_inFront));
        raid.RunTo(player.Raid.Frigate.LandsAt!.Value - 0.2);
        Assert.Equal(DoorOpenState.Closed, player.Raid.FrigateDoors!.Get(Near).State.Open);
        raid.Run(0.5);
        Assert.Equal(DoorOpenState.Opening, player.Raid.FrigateDoors.Get(Near).State.Open);
    }

    [Fact]
    public void A_dead_raider_opens_nothing_and_an_unpowered_door_opens_for_a_living_one()
    {
        ScriptedRaiders raid = Aboard();
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = Join(raid, 43);
        raid.StandAt(player, player.Raid.Frigate!.InWorld(s_inFrontOfOther));
        raid.StandAt(other, player.Raid.Frigate.InWorld(s_inFront));
        raid.Run(Seconds + 0.5);
        FrigateDoors doors = player.Raid.FrigateDoors!;
        Assert.Equal((DoorOpenState.Open, DoorPowerState.Unpowered), (doors.Get(Unpowered).State.Open, doors.Get(Unpowered).State.Power));
        Assert.Equal(DoorOpenState.Open, doors.Get(Near).State.Open);
        other.Member.Vitals.Kill();
        raid.Run(Seconds + 0.5);
        Assert.Equal((DoorOpenState.Closed, DoorOpenState.Open), (doors.Get(Near).State.Open, doors.Get(Unpowered).State.Open));
    }

    [Fact]
    public void A_shut_door_is_in_the_way_and_an_open_one_is_not()
    {
        ScriptedRaiders raid = Aboard(Ship());
        ScriptedPlayer player = raid.First;
        RoundFrigate frigate = player.Raid.Frigate!;
        Assert.Equal((true, false), Blocked());
        raid.StandAt(player, frigate.InWorld(s_inFront));
        raid.Run(Seconds + 0.5);
        Assert.Equal((false, true), Blocked());
        raid.StandAt(player, frigate.InWorld(s_away));
        raid.Run(Seconds + 0.5);
        Assert.Equal((true, false), Blocked());
        return;

        // For movement and for shots alike: the doorway, and where the leaf of the open door is.
        (bool Doorway, bool Aside) Blocked()
        {
            (bool Doorway, bool Aside) moves = (Overlaps(0), Overlaps(400));
            Assert.Equal(moves, (Shot(0), Shot(400)));
            return moves;
        }

        bool Overlaps(double y) => ArrivalCollisionTests.Blocked(player.Raid.Collision!, frigate.InWorld(new Vector3D(0, y, 100)));

        bool Shot(double y)
        {
            Double3 from = Double3.From(frigate.InWorld(new Vector3D(200, y, 100)));
            Double3 way = Double3.From(frigate.InWorld(new Vector3D(-200, y, 100))) - from;
            return player.Raid.Collision!.Raycast(from.ToVector3D(), way.Normalized().ToVector3(), way.Length(), GameCollisionChannels.PlayerTraceProjectile, CollisionComplexity.Complex) is not null;
        }
    }

    [Fact]
    public void A_raid_without_the_ship_or_with_older_game_data_has_none()
    {
        RoundConfiguration round = Round();
        RoundConfiguration?[] rounds = [null, round with { Frigate = round.Frigate! with { Doors = null } }, round with { Frigate = round.Frigate! with { Devices = null } }];
        Assert.All(rounds, without => Assert.Null(new ScriptedPlayer(gameData: RealMaps.Game(GameNames.Maps.Dam), condition: without).Raid.FrigateDoors));
    }

    private static RoundConfiguration Round()
    {
        RoundConfiguration condition = TestGameData.Data.MapConditions[Condition];
        FrigateDevices design = FrigateDeviceStatesTests.Design;
        return condition with
        {
            Frigate = condition.Frigate! with
            {
                Devices = design with
                {
                    Doors = [new FrigateDoorStart("Door_0", DoorState.Start(false, false, false, true).Pack()), .. design.Doors.Skip(1)],
                },
                Doors = [Door(Near, 0, powered: true), Door(Unpowered, 2000, powered: false)],
            },
        };
    }

    // A door across the way along X, which reacts to who stands in front of it.
    private static FrigateDoor Door(int index, double y, bool powered) => new(
        new DoorPlacement("Ship", $"Door_{index}")
        {
            StartAsPowered = powered,
            OpeningSeconds = Seconds,
            StopsClosing = new DoorStop(new TriggerBox(new Vector3D(0, y, 100), default, new Vector3D(10, 200, 100)), Arcs: true),
        },
        [new TriggerBox(new Vector3D(300, y, 100), default, new Vector3D(200, 200, 160))], [], StaysOpen: false);

    // The shapes of the ship: a deck, and the leaf of the first door, shut and open.
    private static MapCollision Ship()
    {
        MapCollisionBuilder shapes = Builder();
        int ship = shapes.AddCell(Round().Frigate!.Level, []);
        shapes.AddPlacement(shapes.AddBody(Body("deck", boxes: [Box(new Vector3(3000, 3000, 10))])), ship, At(0, 0, -10), InTheWay);
        Leaf(0, DoorPartKind.ClosedLeaf);
        Leaf(400, DoorPartKind.OpenLeaf);
        return shapes.Build();

        void Leaf(double y, DoorPartKind kind)
        {
            shapes.AddPlacement(shapes.AddBody(Body("leaf", boxes: [Box(new Vector3(5, 150, 90))]) with { TraceFlag = ComponentCollisionDefaults.ShapeComponentTraceFlag }), ship,
                At(0, y, 110), InTheWay);
            shapes.MakeDoorPart("Door_0", kind);
        }
    }

    private static ScriptedPlayer Player(MapCollision? ship = null) =>
        new(gameData: RealMaps.Game(GameNames.Maps.Dam), collision: ship is null ? null : ArrivalCollisionTests.Ground(), condition: Round(), arrivals: ship) { Member = { Vanished = true } };

    // Raiders whose clients have the ship, a moment after it came down.
    private static ScriptedRaiders Aboard(MapCollision? ship = null)
    {
        ScriptedRaiders raid = new(Player(ship));
        ReportShip(raid.First);
        raid.RunTo(raid.First.Raid.Frigate!.LandsAt!.Value + 1);
        return raid;
    }

    private static ScriptedPlayer Join(ScriptedRaiders raid, long id)
    {
        ScriptedPlayer player = raid.Join(id);
        player.Member.Vanished = true;
        ReportShip(player);
        raid.Run(2);
        return player;
    }

    private static void ReportShip(ScriptedPlayer player)
    {
        RoundFrigate frigate = player.Raid.Frigate!;
        player.ReportOwnCopy(frigate.LevelFile, frigate.Placed ? frigate.LevelFile + "_LevelInstance_0123456789abcdef_1" : frigate.LevelPackage);
    }

    // How often a client was sent this about the ship.
    private static int Count(ScriptedPlayer player, ActorContentBlock content)
    {
        ChannelBunch expected = Bunches.Actor(player.Raid.State.FrigateManager!.Value.Channel, content);
        return player.Sent.Count(bunch => bunch.Channel == expected.Channel && bunch.PayloadBits == expected.PayloadBits && bunch.Payload.SequenceEqual(expected.Payload));
    }
}
