using System.Collections.Immutable;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>A Harvester's lockers over time, on a made-up map.</summary>
public sealed class HarvesterLockerStatesTests
{
    private const string Layer = "Condition";
    private const long Player = 42;
    private const long Other = 43;
    private const double Hold = 5;

    private static readonly HarvesterLocker s_locker =
        new("Locker", default, new BunkerInteraction(StandardInteractionType.Hold, Hold, 0.2, null), default, 0, KeepsProgress: true, new Vector3D(0, 0, 50), default, 0.2, "Loot.Locker", 4);

    private static readonly ImmutableArray<Harvester> s_harvesters = [new(Layer, "/Game/Map/Cell", [s_locker, s_locker with { Actor = "Locker2", KeepsProgress = false }], HarvesterCoreStatesTests.MadeUpCore)];

    [Fact]
    public void Only_a_raid_with_the_Harvesters_layer_has_them()
    {
        Assert.Null(HarvesterLockerStates.Of(s_harvesters, ["Other"], 1, Fill));
        Assert.Null(HarvesterLockerStates.Of([], [Layer], 1, Fill));
        Assert.Equal(2, HarvesterLockerStates.Of(s_harvesters, [Layer], 1, Fill)?.Count);
        Assert.NotNull(HarvesterLockerStates.Of([s_harvesters[0] with { DataLayer = null }], [], 1, Fill));
    }

    [Fact]
    public void A_breached_locker_is_searched_by_one_player_at_a_time()
    {
        HarvesterLockerStates lockers = Raid();
        Assert.False(lockers.TrySearch(0, Player, 100, 1));
        Assert.Equal((CurrentInteractionState.Idle, CurrentInteractionState.Disabled), Interactions(lockers));

        Assert.True(lockers.TryBreach(0, Player, 100, Hold));
        Assert.False(lockers.TryBreach(0, Other, 101, Hold));
        Assert.Equal((LootActivityState.Unlocking, CurrentInteractionState.Ongoing), (lockers.Get(0).Loot, lockers.Get(0).Breach));
        lockers.Advance(100 + Hold - 0.1);
        Assert.False(lockers.Get(0).Breached);
        lockers.Advance(100 + Hold);
        Assert.Equal((LootActivityState.Unlocked, null), (lockers.Get(0).Loot, lockers.Get(0).Hold));
        Assert.Equal((CurrentInteractionState.SuccessDisabled, CurrentInteractionState.Idle), Interactions(lockers));
        Assert.False(lockers.TryBreach(0, Other, 106, Hold));

        Assert.True(lockers.TrySearch(0, Other, 110, 0.5));
        Assert.False(lockers.TrySearch(0, Player, 110, 1));
        lockers.Open(0, 111);
        Assert.Equal((LootActivityState.LootOpened, 111.0), (lockers.Get(0).Loot, lockers.Get(0).OpenedAt!.Value));
        lockers.Store(0, []);
        lockers.Release(0, Player, 112);
        Assert.Equal(Other, lockers.Get(0).Hold?.Player);
        lockers.Release(0, Other, 113);
        Assert.Equal((null, CurrentInteractionState.SuccessIdle), (lockers.Get(0).Hold, lockers.Get(0).Search(null).State));
        Assert.Empty(lockers.Items(0));

        // It stays open, and shows when it was opened first.
        Assert.True(lockers.TrySearch(0, Player, 120, 1));
        lockers.Open(0, 121);
        Assert.Equal(111, lockers.Get(0).OpenedAt);
    }

    [Fact]
    public void A_breach_that_was_cut_short_goes_on_where_it_stopped()
    {
        HarvesterLockerStates lockers = Raid();
        Assert.True(lockers.TryBreach(0, Player, 100, Hold));
        Assert.True(lockers.TryBreach(1, Other, 100, Hold));
        lockers.ReleaseAll(Player, 102);
        lockers.ReleaseAll(Other, 102);
        Assert.Equal((LootActivityState.Idle, 2.0, null), (lockers.Get(0).Loot, lockers.Get(0).KeptSeconds, lockers.Get(0).Hold));
        Assert.Equal(0, lockers.Get(1).KeptSeconds);

        // Let go of before the hold began, nothing is added.
        Assert.True(lockers.TryBreach(0, Other, 110, Hold));
        lockers.Release(0, Other, 109.9);
        Assert.Equal(2, lockers.Get(0).KeptSeconds);

        Assert.True(lockers.TryBreach(0, Other, 120, Hold));
        lockers.Advance(120 + Hold - 2);
        Assert.True(lockers.Get(0).Breached);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_inputs_are_ignored(double badValue)
    {
        HarvesterLockerStates lockers = Raid();
        Assert.False(lockers.TryBreach(0, Player, badValue, Hold));
        Assert.False(lockers.TryBreach(0, Player, 100, badValue));
        Assert.False(lockers.TryBreach(0, Player, 100, -1));
        Assert.Null(lockers.Get(0).Hold);

        Assert.True(lockers.TryBreach(0, Player, 100, Hold));
        lockers.Release(0, Player, badValue);
        Assert.NotNull(lockers.Get(0).Hold);
        lockers.Advance(badValue);
        Assert.False(lockers.Get(0).Breached);

        lockers.Advance(100 + Hold);
        Assert.True(lockers.Get(0).Breached);
        Assert.False(lockers.TrySearch(0, Player, badValue, 1));
        Assert.False(lockers.TrySearch(0, Player, 110, badValue));
        Assert.Null(lockers.Get(0).Hold);

        Assert.True(lockers.TrySearch(0, Player, 110, 1));
        lockers.Open(0, badValue);
        Assert.Null(lockers.Get(0).OpenedAt);
    }

    private static IReadOnlyList<ContainerItem?> Fill(HarvesterLocker locker, Vector3D place, Random random) => new ContainerItem?[locker.SlotCount];

    private static HarvesterLockerStates Raid() => HarvesterLockerStates.Of(s_harvesters, [Layer], 1, Fill)!;

    private static (CurrentInteractionState Breach, CurrentInteractionState Search) Interactions(HarvesterLockerStates lockers) =>
        (lockers.Get(0).Breach, lockers.Get(0).Search(null).State);
}
