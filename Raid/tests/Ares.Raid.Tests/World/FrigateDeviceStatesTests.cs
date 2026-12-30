using Ares.Common.Maps;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>What happens to the shields, cores, hatches, exhausts and the relay of a made-up Frigate, and the states clients get of them.</summary>
public sealed class FrigateDeviceStatesTests
{
    internal const double Health = 100;
    private const double HatchDelay = 0.5;
    private const string Hatch = "Hatch";
    private const string SideHatch = "SideHatch";
    private const string Relay = "Relay";

    // Index of each state clients get.
    private const int HatchState = 0;
    private const int FirstShieldState = 1;
    private const int LoneExhaustState = 2;
    private const int SecondShieldState = 3;
    private const int CoreExhaustState = 4;
    private const int ThirdShieldState = 5;
    private const int SideHatchState = 6;

    private const long Player = 42;
    private const long Other = 43;

    // A door that starts closed and without power.
    private static readonly DoorState s_closedDoor = DoorState.Start(false, false, false, false);

    /// <summary>The exhausts its wind comes from; the last has no part in any power.</summary>
    internal static IReadOnlyList<string> Winds { get; } = ["CoreExhaust", "LoneExhaust", "FreeExhaust"];

    /// <summary>
    /// The first core has two shields, of which raiders can breach the first; that one also powers an exhaust of its own. It
    /// opens a hatch, stops another exhaust, and is one of the two the relay needs. The other core has one shield and is the
    /// second. The relay then opens the side hatch.
    /// </summary>
    internal static FrigateDevices Design { get; } = new(
        [Hatch, "Shield_0", "LoneExhaust", "Shield_1", "CoreExhaust", "Shield_2", SideHatch],
        [new FrigateDoorStart("Door_0", s_closedDoor.Pack()), new FrigateDoorStart("Door_1", s_closedDoor.Pack()), new FrigateDoorStart("Door_2", s_closedDoor.Pack())],
        [
            new FrigateShield("Shield_0", new Vector3D(100, 0, 50), Health, 250,
                new FrigateBreach(new BunkerInteraction(StandardInteractionType.Press, 5, 0.5, null), new Vector3D(150, 0, 50)), ["LoneExhaust"]),
            new FrigateShield("Shield_1", new Vector3D(500, 0, 50), Health, 250, null, []),
            new FrigateShield("Shield_2", new Vector3D(2000, 0, 50), Health, 250, null, []),
        ],
        [
            new FrigateCore("Core_0", new Vector3D(300, 0, 50), ["Shield_0", "Shield_1"], [Hatch, Relay], ["CoreExhaust"]),
            new FrigateCore("Core_1", new Vector3D(2000, 0, 50), ["Shield_2"], [Relay], []),
        ],
        [new FrigateHatch(Hatch, HatchDelay), new FrigateHatch(SideHatch, HatchDelay)],
        new FrigateRelay(Relay, 2, [SideHatch]));

    [Fact]
    public void Everything_aboard_is_where_the_ship_stays()
    {
        FrigateDeviceStates states = Untouched();
        Near(new Vector3D(1000, 2100, 3050), states.Cylinders[0]);
        Near(new Vector3D(1000, 2150, 3050), states.Breaches[0]!.Value);
        Near(new Vector3D(1000, 2300, 3050), states.Cores[0]);
        Assert.Null(states.Breaches[1]);
        return;

        static void Near(Vector3D expected, Vector3D actual)
        {
            Assert.Equal(expected.X, actual.X, 1e-6);
            Assert.Equal(expected.Y, actual.Y, 1e-6);
            Assert.Equal(expected.Z, actual.Z, 1e-6);
        }
    }

    [Fact]
    public void Nothing_reacts_before_the_ship_has_come_down()
    {
        FrigateDeviceStates states = Untouched();
        Assert.False(states.Hurt(0, 50, 0));
        Assert.False(states.Breachable(0));
        Assert.False(states.TryBreach(0, Player, 5));
        Assert.Equal((0, Health), (states.Version, states.Shield(0).Health));

        states.Advance(0);
        Assert.True(states.Breachable(0));
        Assert.True(states.Hurt(0, 50, 0));
    }

    [Theory]
    [InlineData(false, false, 0, 0b0000_0000)]
    [InlineData(true, false, 0, 0b0000_0001)]
    [InlineData(false, false, 0.5, 0b1000_0000)]
    [InlineData(true, false, 1.0 / 63, 0b0000_0101)]
    [InlineData(false, true, 1, 0b1111_1110)]
    [InlineData(true, true, 2, 0b1111_1111)]
    public void The_state_of_a_shield_tells_its_breach_its_end_and_its_damage(bool breached, bool destroyed, double damaged, int state) =>
        Assert.Equal(state, FrigateDeviceState.Shield(breached, destroyed, damaged));

