using System.Collections.Immutable;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>The Frigate of a map condition in a raid: where it stays, when it arrives and what clients are sent of it.</summary>
public sealed class RoundFrigateTests
{
    private const string Condition = "Frigate";
    private const string Folder = "/Game/Synthetic/Ship/";

    // How the engine names a client's copy of a level its map places.
    private const string OwnSuffix = "_LevelInstance_0123456789abcdef_1";

    private static readonly RoundConfiguration s_round = new("Ship", "/Game/Synthetic/Ship", "Online.RoundConfiguration.Ship", 1, false,
        new GameplayTagQuery([], []), new GameplayTagQuery([], []), [], [])
    {
        Actors = [new RoundActor("/Game/Synthetic/BP_Manager.BP_Manager_C", ClassPaths.FrigateRoundManager)],
        Frigate = new FrigateArrival(Folder + "LI_Ship", "Ship_0", "/Game/Synthetic/BP_Descent.BP_Descent_C", 30),
    };

    private static readonly ImmutableArray<FrigatePose> s_poses =
        [new("Cell", "One", new Vector3D(1, 2, 3), 0), new("Cell", "Two", new Vector3D(4, 5, 6), 90), new("Cell", "Three", new Vector3D(7, 8, 9), 270)];

    [Fact]
    public void A_raid_has_a_ship_only_with_a_round_that_brings_one_to_a_map_with_a_place_for_it()
    {
        Assert.NotNull(RoundFrigate.Of(s_round, s_poses, [], 1));
        Assert.Null(RoundFrigate.Of(s_round, [], [], 1));
        Assert.Null(RoundFrigate.Of(s_round with { Frigate = null }, s_poses, [], 1));
        Assert.Null(RoundFrigate.Of(s_round with { Actors = null }, s_poses, [], 1));
    }

    [Fact]
    public void The_seed_picks_the_place()
    {
        FrigatePose[] picks = [.. Enumerable.Range(0, 60).Select(seed => RoundFrigate.Of(s_round, s_poses, [], seed)!.Pose)];
        Assert.Equal(picks, Enumerable.Range(0, 60).Select(seed => RoundFrigate.Of(s_round, s_poses, [], seed)!.Pose));
        Assert.Equal(s_poses.Length, picks.Distinct().Count());
    }

    [Fact]
    public void Clients_load_the_level_under_the_name_of_the_actor_that_brings_it()
    {
        RoundFrigate frigate = RoundFrigate.Of(s_round, s_poses, [new PlacedLevel(Folder + "LI_Other", "LI_Other")], 1)!;
        Assert.Equal((false, "BP_Manager_C_0_LI_Ship", Folder + "BP_Manager_C_0_LI_Ship", Folder + "LI_Ship"), (frigate.Placed, frigate.Level, frigate.LevelPackage, frigate.LevelFile));
    }

    [Fact]
    public void A_level_the_map_places_goes_by_its_own_name()
    {
        RoundFrigate frigate = RoundFrigate.Of(s_round, s_poses, [new PlacedLevel(Folder + "LI_Ship", "LI_Ship")], 1)!;
        Assert.Equal((true, Folder + "LI_Ship"), (frigate.Placed, frigate.LevelPackage));
    }

    [Fact]
    public void What_is_aboard_turns_with_the_ship()
    {
        // The ship is at (4, 5, 6) and turned by a quarter.
        RoundFrigate frigate = RoundFrigate.Of(s_round, [s_poses[1]], [], 1)!;
        Assert.InRange(ArcRoutes.Distance(frigate.InWorld(new Vector3D(100, 20, -30)), new Vector3D(-16, 105, -24)), 0, 0.001);
        Assert.Equal(new Rotator(10, 120, 5), frigate.InWorld(new Rotator(10, 30, 5)));
    }

