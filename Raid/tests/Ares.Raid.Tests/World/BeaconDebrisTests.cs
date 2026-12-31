using System.Numerics;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>The debris that comes down around the drop of an Emperor Beacon before it lands.</summary>
public sealed class BeaconDebrisTests
{
    private const double Height = 20000;

    // How high the roof in these tests is: near enough that a hit on it would hurt who is below, if nothing were in between.
    private const double Roof = 300;

    // More than the slowest piece that holds nothing takes to go, and than a search with everything around it.
    private const double Settled = 8;
    private const double Search = 4;

    [Fact]
    public void Pieces_hit_around_the_place_before_the_drop_lands()
    {
        BeaconDebrisFall fall = Definition().Drop.Debris;
        WorldBeacons beacons = new();
        FallingDebris debris = Debris(beacons, 1000);
        for (int index = 0; index < 20; index++)
        {
            beacons.Place(42, new PlacedBeacon(Definition(), default, 1), 100);
        }

        debris.Advance(100);
        Assert.Equal(20 * fall.Count, debris.Count);
        DebrisPiece[] pieces = [.. debris.There.Select(piece => debris[piece])];
        foreach (DebrisPiece piece in pieces)
        {
            Assert.InRange(piece.Beacon.LandsAt - piece.LandsAt, fall.LatestSeconds, fall.EarliestSeconds);
            Assert.InRange(Math.Sqrt((piece.Location.X * piece.Location.X) + (piece.Location.Y * piece.Location.Y)), fall.NearestDistance - 0.1, fall.FarthestDistance + 0.1);
            Assert.Equal(0, piece.Location.Z, 1);
            Assert.True(piece.StartsAt >= piece.Beacon.StandsAt);

            // Clients move it themselves, so its way has to end where it lies.
            Assert.Equal(piece.Location.Z, piece.Start.Z + (piece.Velocity.Z * (piece.LandsAt - piece.StartsAt)), 3);
        }

        // One in five holds something.
        Assert.InRange(pieces.Count(piece => piece.Debris.Container is not null), 60, 160);
    }

    [Fact]
    public void One_that_holds_nothing_is_soon_gone_and_the_others_once_they_are_empty()
    {
        WorldBeacons beacons = new();
        FallingDebris debris = Debris(beacons, 1000);
        RaidBeacon beacon = beacons.Place(42, new PlacedBeacon(Definition(), default, 1), 0);
        debris.Advance(0);
        int landed = 0;
        for (double world = 0; world < beacon.LandsAt + Settled; world += 0.1)
        {
            debris.Advance(world);
            while (debris.TryTakeLanding(out _))
            {
                landed++;
            }
        }

        Assert.Equal(debris.Count, landed);
        int[] left = [.. debris.There];
        Assert.NotEmpty(left);
        Assert.Equal(Enumerable.Range(0, debris.Count).Where(piece => debris[piece].Debris.Container is not null), left);

        double at = beacon.LandsAt + Settled;
        SharedContainer container = debris.Container(left[0]);
        Assert.True(container.TrySearch(42, at, 1));
        container.Store([null]);
        debris.Advance(at);
        debris.Advance(at + Settled);
        Assert.Contains(left[0], debris.There);

        debris.ReleaseAll(42);
        debris.Advance(at + Settled);
        debris.Advance(at + (2 * Settled));
        Assert.Equal(left[1..], debris.There);
        Assert.Null(debris.Get(left[0], at + (2 * Settled)));
    }

    [Fact]
    public void Old_pieces_make_room_for_new_ones_unless_someone_searches_them()
    {
        WorldBeacons beacons = new();
        int most = Definition().Drop.Debris.Count;
        FallingDebris debris = Debris(beacons, most);
        double settled = beacons.Place(42, new PlacedBeacon(Definition(), default, 1), 0).LandsAt + Settled;
        debris.Advance(0);
        debris.Advance(settled);
        debris.Advance(settled + Settled);
        int[] left = [.. debris.There];
        Assert.True(debris.Container(left[^1]).TrySearch(42, settled, 1));

        beacons.Place(42, new PlacedBeacon(Definition(), default, 1), settled + Settled);
        debris.Advance(settled + Settled);
        Assert.Equal(most, debris.There.Count);
        Assert.Equal(left[^1], debris.There[0]);
        Assert.Equal(most + most - 1, debris.Count);

        // While none of it lies there yet, there is no room for more.
        beacons.Place(42, new PlacedBeacon(Definition(), default, 1), settled + Settled);
        debris.Advance(settled + Settled);
        Assert.Equal(most, debris.There.Count);
    }

