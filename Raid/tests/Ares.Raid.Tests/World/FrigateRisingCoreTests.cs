using Ares.Common.Maps;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>The core of a made-up Frigate that raiders raise with all of its controls at once.</summary>
public sealed class FrigateRisingCoreTests
{
    private const string Rising = "Rising";
    private const string Gate = "Gate";
    private const double Completion = 4;
    private const double Cancellation = 2;
    private const double Buffer = 1;
    private const double RiseSeconds = 20;
    private const double Height = 1250;

    // Its two shields among all of them, and its state.
    private const int Upper = 3;
    private const int Lower = 4;
    private const int RisingState = 7;

    // From all controls in hand to the rise.
    private const double Ready = Completion + Buffer;

    private const long Player = 42;

    private static readonly BunkerInteraction s_control = new(StandardInteractionType.Continuous, 0, 0.5, null);

    // The relay of the ship the other tests are about needs this core as well, and powers a gate.
    private static FrigateDevices Design { get; } = FrigateDeviceStatesTests.Design with
    {
        States = [.. FrigateDeviceStatesTests.Design.States, Rising, "Shield_3", "Shield_4"],
        Shields =
        [
            .. FrigateDeviceStatesTests.Design.Shields,
            new FrigateShield("Shield_3", new Vector3D(0, 0, -2000), FrigateDeviceStatesTests.Health, 250, null, []),
            new FrigateShield("Shield_4", new Vector3D(0, 0, -2250), FrigateDeviceStatesTests.Health, 250, null, []),
        ],
        Relay = new FrigateRelay("Relay", 3, [Gate]),
        RisingCore = new FrigateRisingCore(Rising,
            [new FrigateControl("A", s_control, new Vector3D(0, 1000, 0)), new FrigateControl("B", s_control, new Vector3D(0, 2000, 0)), new FrigateControl("C", s_control, new Vector3D(0, 3000, 0))],
            Completion, Cancellation, Buffer, new Vector3D(0, 0, Height), RiseSeconds, ["Shield_3", "Shield_4"], ["Relay"]),
    };

    [Theory]
    [InlineData(false, false, 0, 0, 0b0000_0000)]
    [InlineData(false, false, 0b101, 0.5, 0b1001_0100)]
    [InlineData(true, false, 0, 1, 0b1110_0001)]
    [InlineData(true, true, 0, 1, 0b1110_0011)]
    public void Its_state_tells_who_holds_on_how_far_they_are_and_what_became_of_it(bool raised, bool isOut, int controls, double progress, int state) =>
        Assert.Equal(state, FrigateDeviceState.RisingCore(raised, isOut, controls, progress));

    [Fact]
    public void All_controls_held_long_enough_raise_it()
    {
        FrigateDeviceStates states = Landed();
        FrigateRisingCoreState core = states.RisingCore!;
        Hold(states, 0, 1, 2);
        Pass(states, 0, Completion);
        Assert.Equal((1.0, null), (Math.Round(core.Progress, 6), core.RaisedAt));
        Assert.Equal(FrigateDeviceState.RisingCore(false, false, 0b111, 1), states.States[RisingState]);

        Pass(states, Completion, Ready + 0.1);
        Assert.NotNull(core.RaisedAt);
        Assert.False(core.Holds(0, Player));
        Assert.False(states.TryRaise(0, Player, Ready));
        Assert.Equal(FrigateDeviceState.RisingCore(true, false, 0, 1), states.States[RisingState]);
    }

    /// <summary>What the server does while some are missing is a guess: it comes as far as their part of all.</summary>
    [Fact]
    public void Too_few_raiders_never_raise_it()
    {
        FrigateDeviceStates states = Landed();
        FrigateRisingCoreState core = states.RisingCore!;
        Hold(states, 0, 1);
        Pass(states, 0, 60);
        Assert.Equal(2.0 / 3, core.Progress, 1e-6);
        Assert.Null(core.RaisedAt);

        states.Release(Player + 1);
        Pass(states, 60, 70);
        Assert.Equal(1.0 / 3, core.Progress, 1e-6);
        states.Release(Player);
        Pass(states, 70, 70 + (Cancellation / 6));
        Assert.Equal(1.0 / 6, core.Progress, 0.06);
        Pass(states, 71, 80);
        Assert.Equal((0.0, (byte)0), (core.Progress, states.States[RisingState]));
    }