    [Fact]
    public void Damage_shows_until_the_shield_is_gone()
    {
        FrigateDeviceStates states = Landed();
        IReadOnlyList<byte> before = states.States;
        Assert.All(before, state => Assert.Equal(0, state));

        Assert.True(states.Hurt(1, 25, 0));
        Assert.Equal(FrigateDeviceState.Shield(false, false, 0.25), states.States[SecondShieldState]);
        Assert.Equal((1, 0), (states.Version, before[SecondShieldState]));
        Assert.False(states.Hurt(1, 0, 0));
        Assert.False(states.Hurt(1, -5, 0));

        Assert.True(states.Hurt(1, 1000, 0));
        Assert.Equal(FrigateDeviceState.Shield(false, true, 1), states.States[SecondShieldState]);
        Assert.False(states.Hurt(1, 10, 0));
        Assert.Equal(2, states.Version);
        Assert.False(states.Out(0));
    }

    [Fact]
    public void A_shield_is_breached_by_one_raider_at_a_time_who_holds_on_to_the_end()
    {
        FrigateDeviceStates states = Landed();
        Assert.False(states.TryBreach(1, Player, 5));
        Assert.True(states.TryBreach(0, Player, 5));
        Assert.True(states.Holds(0, Player));
        Assert.False(states.TryBreach(0, Other, 5));

        // The next one starts anew.
        states.Advance(4);
        states.Release(Player);
        Assert.False(states.Holds(0, Player));
        Assert.True(states.TryBreach(0, Other, 10));
        states.Release(Player);
        states.Advance(9.9);
        Assert.Equal((false, 0), (states.Shield(0).Breached, states.Version));
        states.Advance(10);
        Assert.Equal((true, 1), (states.Shield(0).Breached, states.Version));
        Assert.Equal(FrigateDeviceState.Breached, states.States[FirstShieldState]);
        Assert.False(states.Holds(0, Other));
        Assert.False(states.Breachable(0));

        // It is no more broken for that, and cuts no power yet.
        Assert.Equal((Health, 0u), (states.Shield(0).Health, states.StoppedWinds));
    }

    [Fact]
    public void A_shield_that_is_destroyed_ends_its_breach()
    {
        FrigateDeviceStates states = Landed();
        Assert.True(states.TryBreach(0, Player, 5));
        Assert.True(states.Hurt(0, Health, 1));
        Assert.False(states.Holds(0, Player));
        states.Advance(5);
        Assert.Equal((false, true), (states.Shield(0).Breached, states.Shield(0).Destroyed));
        Assert.False(states.Breachable(0));
    }

    [Fact]
    public void A_core_goes_out_with_its_last_shield_and_takes_the_wind_along()
    {
        FrigateDeviceStates states = Landed();
        Destroy(states, 0, 10);
        Assert.Equal((false, 0b010u, 0), (states.Out(0), states.StoppedWinds, states.Activations));
        Assert.Equal((FrigateDeviceState.Switched, 0), (states.States[LoneExhaustState], states.States[CoreExhaustState]));

        Destroy(states, 1, 20);
        Assert.Equal((true, 0b011u, 1), (states.Out(0), states.StoppedWinds, states.Activations));
        Assert.Equal((FrigateDeviceState.Switched, FrigateDeviceState.Switched), (states.States[LoneExhaustState], states.States[CoreExhaustState]));
        Assert.False(states.Out(1));
    }

    [Fact]
    public void A_hatch_is_told_at_once_and_opens_a_moment_later()
    {
        FrigateDeviceStates states = Landed();
        IArrivalParts parts = states;
        int hatch = parts.Find(Hatch)!.Value;
        Destroy(states, 0, 10);
        Destroy(states, 1, 10);
        Assert.Equal((FrigateDeviceState.Switched, 0), (states.States[HatchState], states.States[SideHatchState]));

        _ = parts.TakeGone();
        states.Advance(10 + HatchDelay - 0.1);
        Assert.Equal((true, false), (parts.Stands(hatch, DoorPartKind.ClosedLeaf), parts.Stands(hatch, DoorPartKind.OpenLeaf)));
        Assert.Empty(parts.TakeGone());

        states.Advance(10 + HatchDelay);
        Assert.Equal((false, true), (parts.Stands(hatch, DoorPartKind.ClosedLeaf), parts.Stands(hatch, DoorPartKind.OpenLeaf)));
        Assert.Equal([(hatch, DoorPartKind.ClosedLeaf)], parts.TakeGone());
        Assert.Empty(parts.TakeGone());
    }

    [Fact]
    public void The_relay_opens_a_pair_of_hatches_for_each_core_and_gives_power_once_it_has_enough()
    {
        FrigateDeviceStates states = Landed();
        IArrivalParts parts = states;
        int[] pairs = [.. Enumerable.Range(0, FrigateDeviceMembers.RelayPairs).Select(pair => parts.Find(FrigateDeviceMembers.RelayPart(Relay, pair))!.Value)];
        Assert.All(pairs, pair => Assert.True(parts.Stands(pair, DoorPartKind.ClosedLeaf)));

        Destroy(states, 2, 10);
        Assert.Equal([true, false, false, false, false, false], pairs.Select(pair => parts.Stands(pair, DoorPartKind.OpenLeaf)));
        Assert.Equal(0, states.States[SideHatchState]);

        Destroy(states, 0, 20);
        Destroy(states, 1, 20);
        Assert.Equal([false, false, true, true, true, true], pairs.Select(pair => parts.Stands(pair, DoorPartKind.ClosedLeaf)));
        Assert.Equal((2, FrigateDeviceState.Switched), (states.Activations, states.States[SideHatchState]));
        Assert.NotEqual(0, states.States[ThirdShieldState]);
    }