    /// <summary>A client finds something aboard by the name its own level of the ship has, and that of the world inside, which never changes.</summary>
    /// <param name="map">A map that places the ship, or one whose clients load it.</param>
    [Theory]
    [InlineData(GameNames.Maps.Dam)]
    [InlineData(GameNames.Maps.RivenTides)]
    public void What_is_aboard_is_named_in_the_level_the_raid_knows_the_ship_by(string map)
    {
        GameDataSet data = TestGameData.Data;
        RoundConfiguration round = data.MapConditions[Condition];
        MapData place = data.Map(map);
        MapPaths paths = new(place);
        ulong thing = paths.MapObject(RoundFrigate.LevelIn(paths, round, place.CellLevels), "Thing_0");
        string[] names = [.. Records(Bunches.Exports(paths.Exports(), [thing])).Select(record => record.Path)];
        string package = RoundFrigate.LevelPackageOf(round.Frigate!, RoundFrigate.LevelOf(round)!, place.CellLevels);
        Assert.Equal(((string[])[package, round.Frigate!.Level.Split('/')[^1], place.World.PersistentLevelName, "Thing_0"]).Order(), names.Order());
    }

    [Fact]
    public void The_ship_arrives_a_minute_into_the_raid_whenever_that_started()
    {
        RoundFrigate frigate = RoundFrigate.Of(s_round, s_poses, [], 1)!;
        Assert.Null(frigate.EntersAt);
        Assert.False(frigate.Landed(1000));

        frigate.Advance(105, 5);
        Assert.Equal((160.0, 190.0), (frigate.EntersAt!.Value, frigate.LandsAt!.Value));

        // A raid whose clock is moved keeps the arrival clients were told.
        frigate.Advance(106, 500);
        Assert.Equal(160, frigate.EntersAt);
        Assert.False(frigate.Landed(189.9));
        Assert.True(frigate.Landed(190));
    }

    /// <summary>What the ship is made of here: a beam 100 cm in front of its place and 20 cm above it, whichever way the ship is turned.</summary>
    [Fact]
    public void The_ship_is_in_the_way_once_it_has_come_down()
    {
        RoundConfiguration condition = TestGameData.Data.MapConditions[Condition];
        ScriptedPlayer session = Start(out double at, ArrivalCollisionTests.Ground(), ArrivalCollisionTests.Shapes(condition.Frigate!.Level));
        RoundFrigate frigate = session.Raid.Frigate!;
        double turn = frigate.Pose.Yaw * Math.PI / 180;
        Vector3D place = frigate.Pose.Location;
        Vector3D beam = new(place.X + (100 * Math.Cos(turn)), place.Y + (100 * Math.Sin(turn)), place.Z + 20);
        double lands = at + frigate.LandsAt!.Value - session.Raid.WorldSeconds(at);

        // Not while it comes down, which it does from far above.
        session.Service(lands - 0.2);
        session.Service(lands - 0.1);
        Assert.False(ArrivalCollisionTests.Blocked(session.Raid.Collision!, beam));
        session.Service(lands + 0.1);
        session.Service(lands + 0.2);
        Assert.True(ArrivalCollisionTests.Blocked(session.Raid.Collision!, beam));
        Assert.False(ArrivalCollisionTests.Blocked(session.Raid.Collision!, beam with { Z = beam.Z + 50 }));
    }

    [Fact]
    public void Only_a_raid_with_the_condition_keeps_the_shapes_of_the_ship()
    {
        RoundConfiguration condition = TestGameData.Data.MapConditions[Condition];
        Assert.Single(Shapes(condition, condition.Frigate!.Level).Placements);
        Assert.Empty(Shapes(null, condition.Frigate.Level).Placements);
        Assert.Single(Shapes(null, ExtractorClasses.ExtractorPackage).Placements);
        return;

        static MapCollision Shapes(RoundConfiguration? condition, string package) =>
            new ScriptedPlayer(condition: condition, collision: ArrivalCollisionTests.Ground(), arrivals: ArrivalCollisionTests.Shapes(package)).Worlds.Collision!.Arrivals!;
    }

