using System.Numerics;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>The drop an Emperor Beacon calls: its landing, and how raiders breach and search it.</summary>
public sealed class BeaconDropTests
{
    // Longer than a breach with everything around it, and than the reveal of what is inside.
    private const double Breach = 8;
    private const double Reveal = 30;

    [Fact]
    public void It_comes_down_lands_and_opens_after_a_while()
    {
        EmperorBeaconDefinition definition = Definition();
        WorldBeacons beacons = new();
        BeaconDrops drops = new(beacons, 1, (_, _) => [Item(), null]);
        RaidBeacon beacon = beacons.Place(42, new PlacedBeacon(definition, default, 1), 100);
        drops.Advance(100);
        Assert.Null(drops.Get(0, beacon.DropsAt - 0.1));
        Assert.Equal(BeaconDropState.Falling, drops.Get(0, beacon.DropsAt)?.State);

        drops.Advance(beacon.LandsAt - 0.1);
        Assert.False(drops.TryTakeLanding(out _));
        drops.Advance(beacon.LandsAt);
        drops.Advance(beacon.LandsAt + 0.1);
        Assert.True(drops.TryTakeLanding(out RaidBeacon? landed));
        Assert.Same(beacon, landed);
        Assert.False(drops.TryTakeLanding(out _));

        double opens = beacon.LandsAt + definition.Drop.LockedSeconds;
        Assert.Equal((BeaconDropState.Landed, false), drops.Get(0, opens - 0.1) is { } locked ? (locked.State, locked.Usable) : default);
        Assert.False(drops.TrySearch(0, 42, opens, 1, opens - 0.1));
        Assert.True(drops.TrySearch(0, 42, opens, 1, opens));
        Assert.False(drops.TrySearch(0, 43, opens, 1, opens));
    }

