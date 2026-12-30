using Ares.Common.Game;
using Ares.Common.Game.Enemies;
using Ares.Common.Game.Raids;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;

namespace Ares.Raid.Tests.World;

/// <summary>The raid-wide states of the MultiProbe extraction points, on made-up points with round times.</summary>
public sealed class MultiProbeStatesTests
{
    private const double Pressed = 100;

    // The press takes 0.5 s, the capsule waits 6 s and comes down for 30 s.
    private const double Ready = Pressed + 36.5;

    private const long First = 42;
    private const long Second = 43;

    private static readonly MultiProbeModel s_model = SyntheticMultiProbes.Model;

    [Fact]
    public void A_call_brings_a_capsule_down_to_one_of_the_consoles_landing_spots()
    {
        MultiProbeStates states = States();
        Assert.Equal((ExtractionState.Closed, CurrentInteractionState.Idle), (states.Get(0).State, states.Get(0).Summon));
        Assert.True(states.Call(0, Pressed));
        Assert.False(states.Call(0, Pressed + 0.1));
        Assert.Equal(CurrentInteractionState.Ongoing, states.Get(0).Summon);
        Assert.Null(states.Capsule(0, 0));

        states.Advance(Pressed + 1);
        MultiProbeCapsule capsule = Current(states);
        Assert.Contains(capsule.Spot, SyntheticMultiProbes.Points[0].LandingSpots);
        Assert.Equal((MultiProbeCapsuleState.Arriving, Ready, false), (capsule.State, capsule.Timestamp, capsule.Usable));
        Assert.Equal((ExtractionState.Arriving, Pressed + 0.5, capsule.Number, DialogueLocation.East),
            (states.Get(0).State, states.Get(0).ChangedAt, states.Get(0).Capsule, states.Get(0).Direction));
        Assert.Equal(CurrentInteractionState.Disabled, capsule.Enter(0));
        Assert.False(states.Enter(capsule.Number, 0, First, Ready - 0.1));
        Assert.Equal(ExtractionState.Closed, states.Get(1).State);

        states.Advance(Ready + 3);
        Assert.Equal((ExtractionState.Ready, Ready, true), (states.Get(0).State, states.Get(0).ChangedAt, states.Get(0).CanExtract));
        Assert.Equal(new ExtractionTimer(Ready, s_model.OpenSeconds), states.Get(0).Timer);
        Assert.Equal((true, CurrentInteractionState.Idle), (Current(states).Usable, Current(states).Enter(2)));
        Assert.Equal((CurrentInteractionState.Disabled, CurrentInteractionState.Disabled), (Current(states).Abort(0), Current(states).Reenter(0)));
    }

    [Fact]
    public void A_capsule_touches_down_once_before_its_pods_can_be_used()
    {
        MultiProbeModel model = s_model with { ArrivalSeconds = MultiProbeDefaults.TouchdownSeconds + 1 };
        MultiProbeStates states = new(model, SyntheticMultiProbes.Points, 1, _ => []);
        Assert.True(states.Call(0, Pressed));
        states.Advance(Ready - 0.01);
        Assert.False(states.TryTakeTouchdown(out _));

        states.Advance(Ready);
        Assert.True(states.TryTakeTouchdown(out MultiProbeCapsule? capsule));
        Assert.Equal((Ready + 1, false), (capsule.Timestamp, capsule.Usable));
        states.Advance(Ready + 1);
        Assert.True(Current(states).Usable);
        Assert.False(states.TryTakeTouchdown(out _));
    }