    [Fact]
    public void A_raid_without_the_condition_has_no_ship()
    {
        ScriptedPlayer session = new();
        Assert.Null(session.Raid.Frigate);
        Assert.Null(session.Raid.State.FrigateManager);
        Assert.Equal((0UL, 0UL), (session.Raid.Imports.FrigateShip, session.Raid.Imports.FrigateDescent));
    }

    [Fact]
    public void A_client_is_told_the_ships_level_place_and_times_once()
    {
        ScriptedPlayer session = Start(out double at, map: GameNames.Maps.RivenTides);
        RoundFrigate frigate = session.Raid.Frigate!;
        Assert.False(frigate.Placed);
        (int channel, _) = session.Raid.State.FrigateManager!.Value;
        ActorContentBlock content = session.Raid.State.FrigateArrivalContent(frigate, landed: false);
        session.Service(at + 1);
        Assert.Equal(1, Count(session, channel, content));

        Dictionary<string, object?> values = Decode(session, ClassPaths.FrigateRoundManager, content);
        Assert.Equal((float)frigate.EntersAt!.Value, values[PropertyNames.ServerFrigateEntryTime]);
        Assert.Equal((float)frigate.DescentSeconds, values[PropertyNames.ServerFrigateSpawnDuration]);
        Assert.Equal(true, values[PropertyNames.HasEntryLandingTransform]);
        Assert.Equal(frigate.Pose.Location, values[$"{PropertyNames.EntryLandingTransform}.{PropertyNames.Translation}"]);
        Assert.Equal(frigate.Pose.Location, values[$"{PropertyNames.LevelStreamingData}.{PropertyNames.LevelStreamLocation}"]);
        Assert.Equal(frigate.Level, values[$"{PropertyNames.LevelStreamingData}.{PropertyNames.LevelName}"]);
        Assert.Equal(frigate.LevelFile, values[$"{PropertyNames.LevelStreamingData}.{PropertyNames.AssetPath}"]);
        Assert.DoesNotContain(PropertyNames.HasFinishedEntryServer, values.Keys);
    }

    /// <summary>A client told to load the level of a ship it has with the map gets a second one, whose parts it shows before the ship comes.</summary>
    /// <param name="map">A map that places the ship.</param>
    [Theory]
    [InlineData(GameNames.Maps.Dam)]
    [InlineData(GameNames.Maps.BuriedCity)]
    [InlineData(GameNames.Maps.Spaceport)]
    [InlineData(GameNames.Maps.BlueGate)]
    [InlineData(GameNames.Maps.PendolaPass)]
    public void A_client_that_has_the_ship_with_its_map_is_not_told_to_load_it(string map)
    {
        ScriptedPlayer session = Start(out double at, map: map);
        RoundFrigate frigate = session.Raid.Frigate!;
        if (!frigate.Placed)
        {
            Assert.Skip("The game data was extracted before it had the levels the cells of a map place");
        }

        ActorContentBlock content = session.Raid.State.FrigateArrivalContent(frigate, landed: false);
        Dictionary<string, object?> values = Decode(session, ClassPaths.FrigateRoundManager, content);
        Assert.DoesNotContain(values.Keys, name => name.StartsWith(PropertyNames.LevelStreamingData, StringComparison.Ordinal));
        Assert.Equal(true, values[PropertyNames.HasEntryLandingTransform]);
        Assert.Equal(1, Count(session, session.Raid.State.FrigateManager!.Value.Channel, content));

        // The ship is named by the client's own name of its level.
        string own = ReportShip(session);
        Settle(session, ref at);
        Assert.Empty(session.Channels.TakeUnknownLevels());
        Assert.Contains(session.Sent.Where(bunch => bunch.PackageExports).SelectMany(Records), record => record.OuterGuid == 0 && record.Path == own);
        Assert.Single(session.Sent, bunch => bunch.Opened && bunch.Channel == session.Raid.State.FrigateShipChannel);
        Assert.Single(session.Sent, bunch => bunch.Opened && bunch.Channel == session.Raid.State.FrigateDescent!.Value.Channel);
    }

