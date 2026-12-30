using System.Collections.Immutable;
using Ares.Common.Game.Raids;
using Ares.Common.Maps;
using Ares.Raid.World.Actors;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>A bridge with a lever on each side, and one with a lever of its own, over time on a made-up map.</summary>
public sealed class BridgeStatesTests
{
    private const string Layer = "Condition";
    private const string Cell = "/Game/Map/Cell";
    private const long Player = 42;

    private static readonly ImmutableArray<BridgeGroup> s_groups =
    [
        new(null, true, 12, [new MovableBridge(Cell, "Bridge")], [Lever("A"), Lever("B")]),
        new(Layer, false, 12, [new MovableBridge(Cell, "Other")], [Lever("C")]),
    ];

    [Fact]
    public void Only_a_raid_with_bridges_has_them()
    {
        Assert.Null(BridgeStates.Of([], [], Rules()));
        Assert.Null(BridgeStates.Of([s_groups[1]], [], Rules()));
        BridgeStates bridges = Raid();
        Assert.Equal((true, false), (bridges.Present(0), bridges.Present(1)));
        Assert.False(bridges.Hold(2, Player, 100));
        Assert.True(BridgeStates.Of(s_groups, [Layer], Rules())!.Hold(2, Player, 100));
    }

    [Fact]
    public void A_lever_lowers_the_bridge_and_the_other_one_raises_it()
    {
        BridgeStates bridges = Raid();
        Assert.Equal(new PlatformState(MovablePlatformState.End), bridges.Get(0));
        Assert.Equal((false, true), (bridges.IsFlat(0), bridges.IsRaised(0)));

        Assert.True(bridges.Hold(0, Player, 100));
        Assert.Equal(CurrentInteractionState.Ongoing, bridges.Lever(0).Interaction);
        bridges.Advance(100.4);
        Assert.Empty(bridges.TakeGone());
        bridges.Advance(100.5);
        Assert.Equal(new PlatformState(MovablePlatformState.MovingToStart, 100.5, 0), bridges.Get(0));
        Assert.Equal((false, false), (bridges.IsFlat(0), bridges.IsRaised(0)));
        Assert.Equal([(0, DoorPartKind.RaisedBridge)], bridges.TakeGone());
        Assert.Empty(bridges.TakeGone());

        bridges.Advance(112.4);
        Assert.False(bridges.IsFlat(0));
        bridges.Advance(112.5);
        Assert.Equal(new PlatformState(MovablePlatformState.Start, 112.5, 0), bridges.Get(0));
        Assert.True(bridges.IsFlat(0));
        Assert.Empty(bridges.TakeGone());

        Assert.True(bridges.Hold(1, Player, 120));
        bridges.Advance(121);
        Assert.Equal(new PlatformState(MovablePlatformState.MovingToEnd, 121, 0), bridges.Get(0));
        Assert.Equal([(0, DoorPartKind.FlatBridge)], bridges.TakeGone());
        bridges.Advance(133);
        Assert.True(bridges.IsRaised(0));
        Assert.Equal(2, bridges.Moves);
    }

    /// <summary>The progress a client gets is that of the way the bridge goes now, so a turn swaps what is behind it and what is left.</summary>
    [Fact]
    public void A_bridge_turns_back_where_it_is()
    {
        BridgeStates bridges = Raid();
        Pull(bridges, 0, 100);
        Pull(bridges, 1, 105);
        Assert.Equal(new PlatformState(MovablePlatformState.MovingToEnd, 105, 7), bridges.Get(0));

        // Only the place it left at first is gone: it never got to the other one.
        Assert.Equal([(0, DoorPartKind.RaisedBridge)], bridges.TakeGone());
        Pull(bridges, 0, 107);
        Assert.Equal(new PlatformState(MovablePlatformState.MovingToStart, 107, 3), bridges.Get(0));
        bridges.Advance(115.9);
        Assert.False(bridges.IsFlat(0));
        bridges.Advance(116);
        Assert.True(bridges.IsFlat(0));
    }

    [Fact]
    public void A_lever_comes_up_again_and_can_be_let_go_of()
    {
        BridgeStates bridges = Raid();
        Assert.False(bridges.Release(Player));
        Assert.True(bridges.Hold(0, Player, 100));
        Assert.False(bridges.Hold(0, Player + 1, 100));
        Assert.True(bridges.Release(Player));
        bridges.Advance(101);
        Assert.Equal((0, CurrentInteractionState.Idle), (bridges.Moves, bridges.Lever(0).Interaction));

        Pull(bridges, 0, 200);
        Assert.Equal((true, CurrentInteractionState.SuccessDisabled), (bridges.Lever(0).Engaged, bridges.Lever(0).Interaction));
        Assert.False(bridges.Hold(0, Player, 200.1));
        Assert.Equal(CurrentInteractionState.Idle, bridges.Lever(1).Interaction);
        bridges.Advance(201.4);
        Assert.True(bridges.Lever(0).Engaged);
        bridges.Advance(201.5);
        Assert.Equal((false, CurrentInteractionState.Idle), (bridges.Lever(0).Engaged, bridges.Lever(0).Interaction));
    }

    [Fact]
    public void Levers_that_only_lower_are_done_after_that()
    {
        BridgeStates bridges = BridgeStates.Of(s_groups, [Layer], Rules(canBeRaised: false))!;

        // The other bridge lies flat from the start.
        Assert.Equal(CurrentInteractionState.Disabled, bridges.Lever(2).Interaction);
        Assert.True(bridges.Hold(1, Player + 1, 99.9));
        Pull(bridges, 0, 100);
        Assert.Equal(MovablePlatformState.MovingToStart, bridges.Get(0).State);
        Assert.False(bridges.Release(Player + 1));
        bridges.Advance(150);
        Assert.True(bridges.IsFlat(0));
        Assert.All([0, 1], lever =>
        {
            Assert.Equal(CurrentInteractionState.Disabled, bridges.Lever(lever).Interaction);
            Assert.False(bridges.Hold(lever, Player, 151));
        });
        Assert.Equal(1, bridges.Moves);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_timestamps_do_not_wedge_bridge_levers(double badTime)
    {
        BridgeStates bridges = Raid();
        Assert.False(bridges.Hold(0, Player, badTime));
        Assert.Equal(CurrentInteractionState.Idle, bridges.Lever(0).Interaction);
        bridges.Advance(badTime);
        Assert.Equal(0, bridges.Moves);

        Assert.True(bridges.Hold(0, Player, 100));
        bridges.Advance(badTime);
        Assert.Equal(CurrentInteractionState.Ongoing, bridges.Lever(0).Interaction);
        bridges.Advance(100.5);
        Assert.Equal(1, bridges.Moves);
    }

    private static BridgeStates Raid() => BridgeStates.Of(s_groups, [], Rules())!;

    private static BridgeRules Rules(bool canBeRaised = true) => new(canBeRaised, 1.5);

    // Pulls a lever so that it goes down at this time.
    private static void Pull(BridgeStates bridges, int lever, double at)
    {
        Assert.True(bridges.Hold(lever, Player, at - 0.5));
        bridges.Advance(at);
    }

    private static PowerSwitchPlacement Lever(string actor) => new(Cell, actor, default, new BunkerInteraction(StandardInteractionType.Hold, 0, 0.5, null), []);
}
