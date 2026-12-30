using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>The hole the Frigate leaves in the clouds: where and when it opens, and what clients are sent of it.</summary>
public sealed class CloudHoleTests
{
    private const string Condition = "Frigate";
    private const string Cell = "/Game/Synthetic/Maps/Clouds/CELL";

    // The ship below comes down 100 m a second, 10 m of them ahead, and is at these clouds after 22 seconds.
    private const double Clouds = 84000;
    private const double Opens = 21;
    private const double Stays = 60;

    private static readonly FrigateCloudHole s_hole = new("/Game/Synthetic/BP_Hole.BP_Hole_C", 1, Stays, Line(-30000), Line(0), Line(300000));
    private static readonly FrigatePose s_pose = new(Cell, "Pose_1", new Vector3D(1000, 2000, 4000), 90);

    [Fact]
    public void It_opens_a_second_before_the_ship_comes_out_of_the_clouds_where_it_does()
    {
        CloudHole hole = CloudHole.Of(s_hole, s_pose, Clouds)!;

        Assert.Equal((s_hole.Actor, Stays), (hole.Actor, hole.Seconds));
        Assert.Equal(Opens, hole.OpensAfter, 1e-3);
        Assert.Equal(1000, hole.Location.X, 0.1);
        Assert.Equal(2000 - 8000, hole.Location.Y, 0.1);
        Assert.Equal(Clouds, hole.Location.Z, 0.1);
        Assert.Equal(90, hole.Yaw, 1e-6);
    }

    [Fact]
    public void Rotating_the_pose_rotates_the_hole_without_changing_its_timing_or_height()
    {
        FrigatePose rotated = s_pose with { Yaw = 180 };
        CloudHole hole = CloudHole.Of(s_hole, rotated, Clouds)!;

        Assert.Equal(Stays, hole.Seconds);
        Assert.Equal(Opens, hole.OpensAfter, 1e-3);
        Assert.Equal(Clouds, hole.Location.Z, 0.1);
        Assert.Equal(180, hole.Yaw, 1e-6);
    }

    [Fact]
    public void A_ship_that_comes_straight_down_has_the_heading_of_its_place()
    {
        FrigateCloudHole straight = s_hole with { Forward = [] };
        Assert.Equal(s_pose.Yaw, CloudHole.Of(straight, s_pose, Clouds)!.Yaw);
    }

