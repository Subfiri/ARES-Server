using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>The wrecks of ARCs over time, on a made-up map.</summary>
public sealed class HuskStatesTests
{
    private const string Layer = "Condition";
    private const long Player = 42;
    private const long Other = 43;
    private const double Hold = 5;

    private const int Wasp = 0;
    private const int Baron = 1;
    private const int Pile = 2;

    [Fact]
    public void Those_of_a_data_layer_are_only_there_with_it()
    {
        Assert.Null(HuskStates.Of(null, [Layer], 1, Fill));
        Assert.Null(HuskStates.Of(Design() with { Placed = [Place(Wasp, "Husk", Layer)] }, ["Other"], 1, Fill));
        HuskStates husks = HuskStates.Of(Design(), [], 1, Fill)!;
        Assert.Equal((3, true, true, false), (husks.Count, husks.Present(Wasp), husks.Present(Baron), husks.Present(Pile)));
        Assert.Empty(husks.Items(Pile, 0));
        Assert.False(husks.TrySearch(Pile, 0, Player, 100, 1));
        Assert.True(Raid().Present(Pile));
    }

    /// <summary>The map gives every wreck two interactions. Only one of them does something.</summary>
    [Fact]
    public void Only_a_wreck_with_a_hatch_is_breached_before_its_search()
    {
        HuskStates husks = Raid();
        Assert.Equal((LootActivityState.Idle, CurrentInteractionState.Disabled, CurrentInteractionState.Idle), Shown(husks, Wasp));
        Assert.False(husks.TryBreach(Wasp, Player, 100, Hold));
        Assert.True(husks.TrySearch(Wasp, 0, Player, 100, 1));

        Assert.Equal((LootActivityState.Idle, CurrentInteractionState.Idle, CurrentInteractionState.Disabled), Shown(husks, Baron));
        Assert.False(husks.TrySearch(Baron, 0, Player, 100, 1));
        Assert.True(husks.TryBreach(Baron, Player, 100, Hold));
        Assert.False(husks.TryBreach(Baron, Other, 101, Hold));
        Assert.Equal((LootActivityState.Unlocking, CurrentInteractionState.Ongoing, CurrentInteractionState.Disabled), Shown(husks, Baron));
        husks.Advance(100 + Hold - 0.1);
        Assert.False(husks.Get(Baron).Searchable);
        husks.Advance(100 + Hold);
        Assert.Equal((LootActivityState.Unlocked, CurrentInteractionState.SuccessDisabled, CurrentInteractionState.Idle), Shown(husks, Baron));
        Assert.True(husks.TrySearch(Baron, 0, Other, 106, 1));
        husks.Open(Baron, 0, 107);
        Assert.Equal((LootActivityState.LootOpened, 107.0), (husks.Get(Baron).Loot, husks.Get(Baron).ChangedAt));
    }

    [Fact]
    public void One_raider_at_a_time_searches_a_wreck_and_what_they_leave_stays()
    {
        HuskStates husks = Raid();
        HuskState untouched = husks.Get(Wasp);
        Assert.True(husks.TrySearch(Wasp, 0, Player, 100, 1));
        Assert.NotEqual(untouched, husks.Get(Wasp));
        Assert.False(husks.TrySearch(Wasp, 0, Other, 100, 1));
        husks.Release(Wasp, 0, Other, 101);
        Assert.Equal(Player, husks.Get(Wasp).Containers[0].Shared.Player);

        // Broken off before it opened: nothing changed, and nothing is kept.
        husks.ReleaseAll(Player, 103);
        Assert.Equal((LootActivityState.Idle, CurrentInteractionState.Disabled, CurrentInteractionState.Idle), Shown(husks, Wasp));
        Assert.Equal(0, husks.Get(Wasp).Containers[0].KeptSeconds);
        Assert.Equal(untouched, husks.Get(Wasp));

        Assert.True(husks.TrySearch(Wasp, 0, Other, 110, 1));
        husks.Open(Wasp, 0, 115);
        husks.Store(Wasp, 0, [null]);
        husks.Release(Wasp, 0, Other, 116);
        Assert.Equal((LootActivityState.LootOpened, CurrentInteractionState.Disabled, CurrentInteractionState.SuccessIdle), Shown(husks, Wasp));
        Assert.Equal([null], husks.Items(Wasp, 0));

        // Only the first look opens it.
        Assert.True(husks.TrySearch(Wasp, 0, Player, 120, 1));
        husks.Open(Wasp, 0, 121);
        Assert.Equal((115.0, 115.0), (husks.Get(Wasp).ChangedAt, husks.Get(Wasp).Containers[0].Shared.OpenedAt!.Value));
    }

    [Fact]
    public void Raiders_search_different_wrecks_of_a_pile_at_the_same_time()
    {
        HuskStates husks = Raid();
        Assert.True(husks.TrySearch(Pile, 0, Player, 100, 1));
        Assert.True(husks.TrySearch(Pile, 1, Other, 101, 1));
        husks.Open(Pile, 1, 106);
        husks.Store(Pile, 1, [null]);
        husks.ReleaseAll(Other, 107);
        HuskState state = husks.Get(Pile);
        Assert.Equal((Player, null), (state.Containers[0].Shared.Player!.Value, state.Containers[1].Shared.Player));
        Assert.Equal((null, 106.0), (state.Containers[0].Shared.OpenedAt, state.Containers[1].Shared.OpenedAt!.Value));
        Assert.NotNull(Assert.Single(husks.Items(Pile, 0)));
        Assert.Null(Assert.Single(husks.Items(Pile, 1)));
    }