    [Fact]
    public void A_capsule_nobody_enters_warns_and_leaves_at_its_time_and_the_console_can_call_again()
    {
        MultiProbeStates states = Landed();
        double leaves = Ready + s_model.OpenSeconds;
        states.Advance(leaves - s_model.WarningSeconds - 0.1);
        Assert.Equal(MultiProbeCapsuleState.Arriving, Current(states).State);
        states.Advance(leaves - 0.1);
        Assert.Equal((MultiProbeCapsuleState.Warning, leaves - s_model.WarningSeconds), (Current(states).State, Current(states).Timestamp));

        states.Advance(leaves);
        MultiProbeCapsule leaving = Current(states);
        Assert.Equal((MultiProbeCapsuleState.Departing, leaves + s_model.DepartureSeconds, false), (leaving.State, leaving.Timestamp, leaving.Usable));
        Assert.Equal((ExtractionState.Closing, leaves), (states.Get(0).State, states.Get(0).ChangedAt));
        Assert.False(states.Call(0, leaves + 1));

        // The console is free while the capsule still flies away, and the next one lands elsewhere.
        double free = leaves + s_model.ExtractionDelaySeconds;
        states.Advance(free);
        Assert.Equal((ExtractionState.Closed, free, null), (states.Get(0).State, states.Get(0).ChangedAt, states.Get(0).Capsule));
        Assert.True(states.Call(0, free));
        states.Advance(free + 1);
        Assert.Equal(leaving, states.Find(leaving.Number));
        Assert.NotEqual(leaving.Number, Current(states).Number);
        Assert.NotEqual(leaving.Spot, Current(states).Spot);

        states.Advance(leaving.Timestamp);
        Assert.Null(states.Find(leaving.Number));
        Assert.NotNull(states.Capsule(0, 1));
    }

    [Fact]
    public void A_player_in_a_pod_brings_the_departure_forward_and_leaves_with_the_capsule()
    {
        MultiProbeStates states = Landed();
        int capsule = Current(states).Number;
        Assert.True(states.Enter(capsule, 1, First, Ready + 10));
        Assert.False(states.Enter(capsule, 1, Second, Ready + 10.1));
        Assert.False(states.Enter(capsule, 0, First, Ready + 10.1));
        Assert.Equal((CurrentInteractionState.Ongoing, MultiProbePodPhase.Aligning), (Current(states).Enter(1), Current(states).Pods[1].Phase));
        states.Advance(Ready + 11);
        Assert.Equal(MultiProbePodPhase.Holding, Current(states).Pods[1].Phase);

        const double Entered = Ready + 16;
        states.Advance(Entered);
        Assert.Equal(new MultiProbePod(MultiProbePodPhase.Boarding, Entered, First, MultiProbeDoorAnimation.EnterCycle), Current(states).Pods[1]);
        Assert.Equal((1, CurrentInteractionState.SuccessDisabled), (Current(states).Engaged, Current(states).Enter(1)));
        double leaves = Entered + s_model.EarlyDepartureSeconds;
        Assert.Equal(leaves, states.Get(0).DepartsAt);
        Assert.False(states.Leaving(First));

        states.Advance(leaves);
        Assert.Equal(ExtractionState.Closing, states.Get(0).State);
        Assert.True(states.Leaving(First));
        Assert.Null(states.Departure(First));
        states.Advance(leaves + s_model.ExtractionDelaySeconds);
        Assert.Equal(new MultiProbeDeparture(0, leaves + s_model.ExtractionDelaySeconds), states.Departure(First));
        Assert.Null(states.Departure(Second));
    }

    [Fact]
    public void A_player_gets_out_after_a_while_and_another_one_gets_into_the_open_pod()
    {
        MultiProbeStates states = Landed(player => player == Second);
        int capsule = Current(states).Number;
        states.Enter(capsule, 0, First, Ready);
        const double Entered = Ready + 6;
        Assert.False(states.Abort(First, Entered + s_model.AbortDelaySeconds - 0.1));
        double allowed = Entered + s_model.AbortDelaySeconds;
        states.Advance(allowed);
        Assert.Equal(CurrentInteractionState.Idle, Current(states).Abort(0));
        Assert.False(states.Abort(Second, allowed));
        Assert.True(states.Abort(First, allowed));
        Assert.Equal((CurrentInteractionState.Ongoing, 1), (Current(states).Abort(0), Current(states).Engaged));

        double outside = allowed + 0.25;
        states.Advance(outside);
        Assert.Equal(new MultiProbePod(MultiProbePodPhase.Opening, outside, null, MultiProbeDoorAnimation.HoldOpen), Current(states).Pods[0]);
        Assert.Equal((0, null), (Current(states).Engaged, states.PodOf(First)));
        Assert.False(states.Enter(capsule, 0, Second, outside + 1));

        double open = outside + s_model.ReenterDelaySeconds;
        states.Advance(open);
        Assert.Equal((CurrentInteractionState.Idle, CurrentInteractionState.SuccessDisabled), (Current(states).Reenter(0), Current(states).Enter(0)));
        Assert.True(states.Enter(capsule, 0, Second, open));
        states.Advance(open + 0.1);
        Assert.Equal(new MultiProbePod(MultiProbePodPhase.Boarding, open + 0.1, Second, MultiProbeDoorAnimation.CloseFromOpenDbno), Current(states).Pods[0]);
    }