    [Fact]
    public void A_shields_shell_turns_aside_and_all_of_it_goes_when_it_is_destroyed()
    {
        FrigateDeviceStates states = Landed();
        IArrivalParts parts = states;
        int shield = parts.Find("Shield_0")!.Value;
        Assert.Null(parts.Find("Door_0"));
        Assert.Equal([true, false, true], Stands());

        Assert.True(states.TryBreach(0, Player, 5));
        states.Advance(5);
        Assert.Equal([false, true, true], Stands());
        Assert.Equal([(shield, DoorPartKind.ClosedLeaf)], parts.TakeGone());

        Destroy(states, 0, 6);
        Assert.Equal([false, false, false], Stands());
        Assert.Equal([(shield, DoorPartKind.Breakable), (shield, DoorPartKind.OpenLeaf)], parts.TakeGone());
        return;

        bool[] Stands() => [.. ((DoorPartKind[])[DoorPartKind.ClosedLeaf, DoorPartKind.OpenLeaf, DoorPartKind.Breakable]).Select(kind => parts.Stands(shield, kind))];
    }

    [Fact]
    public void A_core_is_heard_once_in_a_while_as_long_as_it_takes_damage()
    {
        FrigateDeviceStates states = Landed();
        Assert.False(states.TakeNoise(0, 0));
        Assert.True(states.Hurt(0, 1, 0));
        Assert.False(states.TakeNoise(1, 0));
        Assert.True(states.TakeNoise(0, 0));
        Assert.False(states.TakeNoise(0, 10));

        Assert.True(states.Hurt(1, 1, 10));
        Assert.True(states.TakeNoise(0, 10));
        Assert.True(states.Hurt(1, 1, 10.1));
        Assert.False(states.TakeNoise(0, 10.1));
        Assert.True(states.TakeNoise(0, 20));
    }

    [Fact]
    public void The_log_names_the_shields_something_happened_to()
    {
        FrigateDeviceStates states = Landed();
        Assert.Equal("relay=0 out=0 shields=", states.Describe());
        Assert.True(states.TryBreach(0, Player, 1));
        states.Advance(1);
        Destroy(states, 2, 2);
        Assert.Equal("relay=1 out=1 shields=Shield_0#1:100b,Shield_2#5:0", states.Describe());
    }

    [Fact]
    public void The_doors_start_as_the_level_has_them_and_show_what_they_are_told()
    {
        FrigateDeviceStates states = Landed();
        IReadOnlyList<ushort> start = states.DoorStates;
        Assert.Equal([s_closedDoor.Pack(), s_closedDoor.Pack(), s_closedDoor.Pack()], start);

        DoorState open = s_closedDoor with { Open = DoorOpenState.Open };
        states.ShowDoor("Door_1", s_closedDoor);
        states.ShowDoor("Door_9", open);
        Assert.Equal(0, states.DoorVersion);
        states.ShowDoor("Door_1", open);
        states.ShowDoor("Door_1", open);
        Assert.Equal((1, 0), (states.DoorVersion, states.Version));
        Assert.Equal([s_closedDoor.Pack(), open.Pack(), s_closedDoor.Pack()], states.DoorStates);
        Assert.Equal(s_closedDoor.Pack(), start[1]);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_inputs_are_ignored(double badValue)
    {
        FrigateDeviceStates untouched = Untouched();
        untouched.Advance(badValue);
        Assert.False(untouched.Breachable(0));

        FrigateDeviceStates states = Landed();
        Assert.False(states.TryBreach(0, Player, badValue));
        Assert.False(states.Holds(0, Player));
        Assert.False(states.Hurt(0, badValue, 1));
        Assert.False(states.Hurt(0, 10, badValue));
        Assert.Equal(Health, states.Shield(0).Health);

        Assert.True(states.Hurt(0, 1, 1));
        Assert.False(states.TakeNoise(0, badValue));
        Assert.True(states.TakeNoise(0, 1));
    }

    // A ship on which nothing has happened yet, just come down.
    private static FrigateDeviceStates Landed()
    {
        FrigateDeviceStates states = Untouched();
        states.Advance(0);
        return states;
    }

    // Its ship stays at a quarter turn.
    private static FrigateDeviceStates Untouched() => new(Design, Winds, aboard => new Vector3D(1000 - aboard.Y, 2000 + aboard.X, 3000 + aboard.Z));

    private static void Destroy(FrigateDeviceStates states, int shield, double world) => Assert.True(states.Hurt(shield, Health, world));
}