    [Theory]
    [InlineData(GameNames.Maps.Dam)]
    [InlineData(GameNames.Maps.RivenTides)]
    public void The_ship_flies_down_for_a_client_that_has_its_level(string map)
    {
        ScriptedPlayer session = Start(out double at, map: map);
        RoundFrigate frigate = session.Raid.Frigate!;
        (int channel, ulong guid) = session.Raid.State.FrigateDescent!.Value;
        session.Service(at += 1);
        Assert.DoesNotContain(session.Sent, bunch => bunch.Channel == channel || bunch.Channel == session.Raid.State.FrigateShipChannel);

        ReportShip(session);
        Settle(session, ref at);
        ChannelBunch open = Assert.Single(session.Sent, bunch => bunch.Channel == channel);
        SpawnedWorldActor actor = session.Raid.State.FrigateDescentActor(frigate);
        Assert.Equal((guid, frigate.Pose.Location, frigate.Pose.Yaw), (actor.Guid, actor.Location, actor.Rotation.Yaw));
        Assert.Equal(actor.Open(open.Sequence!.Value).Payload, open.Payload);
        Assert.True(open.Opened);

        // The ship, its place and the class of the actor are named before it and the ship open.
        ChannelBunch ship = Assert.Single(session.Sent, bunch => bunch.Channel == session.Raid.State.FrigateShipChannel);
        Assert.Equal(session.Raid.State.FrigateShipOpen(frigate, ship.Sequence!.Value).Payload, ship.Payload);
        ulong[] needed = [session.Raid.Imports.FrigateShip, session.Raid.Imports.FrigateDescent, session.Raid.Imports.FrigatePoses[frigate.Pose]];
        int named = session.Sent.FindIndex(bunch => bunch.PackageExports && needed.All(id => Records(bunch).Any(record => record.Guid == id)));
        Assert.InRange(named, 0, Math.Min(session.Sent.IndexOf(open), session.Sent.IndexOf(ship)) - 1);

        Dictionary<string, object?> values = Decode(session, ClassPaths.MultiStageSpawnOrchestrator, Assert.Single(actor.Content));
        Assert.Equal(session.Raid.Imports.FrigateShip, values[$"{PropertyNames.OrchestrationInfo}.{PropertyNames.ActorOrchestratedAround}"]);
        Assert.Equal(frigate.EntersAt, values[$"{PropertyNames.OrchestrationInfo}.{PropertyNames.StartTime}"]);
        Assert.Equal(frigate.LandsAt, values[$"{PropertyNames.OrchestrationInfo}.{PropertyNames.CompleteTime}"]);
    }

    [Fact]
    public void A_client_learns_of_the_landing_once()
    {
        ScriptedPlayer session = Start(out double at);
        RoundFrigate frigate = session.Raid.Frigate!;
        (int channel, _) = session.Raid.State.FrigateManager!.Value;
        ActorContentBlock landed = session.Raid.State.FrigateLandedContent();
        double lands = at + frigate.LandsAt!.Value - session.Raid.WorldSeconds(at);
        session.Service(lands - 0.1);
        Assert.Equal(0, Count(session, channel, landed));
        session.Service(lands + 0.1);
        session.Service(lands + 0.2);
        Assert.Equal(1, Count(session, channel, landed));
    }