    [Fact]
    public void A_breach_goes_on_where_the_last_one_stopped_and_an_empty_drop_stays_shut_off()
    {
        EmperorBeaconDefinition definition = Definition();
        WorldBeacons beacons = new();
        BeaconDrops drops = new(beacons, 1, (_, _) => [Item(), null]);
        double at = beacons.Place(42, new PlacedBeacon(definition, default, 1), 0).LandsAt + definition.Drop.LockedSeconds;
        drops.Advance(at);
        Assert.True(drops.TrySearch(0, 42, at + 1, 1, at));
        drops.ReleaseAll(42, at + 3);
        Assert.Equal(2, drops.Get(0, at + 3)!.Value.KeptSeconds, 6);

        // Whoever lets go before their hold starts has done nothing.
        Assert.True(drops.TrySearch(0, 43, at + 5, 1, at + 4));
        drops.Release(0, 43, at + 4.5);
        Assert.Equal(2, drops.Get(0, at + 5)!.Value.KeptSeconds, 6);

        Assert.True(drops.TrySearch(0, 43, at + 6, 1, at + 6));
        drops.LookInside(0, at + 9);
        drops.Store(0, 43, [null, null]);
        drops.Release(0, 43, at + 10);
        Assert.Equal((BeaconDropState.Looted, false, 2.0), drops.Get(0, at + 10) is { } empty ? (empty.State, empty.Usable, Math.Round(empty.KeptSeconds, 6)) : default);
        Assert.False(drops.TrySearch(0, 42, at + 11, 1, at + 11));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_world_times_are_rejected_or_ignored(double badValue)
    {
        EmperorBeaconDefinition definition = Definition();
        WorldBeacons beacons = new();
        BeaconDrops drops = new(beacons, 1, (_, _) => [Item(), null]);
        double at = beacons.Place(42, new PlacedBeacon(definition, default, 1), 0).LandsAt + definition.Drop.LockedSeconds;

        Assert.Throws<ArgumentOutOfRangeException>(() => drops.Advance(badValue));
        Assert.Equal(0, drops.Count);

        drops.Advance(at);
        Assert.Equal(1, drops.Count);
        Assert.Null(drops.Get(0, badValue));
        Assert.False(drops.TrySearch(0, 42, badValue, 1, at));
        Assert.False(drops.TrySearch(0, 42, at, badValue, at));
        Assert.False(drops.TrySearch(0, 42, at, 1, badValue));
        Assert.False(drops.Searches(0, 42));

        Assert.True(drops.TrySearch(0, 42, at, 1, at));
        drops.LookInside(0, badValue);
        Assert.Null(drops.Get(0, at)!.Value.Container.OpenedAt);
        Assert.Throws<ArgumentOutOfRangeException>(() => drops.Release(0, 42, badValue));
        drops.ReleaseAll(42, badValue);
        Assert.True(drops.Searches(0, 42));
    }

    [Fact]
    public void One_raider_at_a_time_searches_it_and_what_they_leave_stays()
    {
        ScriptedRaiders raid = Landed(out RaidBeacon beacon, out ScriptedPlayer player);
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        raid.StandAt(other, beacon.SearchLocation);
        ulong interaction = BeaconDropBunches.Interaction(0);
        raid.Press(player, interaction);
        raid.Run(Breach);
        RaidInventory inventory = player.Member.Inventory;
        Assert.NotNull(inventory.OpenLoot);
        int stacks = inventory.LootItems.Count(item => item is not null);
        Assert.InRange(stacks, 4, 6);
        Assert.Equal(beacon.Beacon.Drop.Container.SlotCount, inventory.LootItems.Count);

        raid.Press(other, interaction);
        raid.Run(1);
        Assert.Null(other.Member.Inventory.OpenLoot);

        raid.CloseMenu(player);
        raid.Run(0.5);
        raid.Press(other, interaction);
        raid.Run(2);
        Assert.Equal(stacks, other.Member.Inventory.LootItems.Count(item => item is not null));
        Assert.Equal("beacons=0 drops=1 breached=1 cancelled=0", player.Channels.BeaconDrops);
        Assert.Equal("beacons=0 drops=1 breached=0 cancelled=0", other.Channels.BeaconDrops);
    }

    [Fact]
    public void Nothing_can_be_put_into_it()
    {
        ScriptedRaiders raid = Landed(out _, out ScriptedPlayer player);
        raid.Press(player, BeaconDropBunches.Interaction(0));
        raid.Run(Breach + Reveal);
        RaidInventory inventory = player.Member.Inventory;
        int free = inventory.Containers[inventory.Backpack].Items.Index().First(slot => slot.Item is null).Index;
        int held = inventory.LootItems.Index().First(slot => slot.Item is not null).Index;
        Assert.True(inventory.Apply(RaidEndTests.Move(inventory.OpenLoot!.Value, (ushort)held, inventory.Backpack, (ushort)free), out string? rejection), rejection);
        Assert.False(inventory.Apply(RaidEndTests.Move(inventory.Backpack, (ushort)free, inventory.OpenLoot!.Value, (ushort)held), out _));
    }

    [Theory]
    [InlineData(1.5)]
    [InlineData(Breach)]
    public void Whoever_disconnects_at_it_leaves_it_to_the_others(double seconds)
    {
        ScriptedRaiders raid = Landed(out RaidBeacon beacon, out ScriptedPlayer player);
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        raid.StandAt(other, beacon.SearchLocation);
        raid.Press(player, BeaconDropBunches.Interaction(0));
        raid.Run(seconds);
        Assert.True(player.Raid.BeaconDrops.Searches(0, player.Member.Id));
        raid.Disconnect(player);
        raid.Run(0.5);
        raid.Press(other, BeaconDropBunches.Interaction(0));
        raid.Run(Breach);
        Assert.NotNull(other.Member.Inventory.OpenLoot);
    }

    [Fact]
    public void Every_client_gets_it_on_its_way_and_who_joins_later_where_it_landed()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer first = raid.First;
        raid.Run(1);
        RaidBeacon beacon = Place(raid, 100000);
        raid.RunTo(beacon.DropsAt + 2);
        ChannelLayout channels = first.Raid.Channels;
        Assert.Single(first.Sent, bunch => bunch.Channel == channels.BeaconDrops.First && bunch.Opened);
        Assert.Single(first.Sent, bunch => bunch.Channel == channels.BeaconDescents.First && bunch.Opened);

        raid.RunTo(beacon.LandsAt + 15);
        Assert.Single(first.Sent, bunch => bunch.Channel == channels.BeaconDescents.First && bunch.CloseReason == Bunches.Destroyed);
        ScriptedPlayer late = raid.Join(43);
        raid.Run(1);
        Assert.Single(late.Sent, bunch => bunch.Channel == channels.BeaconDrops.First && bunch.Opened);
        Assert.DoesNotContain(late.Sent, bunch => channels.BeaconDescents.Contains(bunch.Channel));
        Assert.All((ScriptedPlayer[])[first, late], player => Assert.DoesNotContain(player.Sent, bunch => bunch.Channel == channels.BeaconDrops.First && bunch.CloseReason is not null));
        Assert.Equal((first.Channels.BeaconDrops, first.Channels.BeaconDrops), ("beacons=0 drops=1 breached=0 cancelled=0", late.Channels.BeaconDrops));
    }