    [Fact]
    public void A_control_takes_one_raider_who_counts_once_they_have_it_in_hand()
    {
        FrigateDeviceStates states = Untouched();
        Assert.False(states.ControlFree(0));
        Assert.False(states.TryRaise(0, Player, 0));
        states.Advance(0);
        Assert.True(states.ControlFree(0));
        Assert.True(states.TryRaise(0, Player, 1));
        Assert.False(states.ControlFree(0));
        Assert.False(states.TryRaise(0, Player + 1, 1));
        states.Advance(0.9);
        Assert.Equal(0, states.RisingCore!.Held);
        states.Advance(1);
        Assert.Equal(0b001, states.RisingCore.Held);
    }

    [Fact]
    public void An_operator_can_stand_in_for_the_raiders_that_are_missing()
    {
        FrigateDeviceStates states = Landed();
        FrigateRisingCoreState core = states.RisingCore!;
        core.OperatorHelps = true;
        Pass(states, 0, 10);
        Assert.Equal((0, 0.0), (core.Held, core.Progress));
        Hold(states, 1);
        Pass(states, 10, 10 + Ready + 0.1);
        Assert.NotNull(core.RaisedAt);
    }

    [Fact]
    public void Its_shields_and_their_bodies_go_up_with_it()
    {
        FrigateDeviceStates states = Landed();
        double lowered = states.Cylinders[Upper].Z;
        double still = states.Cylinders[0].Z;
        Assert.Equal((true, false, true), (Stands(Rising, DoorPartKind.LoweredLift), Stands(Rising, DoorPartKind.RaisedLift), Stands("Shield_3", DoorPartKind.Breakable)));
        Raise(states);
        double raised = states.RisingCore!.RaisedAt!.Value;
        _ = ((IArrivalParts)states).TakeGone();

        states.Advance(raised + (RiseSeconds / 2));
        Assert.Equal(lowered + (Height / 2), states.Cylinders[Upper].Z, 1e-6);
        Assert.Equal(Height / 2, states.StillToRise(Upper).Z, 1e-6);
        Assert.Equal(default, states.StillToRise(0));
        Assert.Equal((false, false, false), (Stands(Rising, DoorPartKind.LoweredLift), Stands(Rising, DoorPartKind.RaisedLift), Stands("Shield_3", DoorPartKind.Breakable)));
        Assert.False(Stands(FrigateDeviceMembers.RaisedShield("Shield_3"), DoorPartKind.Breakable));

        states.Advance(raised + RiseSeconds);
        states.Advance(raised + RiseSeconds + 60);
        Assert.Equal((lowered + Height, still), (Math.Round(states.Cylinders[Upper].Z, 6), states.Cylinders[0].Z));
        Assert.Equal(default, states.StillToRise(Upper));
        Assert.Equal((false, true), (Stands(Rising, DoorPartKind.LoweredLift), Stands(Rising, DoorPartKind.RaisedLift)));
        Assert.Equal((false, true, true, false), (Stands("Shield_3", DoorPartKind.Breakable), Stands(FrigateDeviceMembers.RaisedShield("Shield_3"), DoorPartKind.Breakable),
            Stands(FrigateDeviceMembers.RaisedShield("Shield_3"), DoorPartKind.ClosedLeaf), Stands(FrigateDeviceMembers.RaisedShield("Shield_3"), DoorPartKind.OpenLeaf)));

        // What goes away from now on is up there.
        Assert.True(states.Hurt(Upper, 1000, 100));
        int part = ((IArrivalParts)states).Find(FrigateDeviceMembers.RaisedShield("Shield_3"))!.Value;
        Assert.Equal([(part, DoorPartKind.Breakable), (part, DoorPartKind.ClosedLeaf)], ((IArrivalParts)states).TakeGone());
        Assert.False(Stands(FrigateDeviceMembers.RaisedShield("Shield_3"), DoorPartKind.Breakable));
        return;

        bool Stands(string actor, DoorPartKind kind) => ((IArrivalParts)states).Stands(((IArrivalParts)states).Find(actor)!.Value, kind);
    }

    [Fact]
    public void The_place_it_leaves_is_free_as_soon_as_it_rises()
    {
        FrigateDeviceStates states = Landed();
        IArrivalParts parts = states;
        Assert.True(states.Hurt(Lower, 1000, 0));
        _ = parts.TakeGone();
        Raise(states);
        Assert.Equal([(parts.Find(Rising)!.Value, DoorPartKind.LoweredLift), (Upper, DoorPartKind.Breakable), (Upper, DoorPartKind.ClosedLeaf)], parts.TakeGone());
    }