    [Fact]
    public void The_use_of_a_pod_puts_the_departure_off_but_not_for_ever()
    {
        // The second player starts to get in a second before the capsule is due, and is in 6 seconds later.
        MultiProbeStates states = Landed();
        int capsule = Current(states).Number;
        states.Enter(capsule, 0, First, Ready);
        double due = Ready + 6 + s_model.EarlyDepartureSeconds;
        states.Enter(capsule, 1, Second, due - 1);
        states.Advance(due + 5);
        Assert.Equal((ExtractionState.Ready, 2), (states.Get(0).State, Current(states).Engaged));
        states.Advance(due + 5 + s_model.GraceSeconds - 0.1);
        Assert.Equal(ExtractionState.Ready, states.Get(0).State);
        states.Advance(due + 5 + s_model.GraceSeconds);
        Assert.Equal((ExtractionState.Closing, due + 5 + s_model.GraceSeconds), (states.Get(0).State, states.Get(0).ChangedAt));

        // Whoever still gets in at the latest departure stays behind.
        states = Landed();
        capsule = Current(states).Number;
        states.Enter(capsule, 0, First, Ready);
        for (double at = due - 1; at < due + s_model.MaxGraceSeconds; at += 3)
        {
            states.StopEntering(Second, at);
            Assert.True(states.Enter(capsule, 1, Second, at));
        }

        states.Advance(due + s_model.MaxGraceSeconds);
        Assert.Equal((ExtractionState.Closing, due + s_model.MaxGraceSeconds), (states.Get(0).State, states.Get(0).ChangedAt));
        Assert.Null(states.PodOf(Second));
        states.Advance(due + s_model.MaxGraceSeconds + s_model.ExtractionDelaySeconds);
        Assert.NotNull(states.Departure(First));
        Assert.Null(states.Departure(Second));
    }

    [Fact]
    public void A_pod_is_free_again_when_its_player_stops_dies_or_is_gone()
    {
        MultiProbeStates states = Landed();
        int capsule = Current(states).Number;
        states.Enter(capsule, 0, First, Ready);
        Assert.True(states.StopEntering(First, Ready + 2));
        Assert.False(states.StopEntering(First, Ready + 2));
        Assert.Equal((CurrentInteractionState.Idle, MultiProbeDoorAnimation.None), (Current(states).Enter(0), Current(states).Pods[0].Door));

        states.Enter(capsule, 0, First, Ready + 3);
        states.Vacate(First, Ready + 10);
        Assert.Equal((MultiProbePodPhase.Opening, MultiProbeDoorAnimation.HoldOpen), (Current(states).Pods[0].Phase, Current(states).Pods[0].Door));

        // Once the capsule leaves, its doors stay shut; the player who is gone is not extracted.
        states.Enter(capsule, 1, Second, Ready + 12);
        states.Advance(Ready + 18 + s_model.GraceSeconds);
        Assert.Equal(ExtractionState.Closing, states.Get(0).State);
        states.Vacate(Second, states.Get(0).ChangedAt + 9);
        Assert.False(states.Leaving(Second));
        states.Advance(states.Get(0).ChangedAt + s_model.ExtractionDelaySeconds);
        Assert.Null(states.Departure(Second));
    }

