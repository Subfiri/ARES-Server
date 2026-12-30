using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>The supply depots over time, on a made-up map with two of them.</summary>
public sealed class SupplyDepotStatesTests
{
    private const long Player = 42;
    private const long Other = 43;
    private const double Start = 1000;

    // A crate is in one second after the press. The hatch then takes 2 seconds to shut, stays shut for 3 and opens in 2.
    private const double In = Start + 1;
    private const double Shut = In + 2;
    private const double Reopens = Shut + 3;
    private const double Open = Reopens + 2;

    private readonly HashSet<long> _carrying = [Player, Other];
    private int _drawn;

    [Fact]
    public void A_raid_has_the_depots_whose_layer_is_active()
    {
        Assert.Null(SupplyDepotStates.Of(null, [], true, 1, Take, Fill));
        SupplyDepots layered = Design() with { Placed = [.. Design().Placed.Select(depot => depot with { DataLayer = "Layer" })] };
        Assert.Null(SupplyDepotStates.Of(layered, [], true, 1, Take, Fill));
        Assert.NotNull(SupplyDepotStates.Of(layered, ["Layer"], true, 1, Take, Fill));
    }

    [Fact]
    public void A_crate_shuts_the_hatch_and_turns_into_loot()
    {
        SupplyDepotStates depots = Raid();
        Assert.Equal((SupplyHatchState.Start, CurrentInteractionState.Idle), Shown(depots));
        Assert.False(depots.TrySearch(0, Player, Start, 1));

        Assert.True(depots.TryDeliver(0, Player, Start));
        Assert.Equal(CurrentInteractionState.Ongoing, depots.Get(0).Delivery);
        Assert.False(depots.TryDeliver(0, Other, Start));
        depots.Advance(In);
        Assert.Equal((SupplyHatchState.MovingToEnd, CurrentInteractionState.Disabled), Shown(depots));
        Assert.Equal((true, false, false, 1), (depots.Get(0).Crate, depots.Get(0).Usable, depots.Get(0).Stocked, depots.Deliveries));
        Assert.Equal((Player, null), (depots.DeliveredBy(0), depots.DeliveredBy(1)));
        Assert.DoesNotContain(Player, _carrying);

        // Each change has its exact time, whenever the raid gets to it.
        depots.Advance(Shut + 0.2);
        Assert.Equal((SupplyHatchState.End, Shut), (depots.Get(0).Hatch, depots.Get(0).ChangedAt));
        Assert.Equal((false, true, true, false), (depots.Get(0).Crate, depots.Get(0).Usable, depots.Get(0).Stocked, depots.Get(0).DoorOpen));
        Assert.True(depots.TrySearch(0, Other, Shut + 1, 1));
        depots.LookInside(0, Shut + 1);
        Assert.Equal((false, true), (depots.Get(0).Stocked, depots.Get(0).DoorOpen));
        Assert.Equal(1, depots.Items(0).Count(item => item is not null));

        depots.Advance(Reopens);
        Assert.Equal((SupplyHatchState.MovingToStart, CurrentInteractionState.Disabled), Shown(depots));
        depots.Advance(Open);
        Assert.Equal((SupplyHatchState.Start, CurrentInteractionState.Idle), Shown(depots));
        Assert.Equal(SupplyHatchState.Start, depots.Get(1).Hatch);
    }

    [Fact]
    public void A_late_raid_catches_up_with_the_hatch()
    {
        SupplyDepotStates depots = Raid();
        Assert.True(depots.TryDeliver(0, Player, Start));
        depots.Advance(In);
        depots.Advance(Open + 10);
        Assert.Equal((SupplyHatchState.Start, Open), (depots.Get(0).Hatch, depots.Get(0).ChangedAt));
    }

    [Fact]
    public void Another_crate_adds_to_what_raiders_left()
    {
        SupplyDepotStates depots = Raid();
        Deliver(depots, Player, Start);
        Deliver(depots, Other, Open);
        Assert.Equal((2, 2), (depots.Deliveries, depots.Items(0).Count(item => item is not null)));

        // There is room for three.
        _carrying.Add(Player);
        Deliver(depots, Player, Open + 100);
        _carrying.Add(Player);
        Deliver(depots, Player, Open + 200);
        Assert.Equal((4, 3), (depots.Deliveries, depots.Items(0).Count));
        Assert.DoesNotContain(null, depots.Items(0));
    }