    [Fact]
    public void A_landing_hurts_and_pushes_who_is_below_and_calls_ARCs()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        raid.Run(SpawnInEffect.Seconds + 1);

        // Near enough for the push, and far enough to survive.
        RaidBeacon beacon = Place(raid, 250);
        Vector3D place = beacon.Place.Location;
        WorldArc near = player.Raid.Arcs.Spawn(Arcs.Wasp, place with { X = place.X + 5000, Z = place.Z + 3000 }, default)!;
        raid.RunTo(beacon.LandsAt - 0.2);
        double before = player.Member.Vitals.Health;
        Assert.DoesNotContain(player.Raid.Arcs.AlertnessEvents, entry => entry.Change.Cause.Sense == ArcSense.Called);

        // Nothing reaches a raider who has vanished.
        player.Member.Vanished = false;
        raid.Run(0.3);
        Assert.Equal(place, player.Raid.Arcs.Perception(near).Stimulus);
        Assert.True(player.Member.Vitals.Health < before);
        bool pushed = false;
        for (int step = 0; step < 8; step++)
        {
            pushed |= player.Channels.SimulatedCharacter?.Knockback is not null;
            raid.Run(0.1);
        }

        Assert.True(pushed);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(20)]
    [InlineData(-20)]
    public void A_landing_reaches_who_is_below_on_ground_that_blocks_blasts(double slope)
    {
        const double Away = 230;
        Definition();
        Vector3D feet = new ScriptedPlayer().Member.Spawn.Location;
        Vector3D below = feet with { Z = feet.Z - 1 };
        ScriptedRaiders raid = new(Player(Ground(below, slope)));
        ScriptedPlayer player = raid.First;
        raid.Run(SpawnInEffect.Seconds + 1);

        // Where the ground is, or rather a hair below: traces are not more exact than that. Nothing gets out from there.
        Vector3D place = new(below.X + Away, below.Y, below.Z - (Away * Math.Tan(slope * Math.PI / 180)) - 0.01);
        Assert.NotNull(player.Raid.Collision!.Raycast(place, new Vector3(0, 0, 1), 100, GameCollisionChannels.DamageOcclusion, CollisionComplexity.Complex));
        RaidBeacon beacon = player.Raid.Beacons.Place(player.Member.Id, new PlacedBeacon(Definition(), new DeployPlacement(place, default), 1), raid.World);
        raid.RunTo(beacon.LandsAt - 0.2);
        double before = player.Member.Vitals.Health;
        player.Member.Vanished = false;
        bool pushed = false;
        for (int step = 0; step < 8; step++)
        {
            raid.Run(0.1);
            pushed |= player.Channels.SimulatedCharacter?.Knockback is not null;
        }

        Assert.True(player.Member.Vitals.Health < before);
        Assert.True(pushed);
    }

    [Fact]
    public void As_many_drops_as_a_raid_takes_come_down_on_a_client_at_once()
    {
        ScriptedRaiders raid = new(Player());
        ChannelLayout channels = raid.First.Raid.Channels;
        raid.Run(1);
        double lands = 0;
        for (int beacon = 0; beacon < channels.BeaconDrops.Count; beacon++)
        {
            lands = Place(raid, 100000 + (10000 * beacon)).LandsAt;
        }

        raid.RunTo(lands + 1);
        Assert.Equal(channels.BeaconDrops.Count, Opened(channels.BeaconDrops));
        Assert.Equal(channels.BeaconDrops.Count, Opened(channels.BeaconDescents));
        return;

        int Opened(ChannelRange range) => raid.First.Sent.Where(bunch => range.Contains(bunch.Channel) && bunch.Opened).Select(bunch => bunch.Channel).Distinct().Count();
    }

    [Fact]
    public void A_raid_takes_no_more_beacons_than_clients_can_be_shown()
    {
        ScriptedPlayer player = BeaconPanelTests.Player(collision: Ground(default, 0));
        EmperorBeaconDefinition definition = player.Raid.GameData.Data.Items.EmperorBeacons[0];
        CameraView view = new(new Vector3D(0, 0, 160), new Rotator(-45, 0, 0));
        int most = player.Raid.Channels.BeaconDrops.Count;
        for (int beacon = 0; beacon < most; beacon++)
        {
            Assert.NotNull(player.Raid.PlacingFor(view, 0)!.Begin(definition, 20));
            player.Raid.Beacons.Place(player.Member.Id, new PlacedBeacon(definition, new DeployPlacement(new Vector3D(100000 + (10000 * beacon), 0, 0), default), 1), 0);
        }

        Assert.Null(player.Raid.PlacingFor(view, 0)!.Begin(definition, 20));
    }

    [Fact]
    public void A_beacon_cannot_be_set_down_in_a_raid_that_opens_no_panels()
    {
        EmperorBeaconDefinition definition = Definition();
        MinePlacing placing = new(DeployPlacementTests.World(DeployPlacementTests.Ground()), new CameraView(new Vector3D(0, 0, 160), new Rotator(-45, 0, 0)), () => [], 0);
        Assert.Null(placing.Begin(definition, 20));
    }

    private static EmperorBeaconDefinition Definition()
    {
        Assert.SkipWhen(TestGameData.Data.Items.EmperorBeacons.IsEmpty, "The game data has no Emperor Beacons.");
        return TestGameData.Data.Items.EmperorBeacons[0];
    }

    private static ContainerItem Item() => new(1, Guid.NewGuid(), 1, 1);

    // A player whom ARCs leave alone.
    private static ScriptedPlayer Player(MapCollision? collision = null)
    {
        Definition();
        return new ScriptedPlayer(loadout: InventoryTests.StandardLoadout(), collision: collision) { Member = { Vanished = true } };
    }

    // Level ground for characters at a place, and through that place ground for everything else, which falls by a slope (degrees) along X.
    private static MapCollision Ground(Vector3D at, double slope)
    {
        const float Thickness = 10;
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        int body = builder.AddBody(SyntheticMaps.Body("ground", boxes: [SyntheticMaps.Box(new Vector3(3000, 3000, Thickness))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex });
        builder.AddPlacement(body, cell, SyntheticMaps.At(at.X, at.Y, at.Z - Thickness), PlacementFlags.BlocksPawn | PlacementFlags.BlocksClimbable);
        (double sin, double cos) = Math.SinCos(slope * Math.PI / 180);
        builder.AddPlacement(body, cell, SyntheticMaps.At(at.X - (Thickness * sin), at.Y, at.Z - (Thickness * cos), SyntheticMaps.Rotation(slope, 0, 1, 0)),
            CollisionChannelMask.Of(CollisionChannel.Visibility) | CollisionChannelMask.Of(GameCollisionChannels.AiTraceProjectile)
            | CollisionChannelMask.Of(GameCollisionChannels.AudioOcclusion) | CollisionChannelMask.Of(GameCollisionChannels.DamageOcclusion));
        return builder.Build();
    }

    // Sets a beacon down some way from where the first player spawns.
    private static RaidBeacon Place(ScriptedRaiders raid, double away)
    {
        Vector3D spawn = raid.First.Member.Spawn.Location;
        return raid.First.Raid.Beacons.Place(raid.First.Member.Id, new PlacedBeacon(Definition(), new DeployPlacement(spawn with { X = spawn.X + away }, default), 1), raid.World);
    }

    // A raid whose first player stands at a drop that can be opened.
    private static ScriptedRaiders Landed(out RaidBeacon beacon, out ScriptedPlayer player)
    {
        ScriptedRaiders raid = new(Player());
        player = raid.First;
        raid.Run(1);
        beacon = Place(raid, 3000);
        raid.RunTo(beacon.LandsAt + beacon.Beacon.Drop.LockedSeconds + 0.5);
        raid.StandAt(player, beacon.SearchLocation);
        return raid;
    }
}
