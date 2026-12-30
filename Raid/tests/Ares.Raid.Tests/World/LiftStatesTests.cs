using System.Collections.Immutable;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Lifts and their buttons over time.</summary>
public sealed class LiftStatesTests
{
    private const string Layer = "Condition";
    private const string Cell = "/Game/Map/Cell";
    private const long Player = 42;

    private static readonly LiftButtonId s_platform = new(0, false);
    private static readonly LiftButtonId s_base = new(0, true);

    private static readonly ImmutableArray<MovableLift> s_lifts = [Lift("Lift_1", MovablePlatformState.Start), Lift("Lift_2", MovablePlatformState.End, Layer)];

    [Fact]
    public void Only_a_raid_with_the_data_layer_of_a_lift_has_it()
    {
        Assert.Null(LiftStates.Of([], []));
        Assert.Null(LiftStates.Of([s_lifts[1]], []));

        LiftStates lifts = LiftStates.Of(s_lifts, [])!;
        Assert.Equal((true, false), (lifts.Present(0), lifts.Present(1)));
        Assert.False(lifts.Hold(new LiftButtonId(1, true), Player, 100));

        lifts = LiftStates.Of(s_lifts, [Layer])!;
        Assert.True(lifts.Present(1));
        Assert.True(lifts.IsRaised(1));
        Assert.True(lifts.Hold(new LiftButtonId(1, true), Player, 100));
    }

    [Fact]
    public void A_press_moves_the_lift_and_the_other_button_brings_it_back()
    {
        LiftStates lifts = Raid();
        Assert.Equal(new PlatformState(MovablePlatformState.Start), lifts.Get(0).Platform);
        Assert.Equal((true, false), (lifts.IsLowered(0), lifts.IsRaised(0)));

        Assert.True(lifts.Hold(s_platform, Player, 100));
        Assert.Equal(CurrentInteractionState.Ongoing, lifts.Button(s_platform).Interaction);
        lifts.Advance(100.4);
        Assert.Empty(lifts.TakeGone());
        lifts.Advance(100.5);
        Assert.Equal(new PlatformState(MovablePlatformState.MovingToEnd, 100.5, 0), lifts.Get(0).Platform);
        Assert.Equal((false, false), (lifts.IsLowered(0), lifts.IsRaised(0)));
        Assert.Equal([(0, DoorPartKind.LoweredLift)], lifts.TakeGone());
        Assert.Empty(lifts.TakeGone());

        lifts.Advance(110.4);
        Assert.False(lifts.IsRaised(0));
        lifts.Advance(110.5);
        Assert.Equal(new PlatformState(MovablePlatformState.End, 110.5, 0), lifts.Get(0).Platform);
        Assert.Empty(lifts.TakeGone());

        Press(lifts, s_base, 120);
        Assert.Equal(new PlatformState(MovablePlatformState.MovingToStart, 120, 0), lifts.Get(0).Platform);
        Assert.Equal([(0, DoorPartKind.RaisedLift)], lifts.TakeGone());
        lifts.Advance(130);
        Assert.True(lifts.IsLowered(0));
        Assert.Equal(2, lifts.Moves);
    }

    /// <summary>A press switches its button off. That on the platform is on again a second later, that at the foot once the lift goes up.</summary>
    [Fact]
    public void Buttons_go_off_with_a_press_and_come_on_again()
    {
        LiftStates lifts = Raid();
        Press(lifts, s_platform, 100);
        Assert.Equal((CurrentInteractionState.SuccessDisabled, CurrentInteractionState.Idle), Buttons(lifts));
        Assert.False(lifts.Hold(s_platform, Player, 100.1));
        lifts.Advance(100.9);
        Assert.Equal((CurrentInteractionState.SuccessDisabled, CurrentInteractionState.Idle), Buttons(lifts));
        lifts.Advance(101);
        Assert.Equal((CurrentInteractionState.Idle, CurrentInteractionState.Idle), Buttons(lifts));

        lifts.Advance(110);
        Press(lifts, s_base, 120);
        Assert.Equal((CurrentInteractionState.Idle, CurrentInteractionState.SuccessDisabled), Buttons(lifts));
        lifts.Advance(131);
        Assert.True(lifts.IsLowered(0));
        Assert.Equal((CurrentInteractionState.Idle, CurrentInteractionState.SuccessDisabled), Buttons(lifts));
        Assert.False(lifts.Hold(s_base, Player, 132));

        // Going up brings it on; going down from the platform switches it off without a press of its own.
        Press(lifts, s_platform, 140);
        Assert.Equal((CurrentInteractionState.SuccessDisabled, CurrentInteractionState.Idle), Buttons(lifts));
        lifts.Advance(150);
        Press(lifts, s_platform, 160);
        Assert.Equal((CurrentInteractionState.SuccessDisabled, CurrentInteractionState.Disabled), Buttons(lifts));
    }