    [Fact]
    public void New_loot_waits_for_the_raider_who_is_at_the_depot()
    {
        SupplyDepotStates depots = Raid();
        Deliver(depots, Player, Start);
        Assert.True(depots.TrySearch(0, Player, Open, 1));
        depots.LookInside(0, Open);
        Deliver(depots, Other, Open);
        Assert.Equal((1, false), (depots.Items(0).Count(item => item is not null), depots.Get(0).Stocked));

        depots.Store(0, [null, null, null]);
        depots.Release(0, Player);
        depots.Advance(Open + 60);
        Assert.Equal((1, true), (depots.Items(0).Count(item => item is not null), depots.Get(0).Stocked));
        Assert.True(depots.Get(0).DoorOpen);
    }

    [Fact]
    public void Every_crate_that_came_during_a_search_gives_its_loot()
    {
        SupplyDepotStates depots = Raid();
        Deliver(depots, Player, Start);
        Assert.True(depots.TrySearch(0, Player, Open, 1));
        depots.LookInside(0, Open);
        Deliver(depots, Other, Open);
        _carrying.Add(Other);
        Deliver(depots, Other, Open + 20);
        depots.Store(0, [null, null, null]);
        depots.Release(0, Player);
        depots.Advance(Open + 60);
        Assert.Equal((3, 2), (depots.Deliveries, depots.Items(0).Count(item => item is not null)));
    }

    [Fact]
    public void A_depot_that_does_not_refill_stays_shut_after_its_crate()
    {
        SupplyDepotStates depots = Raid(refill: false);
        Deliver(depots, Player, Start);
        Assert.Equal((SupplyHatchState.End, CurrentInteractionState.Disabled), Shown(depots));
        Assert.True(depots.Get(0).Usable);
        Assert.False(depots.TryDeliver(0, Other, Open + 60));
    }

    [Fact]
    public void Who_lets_go_or_has_no_crate_any_more_delivers_nothing()
    {
        SupplyDepotStates depots = Raid();
        Assert.True(depots.TryDeliver(0, Player, Start));
        depots.ReleaseHatch(Other);
        Assert.True(depots.Delivers(0, Player));
        depots.ReleaseHatch(Player);
        depots.Advance(Open);
        Assert.Equal((SupplyHatchState.Start, 0, null), (depots.Get(0).Hatch, depots.Deliveries, depots.DeliveredBy(0)));

        _carrying.Remove(Player);
        Assert.True(depots.TryDeliver(0, Player, Open));
        depots.Advance(Open + 1);
        Assert.Equal((SupplyHatchState.Start, 0, null), (depots.Get(0).Hatch, depots.Deliveries, depots.DeliveredBy(0)));
        Assert.Equal(CurrentInteractionState.Idle, depots.Get(0).Delivery);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_timestamps_and_volumes_do_not_wedge_depot(double badValue)
    {
        SupplyDepotStates depots = Raid();
        Assert.False(depots.TryDeliver(0, Player, badValue));
        Assert.Equal(CurrentInteractionState.Idle, depots.Get(0).Delivery);
        depots.Advance(badValue);
        Assert.Equal(SupplyHatchState.Start, depots.Get(0).Hatch);

        Deliver(depots, Player, Start);
        Assert.False(depots.TrySearch(0, Player, badValue, 1.0));
        Assert.False(depots.TrySearch(0, Player, Open, badValue));
        Assert.True(depots.TrySearch(0, Player, Open, 1.0));
    }

    private static SupplyDepots Design() => new(
        2,
        3,
        new BeaconContainer("Search", "Items", default, 0.5, null, 0, false, false, null, null, SupplyDepotClasses.LootType, 3, []),
        [],
        [Depot("A"), Depot("B")]);

    private static SupplyDepot Depot(string actor) =>
        new("Cell", null, actor, new DropBox(default, new BunkerInteraction(StandardInteractionType.Hold, 0.5, 0.5, null), ["Crate"], "/Game/Crate.Crate"), new Vector3D(100, 0, 0), 0);

    private static (SupplyHatchState Hatch, CurrentInteractionState Delivery) Shown(SupplyDepotStates depots) => (depots.Get(0).Hatch, depots.Get(0).Delivery);

    // A whole delivery, until the hatch is open again.
    private static void Deliver(SupplyDepotStates depots, long player, double at)
    {
        Assert.True(depots.TryDeliver(0, player, at));
        depots.Advance(at + (In - Start));
        depots.Advance(at + (Open - Start));
    }

    private SupplyDepotStates Raid(bool refill = true) => SupplyDepotStates.Of(Design(), [], refill, 1, Take, Fill)!;

    private bool Take(long player, int depot) => _carrying.Remove(player);

    // One item for three slots.
    private ContainerItem?[] Fill(BeaconContainer container, Vector3D place, Random random) => [new(1, new Guid(++_drawn, 0, 0, new byte[8]), 1, 1), null, null];
}
