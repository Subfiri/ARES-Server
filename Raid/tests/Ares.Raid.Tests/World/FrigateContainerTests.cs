using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Players at the loot containers aboard the Frigate, through their connections.</summary>
public sealed class FrigateContainerTests
{
    private const string Condition = "Frigate";
    private const string OwnSuffix = "_LevelInstance_0123456789abcdef_1";
    private const string Untouched = "ready=2 breached=0 opened=0 cancelled=0";
    private const string None = "ready=0 breached=0 opened=0 cancelled=0";
    private const double HoldSeconds = 2;

    [Fact]
    public void Nothing_aboard_can_be_searched_before_the_ship_is_down()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        HuskStates containers = player.Raid.FrigateContainers!;
        ulong search = At(raid, player);
        raid.Press(player, search);
        raid.RunTo(player.Raid.Frigate!.LandsAt!.Value - 0.5);
        Assert.Equal(None, player.Channels.FrigateContainers);
        Assert.Null(containers.Get(0).Containers[0].Shared.Player);

        raid.Run(1.5);
        Assert.Equal(Untouched, player.Channels.FrigateContainers);
        raid.Press(player, search);
        raid.Run(0.5);
        Assert.Equal(player.Member.Id, containers.Get(0).Containers[0].Shared.Player);
    }

    /// <summary>They turn with the ship, and a client that has the ship with its map finds them in its own copy of the level.</summary>
    /// <param name="map">A map that places the ship, or one whose clients load it.</param>
    [Theory]
    [InlineData(GameNames.Maps.Dam)]
    [InlineData(GameNames.Maps.RivenTides)]
    public void They_are_aboard_the_ship_the_client_has(string map)
    {
        ScriptedRaiders raid = Landed(map);
        ScriptedPlayer player = raid.First;
        RoundFrigate frigate = player.Raid.Frigate!;
        At(raid, player);
        Assert.Equal(Untouched, player.Channels.FrigateContainers);
        HuskPlace place = player.Raid.FrigateContainers!.Design(1).Searches[0];
        Assert.Equal((frigate.InWorld(Design().Placed[1].Searches[0].Location), 90 + frigate.Pose.Yaw), (place.Location, place.Yaw));

        string level = frigate.Placed ? frigate.LevelFile + OwnSuffix : frigate.LevelPackage;
        string[] named =
        [
            .. player.Sent.Where(bunch => bunch.PackageExports)
                .Select(bunch => ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Exports.Records.Values.OfType<StaticObjectExport>().Select(record => record.Path).ToHashSet(StringComparer.Ordinal))
                .Where(names => names.Contains(level)).SelectMany(names => names),
        ];
        Assert.Contains("Container_0", named);
        Assert.Contains("Container_1", named);
    }

    [Fact]
    public void Whoever_opens_one_first_opens_its_lid_for_all()
    {
        ScriptedRaiders raid = Landed();
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        ulong search = At(raid, player);
        At(raid, other);
        raid.Press(player, search);
        raid.Run(1);

        // One raider at a time.
        raid.Press(other, search);
        raid.Run(1 + HoldSeconds);
        Assert.NotNull(player.Member.Inventory.OpenLoot);
        Assert.Contains(player.Member.Inventory.LootItems, item => item is not null);
        Assert.Null(other.Member.Inventory.OpenLoot);
        double opened = player.Raid.FrigateContainers!.Get(0).Containers[0].Shared.OpenedAt!.Value;
        Assert.All((ScriptedPlayer[])[player, other], seen => Assert.Equal(opened, OpenTime(seen, 0)));
        Assert.Null(OpenTime(other, 1));

        // From then on it opens at once.
        raid.CloseMenu(player);
        raid.Run(0.5);
        raid.Press(other, search);
        raid.Run(1);
        Assert.NotNull(other.Member.Inventory.OpenLoot);
        Assert.Equal(opened, OpenTime(other, 0));
        Assert.Equal(("ready=2 breached=0 opened=1 cancelled=0", Untouched), (player.Channels.FrigateContainers, other.Channels.FrigateContainers));
    }

    [Fact]
    public void Who_comes_later_finds_them_as_they_are()
    {
        ScriptedRaiders raid = Landed();
        ScriptedPlayer first = raid.First;
        raid.Press(first, At(raid, first));
        raid.Run(1 + HoldSeconds + 0.5);
        raid.CloseMenu(first);
        raid.Run(0.5);

        ScriptedPlayer late = raid.Join(43);
        late.Member.Vanished = true;
        Assert.Equal(None, late.Channels.FrigateContainers);
        At(raid, late);
        Assert.Equal(Untouched, late.Channels.FrigateContainers);
        RaidWorld world = first.Raid;
        for (int container = 0; container < world.FrigateContainers!.Count; container++)
        {
            int channel = world.Channels.FrigateContainers.Channel(container);
            ChannelBunch open = Assert.Single(late.Sent, bunch => bunch.Channel == channel && bunch.Opened);
            Assert.Equal(world.FrigateContainerCatalog!.OpenBunch(container, channel, open.Sequence!.Value, new HuskView(world.FrigateContainers.Get(container))).Payload, open.Payload);
        }

        Dictionary<string, object?> search = ShownComponents.Members(Sent(late, 0), Use(late, 0), HarvesterClasses.SearchClass);
        Assert.Equal(true, search[PropertyNames.HasBeenOpened]);
    }

    [Fact]
    public void Who_loses_their_connection_leaves_it_to_the_others()
    {
        ScriptedRaiders raid = Landed();
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        raid.Press(player, At(raid, player));
        raid.Run(1);
        HuskStates containers = player.Raid.FrigateContainers!;
        Assert.Equal(player.Member.Id, containers.Get(0).Containers[0].Shared.Player);
        raid.Disconnect(player);
        raid.Run(0.5);
        Assert.Null(containers.Get(0).Containers[0].Shared.Player);
        Assert.Null(containers.Get(0).Containers[0].Shared.OpenedAt);
    }

    [Fact]
    public void A_raid_without_the_ship_or_with_older_game_data_has_none()
    {
        RoundConfiguration round = TestGameData.Data.MapConditions[Condition];
        RoundConfiguration older = round with { Frigate = round.Frigate! with { Containers = null } };
        ScriptedPlayer regular = new();
        ScriptedPlayer without = new(condition: older);
        Assert.All((ScriptedPlayer[])[regular, without], player => Assert.Equal((null, null, 0, ""),
            (player.Raid.FrigateContainers, player.Raid.FrigateContainerCatalog, player.Raid.Channels.FrigateContainers.Count, player.Channels.FrigateContainers)));
        Assert.Equal((false, true, false), (TestGameData.Raid.LacksFrigateContainers(null), TestGameData.Raid.LacksFrigateContainers(older), TestGameData.Raid.LacksFrigateContainers(Round())));
    }

    /// <summary>All of the game's own, for a client that gets them at once.</summary>
    [Fact]
    public void Every_container_of_the_game_has_something_in_it()
    {
        RoundConfiguration round = TestGameData.Data.MapConditions[Condition];
        if (round.Frigate!.Containers is not { } real)
        {
            Assert.Skip("The game data was extracted before it had the containers aboard the Frigate");
            return;
        }

        ScriptedRaiders raid = Landed(round: round);
        ScriptedPlayer player = raid.First;
        ReportShip(player);
        raid.Run(5);
        Assert.Equal($"ready={real.Placed.Length} breached=0 opened=0 cancelled=0", player.Channels.FrigateContainers);
        Assert.All(Enumerable.Range(0, real.Placed.Length), container => Assert.Contains(player.Raid.FrigateContainers!.Items(container, 0), item => item is not null));
    }

    private static Husks Design()
    {
        string animation = SyntheticHarvester.Animation("DA_InteractionAnimation_PryFromAbove");
        return new Husks([Model("Dynamic", 0), Model("Small", 1)], [Place(0, 0), Place(1, 1000)]);

        HuskModel Model(string name, int type) => new(name, null,
        [
            new HuskContainer(new BeaconContainer("LootInteractionComponent", "ItemContainerComponent", default, 0.5, null, HoldSeconds, false, true, null, animation,
                FrigateContainerClasses.LootTypes[type], 8, []), HoldsEverySearch: false),
        ]);

        static Husk Place(int index, double x) => new("Ship", null, $"Container_{index}", index, null, [new HuskPlace(new Vector3D(x, 500, 200), 90)]);
    }

    private static RoundConfiguration Round()
    {
        RoundConfiguration round = TestGameData.Data.MapConditions[Condition];
        return round with { Frigate = round.Frigate! with { Containers = Design() } };
    }

    // A player who has not possessed their character yet, and whom ARCs leave alone.
    private static ScriptedPlayer Player(string map = GameNames.Maps.Dam, RoundConfiguration? round = null) =>
        new(loadout: InventoryTests.StandardLoadout(), gameData: RealMaps.Game(map), condition: round ?? Round()) { Member = { Vanished = true } };

    private static ScriptedRaiders Landed(string map = GameNames.Maps.Dam, RoundConfiguration? round = null)
    {
        ScriptedRaiders raid = new(Player(map, round));
        raid.RunTo(raid.First.Raid.Frigate!.LandsAt!.Value + 0.5);
        return raid;
    }

    // Puts a player at the first container, with the ship's level; the interaction there.
    private static ulong At(ScriptedRaiders raid, ScriptedPlayer player)
    {
        raid.StandAt(player, player.Raid.FrigateContainers!.Design(0).Searches[0].Location);
        ReportShip(player);
        raid.Run(1);
        return Use(player, 0);
    }

    // The client has the ship's level: as the raid had it loaded, or under a name of its own when the map places it.
    private static void ReportShip(ScriptedPlayer player)
    {
        RoundFrigate frigate = player.Raid.Frigate!;
        string name = frigate.Placed ? frigate.LevelFile + OwnSuffix : frigate.LevelPackage;
        player.Call(FunctionNames.ServerUpdateMultipleLevelsVisibility, new Dictionary<string, object?>
        {
            [PropertyNames.LevelVisibilities] = new object?[] { new LevelVisibility(name, frigate.LevelFile, true, false, new VisibilityTransaction(1, false)) },
        });
    }

    private static ulong Use(ScriptedPlayer player, int container) => player.Raid.FrigateContainerCatalog!.Interaction(new HuskTarget(container, 0));

    private static IEnumerable<ChannelBunch> Sent(ScriptedPlayer player, int container)
    {
        int channel = player.Raid.Channels.FrigateContainers.Channel(container);
        return player.Sent.Where(bunch => bunch.Channel == channel);
    }

    // When a client that had a container closed heard that its lid opened; null while it did not.
    private static object? OpenTime(ScriptedPlayer player, int container) =>
        ShownComponents.Members(Sent(player, container), 0, ClassPaths.LootContainerSingle).GetValueOrDefault(PropertyNames.CurrentOpenTime);
}