    [Fact]
    public void Without_its_shields_it_is_out_and_the_relay_powers_the_gate()
    {
        FrigateDeviceStates states = Landed();
        Assert.True(states.Hurt(0, 1000, 0));
        Assert.True(states.Hurt(1, 1000, 0));
        Assert.True(states.Hurt(2, 1000, 0));
        Raise(states);
        Assert.True(states.Hurt(Upper, 1000, 10));
        Assert.Equal((2, false, false), (states.Activations, states.RisingCore!.Out, states.HasPower(Gate)));
        Assert.True(states.Hurt(Lower, 1000, 10));
        Assert.Equal((3, true, true), (states.Activations, states.RisingCore.Out, states.HasPower(Gate)));
        Assert.Equal(FrigateDeviceState.RisingCore(true, true, 0, 1), states.States[RisingState]);
        states.Advance(1000);
        Assert.Equal(FrigateDeviceState.RisingCore(true, true, 0, 1), states.States[RisingState]);
        Assert.Contains("rising=(held=0 progress=1.00 risen=1.00 out=True)", states.Describe(), StringComparison.Ordinal);
    }

    [Fact]
    public void Three_raiders_at_its_controls_raise_it_and_are_let_go()
    {
        ScriptedRaiders raid = FrigateDeviceTests.Aboard(Design);
        ScriptedPlayer[] raiders = [raid.First, FrigateDeviceTests.Join(raid, 43), FrigateDeviceTests.Join(raid, 44)];
        FrigateDeviceStates devices = raid.First.Raid.Frigate!.Devices!;
        FrigateRisingCoreState core = devices.RisingCore!;
        foreach ((int control, ScriptedPlayer raider) in raiders.Index())
        {
            raid.StandAt(raider, devices.Controls[control]);
            raid.Press(raider, raid.First.Raid.FrigateCatalog!.Controls[control]);
        }

        raid.Run(2);
        Assert.Equal((0b111, true), (core.Held, core.Holds(1, 43)));

        // One lets go with a step, and takes it again.
        raid.Move(raiders[1]);
        raid.Run(1);
        Assert.Equal((0b101, false), (core.Held, core.Holds(1, 43)));
        raid.Press(raiders[1], raid.First.Raid.FrigateCatalog!.Controls[1]);
        raid.Run(Ready + 2);
        Assert.NotNull(core.RaisedAt);
        Assert.StartsWith("ready=3 breached=0 cancelled=1", raiders[1].Channels.FrigateCores, StringComparison.Ordinal);
        Assert.StartsWith("ready=3 breached=0 cancelled=0", raiders[0].Channels.FrigateCores, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_operator_turns_the_stand_in_on_and_off_and_nothing_else_does()
    {
        ScriptedPlayer raider = FrigateDeviceTests.Aboard(Design).First;
        FrigateRisingCoreState core = raider.Raid.Frigate!.Devices!.RisingCore!;
        RaidAdmin admin = AdminCommands.For(raider);
        Assert.False(core.OperatorHelps);
        Assert.Equal(200, (await AdminCommands.Run(admin, "frigate-controls")).StatusCode);
        Assert.True(core.OperatorHelps);
        Assert.Equal(200, (await AdminCommands.Run(admin, "frigate-controls", "off")).StatusCode);
        Assert.False(core.OperatorHelps);

        Assert.Equal(409, (await AdminCommands.Run(AdminCommands.For(FrigateDeviceTests.Aboard().First), "frigate-controls")).StatusCode);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_timestamps_are_ignored(double badTime)
    {
        FrigateDeviceStates states = Landed();
        FrigateRisingCoreState core = states.RisingCore!;
        Assert.False(core.TryHold(0, Player, badTime));
        Assert.True(core.Free(0));

        Hold(states, 0, 1, 2);
        Assert.False(core.Advance(badTime));
        Assert.Equal(0.0, core.Progress);
        Assert.Null(core.RaisedAt);
    }

    // Three raiders at the controls until it rises.
    private static void Raise(FrigateDeviceStates states)
    {
        Hold(states, 0, 1, 2);
        Pass(states, 0, Ready + 0.1);
        Assert.NotNull(states.RisingCore!.RaisedAt);
    }

    private static void Hold(FrigateDeviceStates states, params int[] controls) =>
        Assert.All(controls.Index(), control => Assert.True(states.TryRaise(control.Item, Player + control.Index, 0)));

    private static void Pass(FrigateDeviceStates states, double from, double to)
    {
        for (double now = from; now < to; now += 0.05)
        {
            states.Advance(now);
        }

        states.Advance(to);
    }

    private static FrigateDeviceStates Landed()
    {
        FrigateDeviceStates states = Untouched();
        states.Advance(0);
        return states;
    }

    private static FrigateDeviceStates Untouched() => new(Design, FrigateDeviceStatesTests.Winds, aboard => new Vector3D(1000 - aboard.Y, 2000 + aboard.X, 3000 + aboard.Z));
}