    [Fact]
    public void A_capsule_takes_the_players_on_its_outside_too()
    {
        MultiProbeCapsule? asked = null;
        MultiProbeStates states = new(s_model, SyntheticMultiProbes.Points, 7, capsule =>
        {
            asked = capsule;
            return [Second];
        });
        states.Call(1, Pressed);
        double extracted = Ready + s_model.OpenSeconds + s_model.ExtractionDelaySeconds;
        states.Advance(extracted - 0.1);
        Assert.Null(asked);
        states.Advance(extracted);
        Assert.Equal("Spot_5", asked?.Spot.Actor);
        Assert.Equal(new MultiProbeDeparture(1, extracted), states.Departure(Second));
    }

    [Fact]
    public void A_shut_down_console_still_sends_off_the_capsule_it_called()
    {
        MultiProbeStates states = Landed();
        Assert.False(states.Over);
        states.ShutDown(Ready + 1, Ready + 1000);
        Assert.Equal((ExtractionState.Ready, ExtractionState.Disabled), (states.Get(0).State, states.Get(1).State));
        Assert.False(states.Call(1, Ready + 2));
        Assert.True(states.Enter(Current(states).Number, 0, First, Ready + 2));

        double extracted = Ready + 8 + s_model.EarlyDepartureSeconds + s_model.ExtractionDelaySeconds;
        states.Advance(extracted - 0.1);
        Assert.False(states.Over);
        states.Advance(extracted);
        Assert.True(states.Over);
        Assert.Equal(CurrentInteractionState.Disabled, states.Get(0).Summon);
        Assert.NotNull(states.Departure(First));
    }

    [Theory]
    [InlineData(-30)]
    [InlineData(1)]
    public void A_capsule_of_a_shut_down_console_has_taken_its_players_when_the_raid_ends(double shutAfterLanding)
    {
        const double RaidEnds = Ready + 100;
        double latest = RaidEnds - s_model.ExtractionDelaySeconds;
        MultiProbeStates states = States();
        states.Call(0, Pressed);
        states.ShutDown(Ready + shutAfterLanding, RaidEnds);
        states.Advance(Ready + 2);
        Assert.Equal(latest, states.Get(0).DepartsAt);

        // One player is in and another gets in when it is due: it doesn't wait for them.
        int capsule = Current(states).Number;
        states.Enter(capsule, 0, First, latest - 7);
        states.Enter(capsule, 1, Second, latest - 1);
        states.ShutDown(latest - 0.5, RaidEnds + 50);
        states.Advance(latest);
        Assert.Equal((ExtractionState.Closing, latest), (states.Get(0).State, states.Get(0).ChangedAt));
        Assert.Equal((true, false), (states.Leaving(First), states.Leaving(Second)));
        states.Advance(RaidEnds);
        Assert.NotNull(states.Departure(First));
        Assert.True(states.Over);
    }

    [Fact]
    public void The_points_shut_down_when_the_time_players_see_is_over_and_end_the_raid()
    {
        MultiProbeStates states = States();
        RaidTimer timer = new(new RoundConfiguration("Round", "/Game/Synthetic/Round", "Round", 1, false, new GameplayTagQuery([], []), new GameplayTagQuery([], []), [], []));
        ExtractionPointShutdowns shutdowns = new([], new ExtractionStates([], RaidSettings.Default), timer, 900, 1, states);
        shutdowns.Advance(0.1, 500);
        Assert.False(shutdowns.Over);
        Assert.Null(shutdowns.OverFor(500));
        shutdowns.Advance(0, 501);
        Assert.True(shutdowns.Over);
        Assert.Equal(3, shutdowns.OverFor(504));
        Assert.Empty(shutdowns.All);
    }