    [Theory]
    [InlineData(true, 3)]
    [InlineData(false, Hold)]
    public void A_breach_goes_on_where_it_stopped_when_the_wreck_keeps_it(bool keeps, double left)
    {
        HuskStates husks = Raid(keeps);
        Assert.True(husks.TryBreach(Baron, Player, 100, Hold));
        husks.ReleaseAll(Player, 102);
        Assert.Equal((LootActivityState.Idle, CurrentInteractionState.Idle, CurrentInteractionState.Disabled), Shown(husks, Baron));
        Assert.True(husks.TryBreach(Baron, Other, 110, Hold));
        husks.Advance(110 + left - 0.1);
        Assert.False(husks.Get(Baron).Searchable);
        husks.Advance(110 + left);
        Assert.True(husks.Get(Baron).Searchable);

        // The hold of a search that nobody finished is kept the same way.
        Assert.True(husks.TrySearch(Wasp, 0, Player, 200, 1));
        husks.Release(Wasp, 0, Player, 202);
        Assert.Equal(keeps ? 2 : 0, husks.Get(Wasp).Containers[0].KeptSeconds);
    }

    /// <summary>Clients get a wreck again only when its state is another one.</summary>
    [Fact]
    public void A_state_stays_the_same_until_something_happens()
    {
        HuskStates husks = Raid();
        HuskState before = husks.Get(Wasp);
        husks.Advance(100);
        husks.ReleaseAll(Player, 100);
        husks.SetSound(Wasp, 0, ItemContainerSoundState.Opening);
        Assert.Same(before, husks.Get(Wasp));
        Assert.True(husks.TrySearch(Wasp, 0, Player, 100, 1));
        husks.SetSound(Wasp, 0, ItemContainerSoundState.Opening);
        HuskState opening = husks.Get(Wasp);
        Assert.Equal(ItemContainerSoundState.Opening, opening.Containers[0].Shared.Sound);
        husks.SetSound(Wasp, 0, ItemContainerSoundState.Opening);
        Assert.Same(opening, husks.Get(Wasp));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_inputs_are_ignored(double badValue)
    {
        HuskStates husks = Raid();
        Assert.False(husks.TryBreach(Baron, Player, badValue, Hold));
        Assert.False(husks.TryBreach(Baron, Player, 100, badValue));
        Assert.False(husks.TryBreach(Baron, Player, 100, -1));
        Assert.Null(husks.Get(Baron).Hold);

        Assert.True(husks.TryBreach(Baron, Player, 100, Hold));
        husks.ReleaseBreach(Baron, Player, badValue);
        husks.ReleaseAll(Player, badValue);
        Assert.NotNull(husks.Get(Baron).Hold);
        husks.Advance(badValue);
        Assert.False(husks.Get(Baron).Searchable);

        Assert.False(husks.TrySearch(Wasp, 0, Player, badValue, 1));
        Assert.False(husks.TrySearch(Wasp, 0, Player, 100, badValue));
        Assert.Null(husks.Get(Wasp).Containers[0].Shared.Player);

        Assert.True(husks.TrySearch(Wasp, 0, Player, 100, 1));
        husks.Open(Wasp, 0, badValue);
        Assert.Null(husks.Get(Wasp).Containers[0].Shared.OpenedAt);
        husks.Release(Wasp, 0, Player, badValue);
        Assert.Equal(Player, husks.Get(Wasp).Containers[0].Shared.Player);
    }

    private static Husks Design(bool keeps = false) => new(
        [
            new HuskModel("Wasp", null, [Container("Search", keeps)]),
            new HuskModel("Baron", new HuskBreach(new BunkerInteraction(StandardInteractionType.Hold, Hold, 0.5, null), keeps, null), [Container("Search", keeps)]),
            new HuskModel("Pile", null, [Container("Search", keeps), Container("Search1", keeps)]),
        ],
        [Place(Wasp, "A", null), Place(Baron, "B", null), Place(Pile, "C", Layer)]);

    private static HuskContainer Container(string search, bool keeps) =>
        new(new BeaconContainer(search, "Items", default, 0.5, null, Hold, keeps, true, null, null, "Loot.Husk", 1, []), HoldsEverySearch: false);

    private static Husk Place(int model, string actor, string? layer)
    {
        HuskPlace place = new(default, 0);
        return new Husk("Cell", layer, actor, model, model == Baron ? place : null, model == Pile ? [place, place] : [place]);
    }

    private static ContainerItem?[] Fill(HuskModel model, BeaconContainer container, Vector3D place, Random random) => [new(1, new Guid(7, 0, 0, new byte[8]), 1, 1)];

    private static HuskStates Raid(bool keeps = false) => HuskStates.Of(Design(keeps), [Layer], 1, Fill)!;

    private static (LootActivityState Loot, CurrentInteractionState Breach, CurrentInteractionState Search) Shown(HuskStates husks, int husk)
    {
        HuskState state = husks.Get(husk);
        return (state.Loot, state.Breach, state.Containers[0].Shared.Search(state.Searchable, null).State);
    }
}