    /// <summary>The base button starts on even when the lift starts down, and then it sends the lift up. It is on again at once, as the lift goes up.</summary>
    [Fact]
    public void The_button_at_the_foot_can_send_a_lift_up_that_nobody_moved_yet()
    {
        LiftStates lifts = Raid();
        Press(lifts, s_base, 100);
        Assert.Equal(MovablePlatformState.MovingToEnd, lifts.Get(0).Platform.State);
        Assert.Equal((CurrentInteractionState.Idle, CurrentInteractionState.Idle), Buttons(lifts));
    }

    [Fact]
    public void A_button_can_start_switched_off()
    {
        MovableLift lift = Lift("Lift_1", MovablePlatformState.Start);
        LiftStates lifts = LiftStates.Of([lift with { BaseButton = lift.BaseButton with { StartsEnabled = false } }], [])!;
        Assert.Equal((CurrentInteractionState.Idle, CurrentInteractionState.Disabled), Buttons(lifts));
        Assert.False(lifts.Hold(s_base, Player, 100));
        Press(lifts, s_platform, 100);
        Assert.Equal(CurrentInteractionState.Idle, lifts.Button(s_base).Interaction);
    }

    /// <summary>The progress a client gets is that of the way the lift goes now, so a turn swaps what is behind it and what is left.</summary>
    [Fact]
    public void A_lift_turns_back_where_it_is()
    {
        LiftStates lifts = Raid();
        Press(lifts, s_platform, 100);
        Press(lifts, s_base, 104);
        Assert.Equal(new PlatformState(MovablePlatformState.MovingToStart, 104, 6), lifts.Get(0).Platform);

        // Only the place it left at first is gone: it never got to the other one.
        Assert.Equal([(0, DoorPartKind.LoweredLift)], lifts.TakeGone());
        lifts.Advance(107.9);
        Assert.False(lifts.IsLowered(0));
        lifts.Advance(108);
        Assert.True(lifts.IsLowered(0));
    }

    /// <summary>Two raiders press at the same time: the one on the platform sends the lift down, and the press at the foot is over with that.</summary>
    [Fact]
    public void A_press_at_the_foot_ends_when_the_lift_goes_down_before_it()
    {
        LiftStates lifts = LiftStates.Of([Lift("Lift_1", MovablePlatformState.End)], [])!;
        Assert.True(lifts.Hold(s_platform, Player, 100));
        Assert.True(lifts.Hold(s_base, Player + 1, 100.2));
        lifts.Advance(100.5);
        Assert.Equal((CurrentInteractionState.SuccessDisabled, CurrentInteractionState.Disabled), Buttons(lifts));
        lifts.Advance(100.8);
        Assert.Equal((1, MovablePlatformState.MovingToStart), (lifts.Moves, lifts.Get(0).Platform.State));
        Assert.Equal((true, false), (lifts.HasPressed(s_platform, Player), lifts.HasPressed(s_base, Player + 1)));
    }

    [Fact]
    public void A_button_can_be_let_go_of()
    {
        LiftStates lifts = Raid();
        Assert.False(lifts.Release(Player));
        Assert.True(lifts.Hold(s_platform, Player, 100));
        Assert.False(lifts.Hold(s_platform, Player + 1, 100));
        Assert.True(lifts.Release(Player));
        lifts.Advance(101);
        Assert.Equal((0, CurrentInteractionState.Idle), (lifts.Moves, lifts.Button(s_platform).Interaction));
        Assert.False(lifts.HasPressed(s_platform, Player));
    }

