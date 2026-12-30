using Ares.Raid.World.Actors;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>What metro stations and airshafts do that elevators do not: two call buttons and a train's arrival, and a fan's clock.</summary>
public sealed class ExtractionKindTests
{
    private const double Pressed = 100;

    private static readonly ExtractionFan s_fan = new(BrakeDelaySeconds: 34, StartSeconds: 6, TurnSeconds: 0.5, StopSeconds: 14);

    // Without an alignment or a hold, a press has run at once.
    private static ExtractionButton CallButton => TestGameData.Elevator.Buttons[TestGameData.CallButton] with { AlignmentSeconds = 0 };

    private static ExtractionPointModel Metro => TestGameData.Elevator with
    {
        Kind = ExtractionPointKind.Metro,
        ArrivalSeconds = TestGameData.Raid.Settings.ExtractionReadySeconds + 10,
        Settings = TestGameData.Elevator.Settings with { SummonHoldSeconds = 0 },
        Buttons = [CallButton, CallButton, .. TestGameData.Elevator.Buttons.Where(button => button.Role != ExtractionButtonRole.Summon)],
    };

    private static ExtractionPointModel Airshaft => TestGameData.Elevator with
    {
        Kind = ExtractionPointKind.FanVertical,
        Fan = s_fan,
        Settings = TestGameData.Elevator.Settings with { SummonHoldSeconds = 0 },
        Buttons = [CallButton, .. TestGameData.Elevator.Buttons.Where(button => button.Role != ExtractionButtonRole.Summon)],
    };

    [Fact]
    public void Either_call_button_calls_the_train_and_only_the_pressed_one_runs()
    {
        ExtractionStates states = States(Metro);
        Assert.Equal(new ExtractionCall(1, 42, Pressed), states.Call(0, 1, 42, Pressed));
        Assert.Null(states.Call(0, 0, 43, Pressed));
        Assert.Equal((CurrentInteractionState.Idle, CurrentInteractionState.Ongoing), Calls(states));

        states.Advance(Pressed + 1);
        Assert.Equal(ExtractionState.Arriving, states.Get(0).State);
        Assert.Equal((CurrentInteractionState.Disabled, CurrentInteractionState.SuccessDisabled), Calls(states));
    }

    [Fact]
    public void A_train_opens_its_doors_only_once_it_has_stopped()
    {
        ExtractionPointModel metro = Metro;
        ExtractionStates states = States(metro);
        states.Call(0, 0, 42, Pressed);
        states.Advance(Pressed + metro.ArrivalSeconds - 0.1);
        Assert.Equal(ExtractionState.Arriving, states.Get(0).State);
        states.Advance(Pressed + metro.ArrivalSeconds);
        Assert.Equal((ExtractionState.Ready, Pressed + metro.ArrivalSeconds), (states.Get(0).State, states.Get(0).ChangedAt!.Value));

        // A train that comes sooner than the settings' ready time waits for it.
        ExtractionStates early = States(metro with { ArrivalSeconds = 1 });
        early.Call(0, 0, 42, Pressed);
        early.Advance(Pressed + 2);
        Assert.Equal(ExtractionState.Arriving, early.Get(0).State);
        early.Advance(Pressed + TestGameData.Raid.Settings.ExtractionReadySeconds);
        Assert.Equal(ExtractionState.Ready, early.Get(0).State);
    }

    [Fact]
    public void A_metro_barrier_is_a_door_only_while_it_is_down()
    {
        DoorStates doors = new([new DoorPlacement("/Game/Map", "Barrier") { MetroTag = "Eastern" }], []);
        Assert.False(doors.Press(0, Pressed));
        Assert.Equal(CurrentInteractionState.Disabled, doors.Buttons(0).OpenClose);

        int revision = doors.Get(0).Revision;
        doors.SetRaised(0, raised: true);
        Assert.Equal(revision, doors.Get(0).Revision);
        doors.SetRaised(0, raised: false);
        Assert.NotEqual(revision, doors.Get(0).Revision);
        Assert.Equal(CurrentInteractionState.Idle, doors.Buttons(0).OpenClose);
        Assert.True(doors.Press(0, Pressed));
    }

    [Fact]
    public void A_fan_finishes_its_turn_after_the_call_and_starts_again_when_the_airshaft_closes()
    {
        ExtractionStates states = States(Airshaft);
        Assert.Equal(0, states.Get(0).FanSyncedAt);

        // The brakes engage 34 seconds after the call, 0.3 seconds into a turn that started at 134.
        states.Call(0, 0, 42, Pressed + 0.3);
        states.Advance(Pressed + 1);
        Assert.Equal(Pressed + s_fan.BrakeDelaySeconds, states.Get(0).FanSyncedAt, 6);

        double closing = Pressed + 0.3 + TestGameData.Raid.Settings.ExtractionReadySeconds + TestGameData.Raid.Settings.ExtractionSeconds;
        states.Advance(closing - 0.1);
        Assert.Equal(ExtractionState.Ready, states.Get(0).State);
        states.Advance(closing);
        Assert.Equal((ExtractionState.Closing, closing), (states.Get(0).State, states.Get(0).FanSyncedAt));
    }

    [Fact]
    public void The_fan_of_an_airshaft_that_shuts_down_stops_in_the_turn_it_is_in()
    {
        ExtractionStates states = States(Airshaft);
        states.ShutDown(0, 900.2);
        Assert.Equal((ExtractionState.Disabled, 900.0), (states.Get(0).State, Math.Round(states.Get(0).FanSyncedAt, 6)));

        // While it still speeds up there is no turn yet.
        Assert.Equal(103, AirshaftFan.TurnAt(s_fan, startedAt: 100, at: 103));
        Assert.Equal(106.5, AirshaftFan.TurnAt(s_fan, startedAt: 100, at: 106.9), 6);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Fan_clock_guards_non_finite_times_and_invalid_turn_period(double badValue)
    {
        Assert.Equal(0, AirshaftFan.LastTurn(s_fan, badValue, 100));
        Assert.Equal(0, AirshaftFan.LastTurn(s_fan, 100, badValue));
        Assert.Equal(106.9, AirshaftFan.TurnAt(s_fan, badValue, 106.9));
        Assert.Equal(0, AirshaftFan.TurnAt(s_fan, 100, badValue));

        ExtractionFan badTurn = s_fan with { TurnSeconds = 0 };
        Assert.Equal(106.9, AirshaftFan.TurnAt(badTurn, 100, 106.9));
        ExtractionFan nonFiniteTurn = s_fan with { TurnSeconds = badValue };
        Assert.Equal(106.9, AirshaftFan.TurnAt(nonFiniteTurn, 100, 106.9));
    }

    private static ExtractionStates States(ExtractionPointModel model) => new(TestGameData.ExtractionPoints(model, 1), TestGameData.Raid.Settings);

    private static (CurrentInteractionState First, CurrentInteractionState Second) Calls(ExtractionStates states) => (states.Buttons(0)[0], states.Buttons(0)[1]);
}