    [Fact]
    public void It_opens_at_once_when_the_ship_is_at_the_clouds_from_the_start()
    {
        Assert.Equal(0, CloudHole.Of(s_hole, s_pose, 300000)!.OpensAfter);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(400000.0)]
    [InlineData(1000.0)]
    public void A_ship_that_does_not_come_through_clouds_leaves_none(double? clouds)
    {
        Assert.Null(CloudHole.Of(s_hole, s_pose, clouds));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_inputs_return_null(double badValue)
    {
        Assert.Null(CloudHole.Of(s_hole, s_pose, badValue));
        Assert.Null(CloudHole.Of(s_hole, s_pose with { Yaw = badValue }, Clouds));
        Assert.Null(CloudHole.Of(s_hole, s_pose with { Location = new Vector3D(badValue, 2000, 4000) }, Clouds));
        Assert.Null(CloudHole.Of(s_hole, s_pose with { Location = new Vector3D(1000, badValue, 4000) }, Clouds));
        Assert.Null(CloudHole.Of(s_hole, s_pose with { Location = new Vector3D(1000, 2000, badValue) }, Clouds));
    }

    [Fact]
    public void A_raids_ship_leaves_it_open_for_its_time()
    {
        RoundConfiguration round = Round(s_hole);
        RoundFrigate frigate = RoundFrigate.Of(round, [s_pose], [], 1, Clouds)!;
        Assert.Null(frigate.HoleAt(1000));

        frigate.Advance(100, 0);
        double opens = frigate.EntersAt!.Value + frigate.CloudHole!.OpensAfter;
        Assert.Null(frigate.HoleAt(opens - 0.01));
        Assert.Equal(opens, frigate.HoleAt(opens)?.OpenedAt);
        Assert.Equal(opens, frigate.HoleAt(opens + Stays - 0.01)?.OpenedAt);
        Assert.Null(frigate.HoleAt(opens + Stays));

        // Game data that does not hold it, and a sky without clouds.
        Assert.Null(RoundFrigate.Of(Round(null), [s_pose], [], 1, Clouds)!.CloudHole);
        Assert.Null(RoundFrigate.Of(round, [s_pose], [], 1)!.CloudHole);
    }

    [RealDataFact]
    public void A_client_gets_it_when_it_opens_until_it_has_closed()
    {
        ScriptedPlayer session = Start(out double at);
        (int channel, double opens) = Hole(session, at);
        session.Service(opens - 0.1);
        Assert.DoesNotContain(session.Sent, bunch => bunch.Channel == channel);

        Serve(session, opens + 0.01);
        ChannelBunch open = Assert.Single(session.Sent, bunch => bunch.Channel == channel);
        Assert.True(open.Opened);
        CheckOpen(session, open);

        // Its class is named before it.
        Assert.InRange(session.Sent.FindLastIndex(bunch => bunch.PackageExports), 0, session.Sent.IndexOf(open) - 1);

        session.Service(opens + Stays - 0.1);
        Assert.Single(session.Sent, bunch => bunch.Channel == channel);
        Serve(session, opens + Stays + 0.01);
        ChannelBunch close = Assert.Single(session.Sent, bunch => bunch.Channel == channel && bunch != open);
        Assert.NotNull(close.CloseReason);
        Serve(session, opens + (2 * Stays));
        Assert.Equal(2, session.Sent.Count(bunch => bunch.Channel == channel));
    }

    /// <summary>A client plays the sound and the shake only for a hole that opened a few seconds ago, so it has to be told when that was.</summary>
    [RealDataFact]
    public void A_client_that_joins_later_learns_when_it_opened()
    {
        ScriptedPlayer first = Start(out double at);
        (int channel, double opens) = Hole(first, at);
        first.Service(opens + 30);

        ScriptedPlayer late = Join(first, 43, opens + 31);
        ChannelBunch open = Assert.Single(late.Sent, bunch => bunch.Channel == channel);
        CheckOpen(late, open);

        first.Service(opens + Stays + 1);
        ScriptedPlayer last = Join(first, 44, opens + Stays + 2);
        Assert.DoesNotContain(last.Sent, bunch => bunch.Channel == channel);
    }

    [RealDataFact]
    public void A_client_that_refuses_it_still_learns_of_the_landing()
    {
        ScriptedPlayer session = Start(out double at);
        (int channel, double opens) = Hole(session, at);
        Serve(session, opens + 0.01);
        session.Channels.ActorChannelFailed(channel);

        RoundFrigate frigate = session.Raid.Frigate!;
        int manager = session.Raid.State.FrigateManager!.Value.Channel;
        int before = session.Sent.Count(bunch => bunch.Channel == manager);
        Serve(session, opens + frigate.LandsAt!.Value - frigate.HoleAt(session.Raid.WorldSeconds(opens + 0.1))!.Value.OpenedAt);
        Assert.Equal(before + 1, session.Sent.Count(bunch => bunch.Channel == manager));
        Assert.Single(session.Sent, bunch => bunch.Channel == channel);
    }

    [RealDataFact]
    public void A_raid_without_the_ship_or_the_clouds_has_no_channel_for_it()
    {
        ScriptedPlayer regular = new(gameData: Game(Clouds));
        Assert.Equal((null, 0), (regular.Raid.CloudHoleBunches, regular.Raid.Channels.CloudHole.Count));

        ScriptedPlayer clear = new(gameData: Game(null), condition: Round(s_hole));
        Assert.NotNull(clear.Raid.Frigate);
        Assert.Equal((null, 0), (clear.Raid.CloudHoleBunches, clear.Raid.Channels.CloudHole.Count));
    }

    /// <summary>The seconds from the ship's first sound to the hole, on the maps whose Frigate brings its own clouds.</summary>
    /// <param name="map">The map.</param>
    /// <param name="earliest">The earliest it opens over any of the map's places.</param>
    /// <param name="latest">The latest.</param>
    [Theory]
    [InlineData(GameNames.Maps.Dam, 9.8, 10)]
    [InlineData(GameNames.Maps.BuriedCity, 6.65, 6.8)]
    [InlineData(GameNames.Maps.Spaceport, 7.4, 7.55)]
    [InlineData(GameNames.Maps.BlueGate, 11.2, 11.6)]
    [InlineData(GameNames.Maps.PendolaPass, 9.7, 9.8)]
    [InlineData(GameNames.Maps.RivenTides, 4.2, 4.3)]
    public void The_ship_comes_through_the_clouds_of_each_map(string map, double earliest, double latest)
    {
        RaidGameData game = RealMaps.Game(map);
        RoundConfiguration round = TestGameData.Data.MapConditions[Condition];
        if (game.LacksFrigateCloudHole(round))
        {
            Assert.Skip("The game data was extracted before it had the hole the Frigate leaves in the clouds");
        }

        ScriptedPlayer session = new(gameData: game, condition: round);
        Assert.Equal(1, session.Raid.Channels.CloudHole.Count);
        double clouds = game.Map.LightingScenarios.Single(lighting => lighting.Tag == session.Raid.Lighting).CloudBottom!.Value;
        Assert.All(game.Map.FrigatePoses, pose =>
        {
            CloudHole hole = CloudHole.Of(round.Frigate!.CloudHole!, pose, clouds)!;
            Assert.InRange(hole.OpensAfter, earliest, latest);
            Assert.InRange(hole.Location.Z, clouds - 10, clouds + 10);
        });
    }

    /// <summary>A client's way through a raid of a real map, whose every other object it is sent as well.</summary>
    /// <param name="map">The map.</param>
    [Theory]
    [InlineData(GameNames.Maps.Dam)]
    [InlineData(GameNames.Maps.BuriedCity)]
    public void A_client_on_a_map_gets_it_when_the_ship_comes_through_the_clouds(string map)
    {
        RaidGameData game = RealMaps.Game(map);
        RoundConfiguration round = TestGameData.Data.MapConditions[Condition];
        if (game.LacksFrigateCloudHole(round))
        {
            Assert.Skip("The game data was extracted before it had the hole the Frigate leaves in the clouds");
        }

        ScriptedPlayer session = new(gameData: game, condition: round);
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        (int channel, double opens) = Hole(session, at);
        Serve(session, opens - 0.1);
        Assert.DoesNotContain(session.Sent, bunch => bunch.Channel == channel);
        Serve(session, opens + 0.01);
        CheckOpen(session, Assert.Single(session.Sent, bunch => bunch.Channel == channel));
    }

    private static RoundConfiguration Round(FrigateCloudHole? hole)
    {
        RoundConfiguration condition = TestGameData.Data.MapConditions[Condition];
        return condition with { Frigate = condition.Frigate! with { CloudHole = hole } };
    }

    // A map with nothing on it but a place for the ship, under clouds of that height.
    private static RaidGameData Game(double? clouds) => SyntheticHarvester.EmptyMap(Cell, content => content with
    {
        FrigatePoses = [s_pose],
        LightingScenarios = [.. content.LightingScenarios.Select(lighting => lighting with { CloudBottom = clouds })],
    });

    private static ScriptedPlayer Start(out double at)
    {
        ScriptedPlayer session = new(gameData: Game(Clouds), condition: Round(s_hole));
        session.Possess();
        (_, at) = session.Settle(30, 100);
        return session;
    }

    private static ScriptedPlayer Join(ScriptedPlayer first, long user, double at)
    {
        ScriptedPlayer late = new(first, user);
        late.Possess();
        (_, at) = late.Settle(30, at);
        Serve(late, at);
        return late;
    }

    // The hole's channel, and the time of a service at which it opens.
    private static (int Channel, double Opens) Hole(ScriptedPlayer session, double at) =>
        (session.Raid.Channels.CloudHole.First, at + session.Raid.Frigate!.CloudOpensAt!.Value - session.Raid.WorldSeconds(at));

    // The client gets the name of the class first, then the actor.
    private static void Serve(ScriptedPlayer session, double at)
    {
        for (int step = 0; step < 3; step++)
        {
            session.Service(at + (step * 0.03));
        }
    }

    private static void CheckOpen(ScriptedPlayer session, ChannelBunch open)
    {
        RoundFrigate frigate = session.Raid.Frigate!;
        CloudHole hole = frigate.CloudHole!;
        OpenCloudHole state = new(frigate.CloudOpensAt!.Value);
        SpawnedWorldActor actor = session.Raid.CloudHoleBunches!.Actor(open.Channel, state);
        Assert.Equal(actor.Open(open.Sequence!.Value).Payload, open.Payload);
        Assert.Equal(hole.Location, actor.Location);

        ValueCodec values = new(GameReplication.Catalog, [KnownEnums.NetRole]);
        Dictionary<string, object?> sent = new PropertyCodec(values).Decode(new PropertyLayout(GameReplication.Catalog, ClassPaths.ReplicatedCloudDispersionActor),
            Assert.Single(actor.Content), swapActorRoles: false);
        Assert.Equal((float)state.OpenedAt, sent[PropertyNames.StartTimestamp]);
        Assert.Equal(hole.Yaw, Assert.IsType<Rotator>(sent[PropertyNames.GrowthFrame]).Yaw, 0.01);
    }

    private static FloatCurveKey[] Line(float from) =>
        [new(0, from, CurveInterpolation.Linear, 0, 0), new(30, 0, CurveInterpolation.Linear, 0, 0)];
}
