using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Players;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Players at the supply depots, on a map that has them and through their connections.</summary>
public sealed class SupplyDepotTests
{
    private static readonly Lazy<RaidGameData?> s_raid = new(() => RealGameData.Data.Maps.FirstOrDefault(candidate => candidate.SupplyDepots is not null) is { } map
        ? new RaidGameData(RealGameData.Data, map, ShippedContent.Value)
        : null, LazyThreadSafetyMode.ExecutionAndPublication);

    [Fact]
    public void Every_map_with_depots_has_crates_for_them()
    {
        RealGameData.Require();
        Assert.SkipWhen(s_raid.Value is null, "the game data is older than the supply depots");
        Assert.All(RealGameData.Data.Maps.Where(map => map.SupplyDepots is not null), map =>
        {
            Assert.All(map.SupplyDepots!.Placed, depot => Assert.Contains(RealGameData.Data.Carryables, carryable => depot.Hatch.Accepts.Any(carryable.Has)));
            Assert.Contains(ShippedContent.Value.LootContents(RealGameData.Data).TypePools, pool => pool.Tags.Contains(map.SupplyDepots.Container.LootType));
            Assert.Contains(map.SupplyDepots.Deliveries, ShippedContent.Value.Experience.Interactions.Keys.Contains);
        });
    }