    [Fact]
    public void Fewer_pieces_still_come_down_on_every_side()
    {
        const int Room = 8;
        WorldBeacons beacons = new();
        FallingDebris debris = Debris(beacons, Definition().Drop.Debris.Count + Room);
        beacons.Place(42, new PlacedBeacon(Definition(), default, 1), 0);
        RaidBeacon second = beacons.Place(42, new PlacedBeacon(Definition(), default, 1), 0);
        debris.Advance(0);
        DebrisPiece[] pieces = [.. debris.There.Select(piece => debris[piece]).Where(piece => piece.Beacon == second)];
        Assert.Equal(Room, pieces.Length);
        Assert.Contains(pieces, piece => piece.Location.Y > 0);
        Assert.Contains(pieces, piece => piece.Location.Y < 0);
    }

    /// <summary>A piece that starts inside something would have no way to fall, which no client can be sent.</summary>
    [Theory]
    [InlineData(Height, Roof, true)]
    [InlineData(Height, Height + 10, false)]
    [InlineData(Height, Height, false)]
    [InlineData(Height, Height + 5000, false)]
    [InlineData(Height, 30210, false)]
    [InlineData(1000, 1500, false)]
    public void None_come_out_of_something_solid_or_from_under_a_roof_higher_up(double height, double roof, bool fall)
    {
        WorldBeacons beacons = new();
        FallingDebris debris = Debris(beacons, 1000, height, roof);
        beacons.Place(42, new PlacedBeacon(Definition(), default, 1), 0);
        debris.Advance(0);
        Assert.Equal(fall ? Definition().Drop.Debris.Count : 0, debris.Count);
        Assert.All(debris.There, piece => Assert.True(double.IsFinite(debris[piece].Velocity.Z) && debris[piece].Velocity.Z < 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void It_hurts_who_stands_in_the_open_and_nobody_under_a_roof(bool sheltered)
    {
        ScriptedRaiders raid = new(Player(sheltered));
        ScriptedPlayer player = raid.First;
        raid.Run(SpawnInEffect.Seconds + 1);
        RaidBeacon beacon = Place(raid);
        raid.Run(1);
        DebrisPiece[] pieces = [.. player.Raid.Debris.There.Select(piece => player.Raid.Debris[piece])];
        Assert.Equal(beacon.Beacon.Drop.Debris.Count, pieces.Length);
        Vector3D feet = player.Member.Spawn.Location;
        Assert.All(pieces, piece => Assert.Equal(feet.Z + (sheltered ? Roof : 0), piece.Location.Z, 0));

        // Under the piece that hits first, so that nothing else reaches them before.
        DebrisPiece first = pieces.MinBy(piece => piece.LandsAt)!;
        raid.StandAt(player, new Vector3D(first.Location.X + 100, first.Location.Y, feet.Z));
        raid.RunTo(first.LandsAt - 0.2);
        double before = player.Member.Vitals.Health;

        // Nothing reaches a raider who has vanished.
        player.Member.Vanished = false;
        raid.Run(0.4);
        Assert.Equal(sheltered, player.Member.Vitals.Health.Equals(before));
    }

    [Fact]
    public void One_raider_at_a_time_searches_a_large_piece_and_a_disconnect_frees_it()
    {
        ScriptedRaiders raid = Fallen(out ScriptedPlayer player, out int piece);
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        raid.StandAt(other, player.Raid.Debris[piece].SearchLocation);
        ulong interaction = DebrisBunches.Interaction(piece);
        raid.Press(player, interaction);
        raid.Run(Search);
        Assert.NotNull(player.Member.Inventory.OpenLoot);
        int stacks = player.Member.Inventory.LootItems.Count(item => item is not null);
        Assert.True(stacks > 0);
        raid.Press(other, interaction);
        raid.Run(Search);
        Assert.Null(other.Member.Inventory.OpenLoot);

        raid.Disconnect(player);
        raid.Run(0.5);
        raid.Press(other, interaction);
        raid.Run(Search);
        Assert.NotNull(other.Member.Inventory.OpenLoot);
        Assert.Equal(stacks, other.Member.Inventory.LootItems.Count(item => item is not null));
    }

    [Fact]
    public void Clients_lose_the_small_pieces_and_who_joins_later_gets_the_large_ones()
    {
        ScriptedRaiders raid = Fallen(out ScriptedPlayer player, out _);
        ChannelRange channels = player.Raid.Channels.BeaconDebris;
        int left = player.Raid.Debris.There.Count;
        Assert.Equal(player.Raid.Debris.Count, player.Sent.Count(bunch => channels.Contains(bunch.Channel) && bunch.Opened));
        Assert.Equal(player.Raid.Debris.Count - left, player.Sent.Count(bunch => channels.Contains(bunch.Channel) && bunch.CloseReason == Bunches.Destroyed));

        ScriptedPlayer late = raid.Join(43);
        raid.Run(1);
        Assert.Equal(left, late.Sent.Count(bunch => channels.Contains(bunch.Channel) && bunch.Opened));
        Assert.All((ScriptedPlayer[])[player, late], client => Assert.Equal($"pieces={player.Raid.Debris.Count} ready={left} opened=0 cancelled=0", client.Channels.BeaconDebris));
    }

    [Fact]
    public void Clients_show_the_impact_of_each_piece_where_it_lands()
    {
        ScriptedRaiders raid = new(Player(sheltered: false));
        RaidWorld world = raid.First.Raid;
        raid.Run(1);
        RaidBeacon beacon = Place(raid);
        raid.RunTo(beacon.LandsAt);
        ChannelRange channels = world.Channels.BeaconDebris;
        List<Vector3D> impacts = [];
        foreach (ChannelBunch bunch in raid.First.Sent.Where(bunch => channels.Contains(bunch.Channel) && bunch is { Opened: false, PackageExports: false, CloseReason: null }))
        {
            // One that says where a piece lies starts with that, before what is said of its components.
            BitReader start = new(bunch.Payload, bunch.PayloadBits);
            start.ReadBit();
            if (!start.ReadBit())
            {
                continue;
            }

            BitReader reader = new(bunch.Payload, bunch.PayloadBits);
            ActorContentBlock.Read(reader);
            (string function, Dictionary<string, object?> parameters) =
                world.State.Replication.Calls().ReadCall(ClassPaths.TransmitterDebris, ActorContentBlock.Read(reader), RpcDirection.Multicast);
            Assert.Equal(FunctionNames.MulticastSpawnImpactEffect, function);
            impacts.Add(Assert.IsType<Vector3D>(parameters[PropertyNames.Location]));
        }

        Assert.True(world.Debris.Count > 0);
        Assert.Equal(Enumerable.Range(0, world.Debris.Count).Select(piece => world.Debris[piece].Location).OrderBy(at => at.X), impacts.OrderBy(at => at.X));
    }

    [Fact]
    public void Nothing_falls_without_a_beacon()
    {
        ScriptedRaiders raid = new(Player(sheltered: false));
        raid.Run(5);
        ChannelRange channels = raid.First.Raid.Channels.BeaconDebris;
        Assert.DoesNotContain(raid.First.Sent, bunch => channels.Contains(bunch.Channel));
        Assert.Equal("", raid.First.Channels.BeaconDebris);
    }

    private static EmperorBeaconDefinition Definition()
    {
        Assert.SkipWhen(TestGameData.Data.Items.EmperorBeacons.IsEmpty, "The game data has no Emperor Beacons.");
        return TestGameData.Data.Items.EmperorBeacons[0];
    }

    // Debris over level ground at height 0, with an item in every piece that can hold some.
    private static FallingDebris Debris(WorldBeacons beacons, int most, double height = Height, double? roof = null) =>
        new(beacons, new CollisionWorld(new CollisionTrees(Ground(default, roof)), []), most, height, 1, (_, _, _) => [new ContainerItem(1, Guid.NewGuid(), 1, 1)]);

    // A player whom ARCs leave alone, on level ground, with a roof over all of it or not.
    private static ScriptedPlayer Player(bool sheltered)
    {
        Definition();
        Vector3D feet = new ScriptedPlayer().Member.Spawn.Location;
        return new ScriptedPlayer(loadout: InventoryTests.StandardLoadout(), collision: Ground(feet, sheltered ? Roof : null)) { Member = { Vanished = true } };
    }

    // Level ground at a place, and the top of a solid roof, 20 centimetres thick, so far above it.
    private static MapCollision Ground(Vector3D at, double? roof)
    {
        const float Thickness = 10;
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        int body = builder.AddBody(SyntheticMaps.Body("ground", boxes: [SyntheticMaps.Box(new Vector3(8000, 8000, Thickness))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex });
        PlacementFlags blocks = PlacementFlags.BlocksPawn | PlacementFlags.BlocksClimbable | CollisionChannelMask.Of(CollisionChannel.Visibility)
            | CollisionChannelMask.Of(GameCollisionChannels.AiTraceProjectile) | CollisionChannelMask.Of(GameCollisionChannels.AudioOcclusion)
            | CollisionChannelMask.Of(GameCollisionChannels.DamageOcclusion);
        builder.AddPlacement(body, cell, SyntheticMaps.At(at.X, at.Y, at.Z - Thickness), blocks);
        if (roof is { } above)
        {
            builder.AddPlacement(body, cell, SyntheticMaps.At(at.X, at.Y, at.Z + above - Thickness), blocks);
        }

        return builder.Build();
    }

    private static RaidBeacon Place(ScriptedRaiders raid) => raid.First.Raid.Beacons.Place(raid.First.Member.Id,
        new PlacedBeacon(Definition(), new DeployPlacement(raid.First.Member.Spawn.Location, default), 1), raid.World);

    // A raid whose first player stands at the first large piece that lies there, after all the small ones are gone.
    private static ScriptedRaiders Fallen(out ScriptedPlayer player, out int piece)
    {
        ScriptedRaiders raid = new(Player(sheltered: false));
        player = raid.First;
        raid.Run(1);
        raid.RunTo(Place(raid).LandsAt + Settled);
        piece = player.Raid.Debris.There[0];
        raid.StandAt(player, player.Raid.Debris[piece].SearchLocation);
        return raid;
    }
}