    [Fact]
    public void A_client_that_joins_during_the_descent_gets_all_of_it_once()
    {
        ScriptedPlayer first = Start(out double at);
        RoundFrigate frigate = first.Raid.Frigate!;
        double enters = at + frigate.EntersAt!.Value - first.Raid.WorldSeconds(at);
        first.Service(enters + 5);

        ScriptedPlayer late = new(first, 43);
        late.Possess();
        (_, at) = late.Settle(30, enters + 6);
        ReportShip(late);
        Settle(late, ref at);

        WorldState state = late.Raid.State;
        int manager = state.FrigateManager!.Value.Channel;
        Assert.Equal(1, Count(late, manager, state.FrigateArrivalContent(frigate, landed: false)));
        Assert.Single(late.Sent, bunch => bunch.Channel == state.FrigateDescent!.Value.Channel && bunch.Opened);
        late.Service(enters + frigate.DescentSeconds + 0.1);
        late.Service(enters + frigate.DescentSeconds + 0.2);
        Assert.Equal(1, Count(late, manager, state.FrigateLandedContent()));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void A_client_that_cannot_show_the_descent_still_learns_of_the_landing(bool descent, int told)
    {
        ScriptedPlayer session = Start(out double at);
        RoundFrigate frigate = session.Raid.Frigate!;
        WorldState state = session.Raid.State;
        double lands = at + frigate.LandsAt!.Value - session.Raid.WorldSeconds(at);
        session.Service(at += 1);
        session.Channels.ActorChannelFailed((descent ? state.FrigateDescent : state.FrigateManager)!.Value.Channel);
        ReportShip(session);
        Settle(session, ref at);

        Assert.DoesNotContain(session.Sent, bunch => bunch.Channel == state.FrigateDescent!.Value.Channel);
        session.Service(lands + 0.1);
        Assert.Equal(told, Count(session, state.FrigateManager!.Value.Channel, state.FrigateLandedContent()));
    }

    [Fact]
    public void A_client_that_closed_the_channel_of_the_ship_still_gets_its_descent()
    {
        ScriptedPlayer session = Start(out double at);
        WorldState state = session.Raid.State;
        session.Channels.ActorChannelFailed(state.FrigateShipChannel!.Value);
        ReportShip(session);
        Settle(session, ref at);
        Assert.DoesNotContain(session.Sent, bunch => bunch.Channel == state.FrigateShipChannel);
        Assert.Single(session.Sent, bunch => bunch.Opened && bunch.Channel == state.FrigateDescent!.Value.Channel);
    }

    [Fact]
    public void A_raid_on_a_map_without_a_place_for_the_ship_goes_on_without_it()
    {
        GameDataSet data = TestGameData.Data;
        RaidGameData map = new(data, data.Map(GameNames.Maps.StellaMontis), ShippedContent.Value);
        ScriptedPlayer session = new(gameData: map, condition: data.MapConditions[Condition]);
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        session.Service(at + 100);
        Assert.Null(session.Raid.Frigate);
        Assert.DoesNotContain(session.Sent, bunch => bunch.Channel == session.Raid.State.FrigateDescent?.Channel);
    }

    [Fact]
    public void Its_cannon_hangs_from_it_the_way_the_ship_is_turned()
    {
        // Ten metres ahead of the ship's middle and fifty below, upside down.
        Transform mount = new(new Quaternion(0, -1, 0, 0), new Vector3D(1000, 0, -5000), new Vector3D(1, 1, 1));
        RoundFrigate frigate = RoundFrigate.Of(s_round with { Frigate = s_round.Frigate! with { CannonMount = mount } }, [s_poses[1]], [], 1)!;

        (Vector3D location, Rotator rotation) = frigate.Cannon!.Value;
        Assert.InRange(ArcRoutes.Distance(location, new Vector3D(4, 1005, -4994)), 0, 0.01);
        Double3 up = ArcHoverMath.Rotate(ArcHoverMath.FromRotator(rotation), new Double3(0, 0, 1));
        Assert.InRange(up.Z, -1.0001, -0.9999);
        Double3 ahead = ArcHoverMath.Rotate(ArcHoverMath.FromRotator(rotation), new Double3(1, 0, 0));
        Assert.InRange(ahead.Y, -1.0001, -0.9999);

        Assert.Null(RoundFrigate.Of(s_round, s_poses, [], 1)!.Cannon);
    }

    [Fact]
    public void Its_cannon_is_there_once_it_landed()
    {
        ScriptedPlayer session = Start(out double at);
        RaidGameData game = session.Raid.GameData;
        if (game.LacksFrigateCannon(TestGameData.Data.MapConditions[Condition]))
        {
            Assert.Skip("The game data was extracted before it had the Frigate's cannon");
        }

        RoundFrigate frigate = session.Raid.Frigate!;
        double lands = at + frigate.LandsAt!.Value - session.Raid.WorldSeconds(at);
        session.Service(lands - 0.5);
        Assert.Null(session.Raid.FrigateCannon);

        session.Service(lands + 0.1);
        WorldArc cannon = session.Raid.FrigateCannon!;
        Assert.Same(FrigateCannonArc.Class, cannon.Class);
        Assert.Equal(frigate.Cannon!.Value.Location, cannon.Location);
        session.Service(lands + 5);
        Assert.Same(cannon, Assert.Single(session.Raid.Arcs.All, arc => arc.Class == FrigateCannonArc.Class));
    }

    [Fact]
    public void Frigate_cannon_arc_class_and_enemy_type_are_defined()
    {
        Assert.False(string.IsNullOrWhiteSpace(FrigateCannonArc.Class.Class.Class));
        Assert.False(string.IsNullOrWhiteSpace(FrigateCannonArc.Class.EnemyType));
        Assert.Contains(Arcs.All, arc => arc == FrigateCannonArc.Class);
    }

    [RealDataTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Game_data_from_before_the_cannon_gives_a_raid_whose_ship_lands_without_one(bool knowsArc)
    {
        // Neither the ARC nor where it hangs, or the ARC alone, whose weapon was not read yet.
        GameDataContent content = GadgetFoundationTests.BaseContent;
        string cannon = FrigateCannonArc.Class.Class.Class;
        GameDataSet data = GameDataSet.Create(content with
        {
            ArcDamageModels = knowsArc ? content.ArcDamageModels : [.. content.ArcDamageModels.Where(model => model.ArcClass != cannon)],
            ArcWeapons = [.. content.ArcWeapons.Where(set => set.ArcClass != cannon)],
            MapConditions =
            [
                .. content.MapConditions.Select(condition => condition.Frigate is { } ship ? condition with { Frigate = ship with { CannonMount = knowsArc ? ship.CannonMount : null } } : condition),
            ],
        });
        RaidGameData old = new(data, data.Map(GameNames.Maps.Dam), ShippedContent.Value);
        RoundConfiguration round = data.MapConditions[Condition];
        Assert.True(old.LacksFrigateCannon(round));
        Assert.False(old.LacksFrigateCannon(null));

        ScriptedPlayer session = new(gameData: old, condition: round);
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        RoundFrigate frigate = session.Raid.Frigate!;
        double lands = at + frigate.LandsAt!.Value - session.Raid.WorldSeconds(at);
        session.Service(lands + 0.1);
        session.Service(lands + 10);
        Assert.True(frigate.Landed(session.Raid.WorldSeconds(lands + 10)));
        Assert.Empty(session.Raid.Arcs.Missiles);
        Assert.Equal(old.ArcBuilds.ContainsKey(FrigateCannonArc.Class) && round.Frigate!.CannonMount is not null, session.Raid.FrigateCannon is not null);
        Assert.Equal(old.ArcBuilds.ContainsKey(FrigateCannonArc.Class) ? AdminRefusal.None : AdminRefusal.NoArcData, session.Channels.SpawnArc(FrigateCannonArc.Class, out _));
    }

    [Fact]
    public void A_client_that_joins_after_the_landing_finds_the_ship_there()
    {
        ScriptedPlayer first = Start(out double at);
        RoundFrigate frigate = first.Raid.Frigate!;
        double lands = at + frigate.LandsAt!.Value - first.Raid.WorldSeconds(at);
        first.Service(lands + 1);

        ScriptedPlayer late = new(first, 43);
        late.Possess();
        (_, at) = late.Settle(30, lands + 2);
        ReportShip(late);
        Settle(late, ref at);
        Assert.Equal(1, Count(late, late.Raid.State.FrigateManager!.Value.Channel, late.Raid.State.FrigateArrivalContent(frigate, landed: true)));
        Assert.Equal(true, Decode(late, ClassPaths.FrigateRoundManager, late.Raid.State.FrigateArrivalContent(frigate, landed: true))[PropertyNames.HasFinishedEntryServer]);
        Assert.DoesNotContain(late.Sent, bunch => bunch.Channel == late.Raid.State.FrigateDescent!.Value.Channel);

        // It has the ship where the map places it, if that does, and puts it at its place.
        ChannelBunch ship = Assert.Single(late.Sent, bunch => bunch.Channel == late.Raid.State.FrigateShipChannel);
        Assert.Equal(late.Raid.State.FrigateShipOpen(frigate, ship.Sequence!.Value).Payload, ship.Payload);
    }

    [Fact]
    public void Only_the_ships_level_may_come_from_another_file()
    {
        ScriptedPlayer session = Start(out _, map: GameNames.Maps.RivenTides);
        IPlayerChannelsContext context = session.Channels;
        RoundFrigate frigate = session.Raid.Frigate!;
        Report(session, frigate.LevelPackage, Folder + "Other");
        Report(session, session.Raid.GameData.Map.MapPackage, frigate.LevelFile);
        Assert.False(context.LevelVisible(frigate.LevelPackage));
        Assert.Equal(2, session.Channels.TakeUnknownLevels().Count);
        ReportShip(session);
        Assert.True(context.LevelVisible(frigate.LevelPackage));
        Assert.Empty(session.Channels.TakeUnknownLevels());

        // A raid without the ship has no such level.
        ScriptedPlayer regular = new();
        regular.Possess();
        Report(regular, frigate.LevelPackage, frigate.LevelFile);
        Assert.Equal($"player {regular.Member.Id}: {frigate.LevelPackage} from {frigate.LevelFile}", Assert.Single(regular.Channels.TakeUnknownLevels()));
    }

    // A raider who stands in a raid with the Frigate, with the time of the next service.
    private static ScriptedPlayer Start(out double at, MapCollision? collision = null, MapCollision? arrivals = null, string map = GameNames.Maps.Dam)
    {
        ScriptedPlayer session = new(gameData: RealMaps.Game(map), condition: TestGameData.Data.MapConditions[Condition], collision: collision, arrivals: arrivals);
        session.Possess();
        (_, at) = session.Settle(30, 100);
        return session;
    }

    // The client has the ship's level: as the raid had it loaded, or under a name of its own when the map places it.
    private static string ReportShip(ScriptedPlayer session)
    {
        RoundFrigate frigate = session.Raid.Frigate!;
        string name = frigate.Placed ? frigate.LevelFile + OwnSuffix : frigate.LevelPackage;
        Report(session, name, frigate.LevelFile);
        return name;
    }

    private static void Settle(ScriptedPlayer session, ref double at)
    {
        for (int step = 0; step < 5; step++)
        {
            session.Service(at += 0.1);
        }
    }

    private static IEnumerable<StaticObjectExport> Records(ChannelBunch bunch) =>
        ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Exports.Records.Values.OfType<StaticObjectExport>();

    private static void Report(ScriptedPlayer session, string package, string file) =>
        session.Call(FunctionNames.ServerUpdateMultipleLevelsVisibility, new Dictionary<string, object?>
        {
            [PropertyNames.LevelVisibilities] = new object?[] { new LevelVisibility(package, file, true, false, new VisibilityTransaction(1, false)) },
        });

    private static int Count(ScriptedPlayer session, int channel, ActorContentBlock content)
    {
        ChannelBunch expected = Bunches.Actor(channel, content);
        return session.Sent.Count(bunch => bunch.Channel == channel && bunch.PayloadBits == expected.PayloadBits && bunch.Payload.SequenceEqual(expected.Payload));
    }

    private static Dictionary<string, object?> Decode(ScriptedPlayer session, string classPath, ActorContentBlock content)
    {
        ValueCodec values = new ValueCodec(GameReplication.Catalog, [KnownEnums.NetRole])
            .WithObjects(new Dictionary<ulong, string> { [session.Raid.Imports.FrigateShip] = ClassPaths.Actor });
        return new PropertyCodec(values).Decode(new PropertyLayout(GameReplication.Catalog, classPath), content, swapActorRoles: false);
    }
}
