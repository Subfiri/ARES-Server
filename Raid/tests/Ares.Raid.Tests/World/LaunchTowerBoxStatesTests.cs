using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>The boxes on the launch towers over time, on a made-up map with two of them.</summary>
public sealed class LaunchTowerBoxStatesTests
{
    private const long Player = 42;
    private const long Other = 43;
    private const double Start = 1000;

    // The hold starts half a second after the press, and is through 5 seconds later.
    private const double Through = Start + 5.5;

    [Fact]
    public void They_come_with_the_generators_of_the_towers()
    {
        Assert.Null(LaunchTowerBoxStates.Of(Design(), generators: false, 1, Fill));
        Assert.Null(LaunchTowerBoxStates.Of(null, generators: true, 1, Fill));
        Assert.Equal(2, Raid().Count);
    }

    [Fact]
    public void A_box_calls_ARCs_once_and_opens_after_its_wait()
    {
        LaunchTowerBoxStates boxes = Raid();
        Assert.Equal((LootActivityState.Idle, CurrentInteractionState.Idle), Shown(boxes, 0));
        Assert.True(boxes.TryUnlock(0, Player, Start));
        Assert.Equal((LootActivityState.Unlocking, CurrentInteractionState.Ongoing), Shown(boxes, 0));
        boxes.Advance(Through - 0.1);
        Assert.True(boxes.Unlocks(0, Player));
        Assert.False(boxes.TryTakeCall(out _));

        // Each change has its exact time, whenever the raid gets to it.
        boxes.Advance(Through + 0.2);
        Assert.Equal((LootActivityState.PostUnlockingWait, CurrentInteractionState.SuccessDisabled), Shown(boxes, 0));
        Assert.Equal(Through, boxes.Get(0).ChangedAt);
        Assert.True(boxes.TryTakeCall(out TowerBoxCall call));
        Assert.Equal(new TowerBoxCall(0, Player), call);
        Assert.False(boxes.TryTakeCall(out _));
        Assert.False(boxes.TrySearch(0, Player, Through + 1, 1));

        boxes.Advance(Through + 60.3);
        Assert.Equal((LootActivityState.Unlocked, CurrentInteractionState.SuccessDisabled), Shown(boxes, 0));
        Assert.Equal(Through + 60, boxes.Get(0).ChangedAt);
        Assert.False(boxes.TryUnlock(0, Other, Through + 61));
        Assert.Equal((LootActivityState.Idle, CurrentInteractionState.Idle), Shown(boxes, 1));
    }

    [Fact]
    public void A_hold_that_is_cut_short_starts_over_and_calls_nobody()
    {
        LaunchTowerBoxStates boxes = Raid();
        Assert.True(boxes.TryUnlock(0, Player, Start));
        Assert.False(boxes.TryUnlock(0, Other, Start + 1));
        boxes.ReleaseAll(Other, Start + 1);
        Assert.True(boxes.Unlocks(0, Player));
        boxes.ReleaseAll(Player, Start + 4);
        Assert.Equal((LootActivityState.Idle, CurrentInteractionState.Idle), Shown(boxes, 0));

        Assert.True(boxes.TryUnlock(0, Other, Start + 4));
        boxes.Advance(Through + 3);
        Assert.False(boxes.TryTakeCall(out _));
        boxes.Advance(Through + 4);
        Assert.True(boxes.TryTakeCall(out TowerBoxCall call));
        Assert.Equal(Other, call.Player);
    }

    [Fact]
    public void One_raider_at_a_time_searches_an_open_box_and_what_they_leave_stays()
    {
        LaunchTowerBoxStates boxes = Raid();
        Assert.True(boxes.TryUnlock(1, Player, Start));
        boxes.Advance(Through + 60);
        Assert.Single(boxes.Items(1), item => item is not null);
        Assert.True(boxes.TrySearch(1, Other, Through + 61, 1));
        Assert.False(boxes.TrySearch(1, Player, Through + 61, 1));
        boxes.LookInside(1, Through + 62);
        Assert.Equal((LootActivityState.LootOpened, Through + 62), (boxes.Get(1).Loot, boxes.Get(1).ChangedAt));
        boxes.ReleaseAll(Other, Through + 63);

        // Only the first look opens it.
        Assert.True(boxes.TrySearch(1, Player, Through + 64, 1));
        boxes.LookInside(1, Through + 65);
        Assert.Equal((LootActivityState.LootOpened, Through + 62), (boxes.Get(1).Loot, boxes.Get(1).ChangedAt));
        boxes.Store(1, [null]);
        boxes.Release(1, Player);
        Assert.Equal((false, true), (boxes.Searches(1, Player), boxes.Items(1)[0] is null));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_timestamps_and_volumes_are_ignored(double badValue)
    {
        LaunchTowerBoxStates boxes = Raid();
        Assert.False(boxes.TryUnlock(0, Player, badValue));
        Assert.Equal((LootActivityState.Idle, CurrentInteractionState.Idle), Shown(boxes, 0));

        Assert.True(boxes.TryUnlock(0, Player, Start));
        boxes.ReleaseAll(Player, badValue);
        Assert.True(boxes.Unlocks(0, Player));
        boxes.Advance(badValue);
        Assert.Equal(LootActivityState.Unlocking, boxes.Get(0).Loot);

        boxes.Advance(Through + 60);
        Assert.Equal(LootActivityState.Unlocked, boxes.Get(0).Loot);
        Assert.False(boxes.TrySearch(0, Player, badValue, 1));
        Assert.False(boxes.TrySearch(0, Player, Through + 61, badValue));
        Assert.False(boxes.Searches(0, Player));

        Assert.True(boxes.TrySearch(0, Player, Through + 61, 1));
        boxes.LookInside(0, badValue);
        Assert.Equal(LootActivityState.Unlocked, boxes.Get(0).Loot);
        boxes.LookInside(0, Through + 62);
        Assert.Equal(LootActivityState.LootOpened, boxes.Get(0).Loot);
    }

    private static LaunchTowerBoxes Design() => new(
        new BunkerInteraction(StandardInteractionType.Hold, 5, 0.5, null),
        new Vector3D(0, 120, 100),
        60,
        new BunkerWaves(3, 20, "Drones", new Vector3D(70, 550, 0)),
        new BeaconContainer("Search", "Items", new Vector3D(0, -100, 50), 0.5, null, 0, false, false, null, null, LaunchTowerBoxClasses.LootType, 1, []),
        [new LaunchTowerBoxSpot("Cell", "A", default, default), new LaunchTowerBoxSpot("Cell", "B", new Vector3D(3000, 0, 0), default)]);

    private static ContainerItem?[] Fill(BeaconContainer container, Vector3D place, Random random) => [new(1, new Guid(7, 0, 0, new byte[8]), 1, 1)];

    private static LaunchTowerBoxStates Raid() => LaunchTowerBoxStates.Of(Design(), generators: true, 1, Fill)!;

    private static (LootActivityState Loot, CurrentInteractionState Unlock) Shown(LaunchTowerBoxStates boxes, int box) => (boxes.Get(box).Loot, boxes.Get(box).Unlock);
}