    [Fact]
    public void Without_a_crate_the_hatch_takes_nothing_and_there_is_nothing_to_search()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        raid.Press(player, At(raid, player, SupplyDepotUse.Deliver));
        raid.Run(3);
        raid.Press(player, At(raid, player, SupplyDepotUse.Search));
        raid.Run(3);
        Assert.Contains("deliveries=0 delivered=0 opened=0 emptyHands=1", player.Channels.SupplyDepots, StringComparison.Ordinal);
        Assert.Null(player.Member.Inventory.OpenLoot);
    }

    [Fact]
    public void A_crate_turns_into_loot_that_anyone_can_take_and_experience_for_who_brought_it()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        RaidWorld world = player.Raid;
        SupplyDepots design = world.SupplyDepots!.Design;
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        int crate = GiveCrate(player);
        long before = player.Member.Experience.Report.Total;
        long others = other.Member.Experience.Report.Total;
        raid.Press(player, At(raid, player, SupplyDepotUse.Deliver));
        raid.Run(design.Placed[0].Hatch.Interaction.EndsAt(0) + PlayerChannels.BreachEndingSeconds + 0.5);
        Assert.Equal((null, true), (world.Carryables.Hands(player.Member.Id).Object, world.Carryables.All[crate].Destroyed));
        Assert.Contains("deliveries=1 delivered=1", player.Channels.SupplyDepots, StringComparison.Ordinal);
        Assert.True(player.Member.Experience.Report.Total > before);
        Assert.Equal(others, other.Member.Experience.Report.Total);

        raid.Run(design.HatchSeconds);
        ulong search = At(raid, other, SupplyDepotUse.Search);
        Assert.Equal((true, true, false), (world.SupplyDepots.Get(0).Usable, world.SupplyDepots.Get(0).Stocked, world.SupplyDepots.Get(0).DoorOpen));
        raid.Press(other, search);
        raid.Run(design.Container.AlignmentSeconds + design.Container.HoldSeconds + 1.5);
        Assert.NotNull(other.Member.Inventory.OpenLoot);
        Assert.Contains(other.Member.Inventory.LootItems, item => item is not null);
        Assert.Equal((false, true), (world.SupplyDepots.Get(0).Stocked, world.SupplyDepots.Get(0).DoorOpen));

        // The hatch is open for the next crate.
        raid.Run((2 * design.HatchSeconds) + design.ReopenSeconds);
        Assert.Equal((SupplyHatchState.Start, CurrentInteractionState.Idle), (world.SupplyDepots.Get(0).Hatch, world.SupplyDepots.Get(0).Delivery));
    }

    [Theory]
    [InlineData(ScriptedRaiders.ClientReach)]
    [InlineData(ScriptedRaiders.ServerReach)]
    public void A_button_held_while_walking_up_to_the_hatch_delivers_the_crate(double upTo)
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        GiveCrate(player);
        ulong hatch = At(raid, player, SupplyDepotUse.Deliver);
        raid.HoldWhileWalkingUp(player, hatch, player.Raid.SupplyDepots!.Design.Placed[0].Hatch.Location, upTo);
        raid.Run(3);
        Assert.Equal(1, player.Raid.SupplyDepots.Deliveries);
    }

    [Theory]
    [InlineData("downed")]
    [InlineData("disconnected")]
    public void Whoever_is_torn_away_from_the_hatch_delivers_nothing(string what)
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        int crate = GiveCrate(other);
        ulong hatch = At(raid, other, SupplyDepotUse.Deliver);
        raid.Press(other, hatch);
        Assert.True(player.Raid.SupplyDepots!.Delivers(0, 43));
        if (what == "disconnected")
        {
            raid.Disconnect(other);
        }
        else
        {
            other.Suffer(what);
        }

        raid.Run(3);
        Assert.Equal((0, CurrentInteractionState.Idle), (player.Raid.SupplyDepots.Deliveries, player.Raid.SupplyDepots.Get(0).Delivery));
        Assert.False(player.Raid.Carryables.All[crate].Destroyed);
    }

    [Fact]
    public void Who_comes_later_gets_the_depots_as_they_are()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer first = raid.First;
        RaidWorld world = first.Raid;
        SupplyDepots design = world.SupplyDepots!.Design;
        GiveCrate(first);
        raid.Press(first, At(raid, first, SupplyDepotUse.Deliver));
        raid.Run(design.Placed[0].Hatch.Interaction.EndsAt(0) + (2 * design.HatchSeconds) + design.ReopenSeconds + 1);

        ScriptedPlayer late = raid.Join(43);
        late.Member.Vanished = true;
        late.ReportVisible((design.Placed[0].Cell, true, false));
        raid.Run(1);
        int channel = world.Channels.SupplyDepots.Channel(0);
        ChannelBunch open = Assert.Single(late.Sent, bunch => bunch.Channel == channel && bunch.Opened);
        SupplyDepotState state = world.SupplyDepots.Get(0);
        Assert.Equal((SupplyHatchState.Start, true), (state.Hatch, state.Stocked));
        Assert.Equal(world.SupplyDepotCatalog!.OpenBunch(0, channel, open.Sequence!.Value, new SupplyDepotView(state)).Payload, open.Payload);
    }

    // A player who has not possessed their character yet, and whom ARCs leave alone.
    private static ScriptedPlayer Player()
    {
        RealGameData.Require();
        Assert.SkipWhen(s_raid.Value is null, "the game data is older than the supply depots");
        return new ScriptedPlayer(loadout: InventoryTests.StandardLoadout(), gameData: s_raid.Value) { Member = { Vanished = true } };
    }

    // Puts a new crate into a player's hands; its index.
    private static int GiveCrate(ScriptedPlayer player)
    {
        CarryableDefinition crate = RealGameData.Data.Carryables.First(carryable => player.Raid.SupplyDepots!.Design.Placed[0].Hatch.Accepts.Any(carryable.Has));
        WorldCarryable placed = player.Raid.Carryables.Place(crate.Class, player.Member.Spawn.Location, default, default, 0)!;
        Assert.True(player.Raid.Carryables.PickUp(placed.Index, player.Member.Id));
        return placed.Index;
    }

    // Puts a player at the first depot, with its level; the interaction there.
    private static ulong At(ScriptedRaiders raid, ScriptedPlayer player, SupplyDepotUse use)
    {
        SupplyDepot placed = player.Raid.SupplyDepots!.Design.Placed[0];
        raid.StandAt(player, use == SupplyDepotUse.Deliver ? placed.Hatch.Location : placed.SearchLocation);
        player.ReportVisible((placed.Cell, true, false));
        raid.Run(1);
        return player.Raid.SupplyDepotCatalog!.Interaction(0, use);
    }
}