    /// <summary>A raider whose packets are late still learns that their press worked, when another one pressed the button since.</summary>
    [Fact]
    public void A_finished_press_stays_that_raiders_until_they_press_again()
    {
        LiftStates lifts = Raid();
        Press(lifts, s_platform, 100);
        lifts.Advance(101);
        Assert.True(lifts.Hold(s_platform, Player + 1, 101));
        lifts.Advance(102);
        Assert.Equal((true, true), (lifts.HasPressed(s_platform, Player), lifts.HasPressed(s_platform, Player + 1)));

        lifts.Advance(103);
        Assert.True(lifts.Hold(s_platform, Player, 103));
        Assert.Equal((false, true), (lifts.HasPressed(s_platform, Player), lifts.HasPressed(s_platform, Player + 1)));
    }

    [Fact]
    public void Lifts_are_found_by_level_and_actor()
    {
        LiftStates lifts = LiftStates.Of(s_lifts, [Layer])!;
        Assert.Equal(0, lifts.Find(Cell, "Lift_1"));
        Assert.Equal(1, lifts.Find(Cell, "Lift_2"));
        Assert.Null(lifts.Find(Cell, "Missing"));
        Assert.Null(lifts.Find("/Game/Map/Other", "Lift_1"));
    }

    /// <summary>Both buttons are parts of one actor, so only the names of their components tell them apart.</summary>
    [Fact]
    public void The_two_buttons_of_a_lift_have_ids_of_their_own()
    {
        ReplicationContext replication = new(GameReplication.Catalog, [KnownEnums.NetRole, MovableLiftClasses.StateEnum], new Dictionary<ulong, string>());
        MapData without = new SyntheticGameData().Build().Maps[0];
        Assert.Null(LiftCatalog.Of(replication, new MapPaths(without), without));

        MapData map = new SyntheticGameData().WithMap(content => content with { Lifts = s_lifts }).Build().Maps[0];
        LiftCatalog catalog = LiftCatalog.Of(replication, new MapPaths(map), map)!;
        LiftButtonId[] buttons = [s_platform, s_base, new(1, false), new(1, true)];
        Assert.Equal(buttons.Length, buttons.Select(catalog.Interaction).Distinct().Count());
        Assert.All(buttons, button => Assert.Equal(button, catalog.Find(catalog.Interaction(button))));
        Assert.Null(catalog.Find(0));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_timestamps_do_not_wedge_lift_buttons_or_motion(double badTime)
    {
        LiftStates lifts = Raid();
        Assert.False(lifts.Hold(s_platform, Player, badTime));
        Assert.Equal(CurrentInteractionState.Idle, lifts.Button(s_platform).Interaction);
        lifts.Advance(badTime);
        Assert.True(lifts.IsLowered(0));

        Assert.True(lifts.Hold(s_platform, Player, 10));
        lifts.Advance(badTime);
        Assert.Equal(CurrentInteractionState.Ongoing, lifts.Button(s_platform).Interaction);
        lifts.Advance(10.5);
        Assert.Equal(MovablePlatformState.MovingToEnd, lifts.Get(0).Platform.State);
    }

    private static LiftStates Raid() => LiftStates.Of(s_lifts, [])!;

    private static (CurrentInteractionState OnPlatform, CurrentInteractionState AtBase) Buttons(LiftStates lifts) =>
        (lifts.Button(s_platform).Interaction, lifts.Button(s_base).Interaction);

    // Presses a button so that the press is over at this time.
    private static void Press(LiftStates lifts, LiftButtonId button, double at)
    {
        Assert.True(lifts.Hold(button, Player, at - 0.5));
        lifts.Advance(at);
    }

    private static MovableLift Lift(string actor, MovablePlatformState start, string? dataLayer = null)
    {
        LiftButton button = new(default, default, new BunkerInteraction(StandardInteractionType.Press, 0, 0.5, null), true);
        return new MovableLift(Cell, actor, dataLayer, start, 10, button, button);
    }
}