    [Fact]
    public void A_capsule_is_loud_while_it_comes_down_and_for_a_while_after_it_lifts_off()
    {
        ExtractionCapsuleRules rules = new(PodProtection: true, Noise: true, DepartureNoiseSeconds: 10);
        MultiProbeStates states = States();
        states.Call(0, Pressed);
        double leaves = Ready + s_model.OpenSeconds;
        Assert.Equal(ArcWorldNoise.ElevatorCall, Heard(Pressed + 1));
        Assert.Equal(ArcWorldNoise.ElevatorCall, Heard(Ready - 0.1));
        Assert.Null(Heard(Ready));
        Assert.Null(Heard(leaves - 0.1));
        Assert.Equal(ArcWorldNoise.ElevatorDeparture, Heard(leaves));
        Assert.Equal(ArcWorldNoise.ElevatorDeparture, Heard(leaves + 9.9));
        Assert.Null(Heard(leaves + 10));
        Assert.Null(states.Capsule(0, 0)!.Noise(rules with { Noise = false }, s_model, leaves));
        return;

        ArcWorldNoise? Heard(double at)
        {
            states.Advance(at);
            return states.Capsule(0, 0)!.Noise(rules, s_model, at);
        }
    }

    [Fact]
    public void A_character_in_a_pod_faces_the_capsule_and_tilts_with_it()
    {
        MultiProbeStates states = Landed();
        MultiProbeCapsule capsule = Current(states);
        Assert.True(states.Enter(capsule.Number, 1, First, Ready));
        double seated = s_model.Enter.EndsAt(Ready);
        Assert.Null(states.Seat(First, seated - 0.1));
        states.Advance(seated);

        // The capsule stands turned as its landing spot, and the second pod faces ahead.
        Rotator stands = Turned(seated);
        Assert.Equal((0, ArcHoverMath.NormalizeAxis(capsule.Spot.Rotation.Yaw), 0), (stands.Pitch, stands.Yaw, stands.Roll));
        Assert.Null(states.Seat(Second, seated));

        double leaves = states.Get(0).DepartsAt;
        states.Advance(leaves + 5);
        Assert.Equal(MultiProbeCapsuleState.Departing, Current(states).State);
        Rotator flies = Turned(leaves + 5);
        Assert.Equal(30, flies.Roll, 6);
        Assert.Equal(stands.Yaw, flies.Yaw, 6);
        return;

        Rotator Turned(double at)
        {
            Rotator turned = ArcHoverMath.ToRotator(Assert.NotNull(states.Seat(First, at)));
            return new Rotator(Math.Round(turned.Pitch, 6), Math.Round(turned.Yaw, 6), Math.Round(turned.Roll, 6));
        }
    }

    [Fact]
    public void The_landing_spots_are_drawn_for_each_raid()
    {
        Assert.Equal(Spot(5), Spot(5));
        Assert.True(Enumerable.Range(0, 20).Select(Spot).Distinct().Count() > 1);
        return;

        static string Spot(int seed)
        {
            MultiProbeStates states = new(s_model, SyntheticMultiProbes.Points, seed, _ => []);
            states.Call(0, Pressed);
            states.Advance(Ready);
            return Current(states).Spot.Actor;
        }
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_timestamps_do_not_wedge_console_or_pods(double badTime)
    {
        MultiProbeStates states = States();
        Assert.False(states.Call(0, badTime));
        Assert.Null(states.Get(0).PressedAt);
        states.ShutDown(badTime, 1000);
        states.ShutDown(0, badTime);
        Assert.Equal(ExtractionState.Closed, states.Get(0).State);
        states.Advance(badTime);

        Assert.True(states.Call(0, Pressed));
        states.Advance(Ready);
        int number = Current(states).Number;
        Assert.False(states.Enter(number, 0, First, badTime));
        Assert.Null(states.PodOf(First));
        Assert.True(states.Enter(number, 0, First, Ready + 1));
        Assert.False(states.StopEntering(First, badTime));
        Assert.False(states.Abort(First, badTime));
        states.Vacate(First, badTime);
        Assert.NotNull(states.PodOf(First));
    }

    private static MultiProbeStates States(Func<long, bool>? downed = null) => new(s_model, SyntheticMultiProbes.Points, 7, _ => []) { Downed = downed ?? (_ => false) };

    // The first console's capsule has just landed.
    private static MultiProbeStates Landed(Func<long, bool>? downed = null)
    {
        MultiProbeStates states = States(downed);
        states.Call(0, Pressed);
        states.Advance(Ready);
        return states;
    }

    private static MultiProbeCapsule Current(MultiProbeStates states) => states.Find(states.Get(0).Capsule!.Value)!;
}
