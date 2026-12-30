using System.Collections.Immutable;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>The switches, relay and doors of a power circuit over time, on a made-up map.</summary>
public sealed class PowerCircuitStatesTests
{
    private const string Layer = "Condition";
    private const string Cell = "/Game/Map/Cell";
    private const long Player = 42;

    // Device index of the relay, after the three switches.
    private const int Relay = 3;

    private static readonly ImmutableArray<PowerCircuit> s_circuits =
    [
        new(
            Layer,
            new PowerRelay(Cell, "Relay", 2),
            [Switch("A"), Switch("B"), Switch("C")],
            [new PoweredDoor(Cell, "Gate", true), new PoweredDoor(Cell, "Elevator", false)]),
    ];

    private static readonly ImmutableArray<DoorPlacement> s_doors =
    [
        new(Cell, "Other") { StartAsLocked = true, StartAsPowered = false },
        new(Cell, "Gate") { StartAsLocked = true, StartAsPowered = false },
        new(Cell, "Elevator") { StartAsPowered = false },
    ];

    [Fact]
    public void Only_a_raid_with_the_circuits_layer_has_it()
    {
        DoorStates doors = new(s_doors, []);
        Assert.Null(PowerCircuitStates.Of(s_circuits, s_doors, doors, ["Other"], Pays));
        Assert.Null(PowerCircuitStates.Of([], s_doors, doors, [Layer], Pays));
        Assert.NotNull(PowerCircuitStates.Of([s_circuits[0] with { DataLayer = null }], s_doors, doors, [], Pays));
        ImmutableArray<PowerCircuit> unknown = [s_circuits[0] with { Doors = [new PoweredDoor(Cell, "Missing", true)] }];
        Assert.Throws<WorldPreparationException>(() => PowerCircuitStates.Of(unknown, s_doors, doors, [Layer], Pays));
    }

    [Fact]
    public void Enough_switches_in_any_order_power_the_doors()
    {
        (PowerCircuitStates circuits, DoorStates doors) = Raid(Pays);
        Assert.Equal(4, circuits.Count);
        Assert.True(circuits.Hold(2, Player, 100));
        Assert.Equal(CurrentInteractionState.Ongoing, circuits.Get(2).Interaction);
        circuits.Advance(103.4);
        Assert.Equal(0, circuits.Engaged);
        circuits.Advance(103.5);
        Assert.Equal((true, CurrentInteractionState.SuccessDisabled), (circuits.Get(2).Engaged, circuits.Get(2).Interaction));
        Assert.Equal(1, circuits.Get(Relay).Activations);
        doors.Advance(104);
        Assert.All([1, 2], door => Assert.Equal(DoorPowerState.Unpowered, doors.Get(door).State.Power));

        // One that is on stays on.
        Assert.False(circuits.Hold(2, Player, 105));
        Assert.True(circuits.Hold(0, Player + 1, 105));
        circuits.Advance(110);
        Assert.Equal(2, circuits.Get(Relay).Activations);
        doors.Advance(110);
        Assert.Equal((DoorPowerState.Powered, DoorLockState.Unlocked, DoorOpenState.Opening), State(doors, 1));

        // The other door waits for someone to press its button.
        Assert.Equal((DoorPowerState.Powered, DoorLockState.Unlocked, DoorOpenState.Closed), State(doors, 2));
        Assert.True(doors.Usable(2));
        Assert.Equal((DoorPowerState.Unpowered, DoorLockState.Locked, DoorOpenState.Closed), State(doors, 0));

        // A switch more than the relay needs changes nothing at the doors.
        doors.Advance(120);
        Assert.True(doors.Press(1, 130));
        Assert.True(circuits.Hold(1, Player, 130));
        circuits.Advance(140);
        doors.Advance(140);
        Assert.Equal((3, DoorOpenState.Closed), (circuits.Get(Relay).Activations, doors.Get(1).State.Open));
    }

    [Fact]
    public void A_player_who_lets_go_pays_nothing()
    {
        int paid = 0;
        (PowerCircuitStates circuits, _) = Raid((_, _) => ++paid > 0);
        Assert.True(circuits.Hold(0, Player, 100));
        Assert.False(circuits.Hold(0, Player + 1, 100));
        Assert.False(circuits.Release(Player + 1));
        Assert.True(circuits.Release(Player));
        Assert.False(circuits.Release(Player));
        circuits.Advance(200);
        Assert.Equal((0, 0, CurrentInteractionState.Idle), (paid, circuits.Engaged, circuits.Get(0).Interaction));
    }

    [Fact]
    public void A_switch_stays_off_when_its_item_is_gone_by_the_end()
    {
        List<(long, int)> asked = [];
        (PowerCircuitStates circuits, _) = Raid((player, device) =>
        {
            asked.Add((player, device));
            return false;
        });
        Assert.True(circuits.Hold(1, Player, 100));
        circuits.Advance(200);
        Assert.Equal([(Player, 1)], asked);
        Assert.Equal((0, CurrentInteractionState.Idle), (circuits.Get(Relay).Activations, circuits.Get(1).Interaction));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_timestamps_are_ignored(double badTime)
    {
        (PowerCircuitStates circuits, _) = Raid(Pays);
        Assert.False(circuits.Hold(0, Player, badTime));
        Assert.Null(circuits.Get(0).Hold);
        Assert.Equal(CurrentInteractionState.Idle, circuits.Get(0).Interaction);

        Assert.True(circuits.Hold(0, Player, 100));
        circuits.Advance(badTime);
        Assert.False(circuits.Get(0).Engaged);
        Assert.Equal(CurrentInteractionState.Ongoing, circuits.Get(0).Interaction);

        circuits.Advance(104);
        Assert.True(circuits.Get(0).Engaged);
    }

    private static bool Pays(long player, int device) => true;

    private static (PowerCircuitStates Circuits, DoorStates Doors) Raid(Func<long, int, bool> pay)
    {
        DoorStates doors = new(s_doors, [Layer]);
        return (PowerCircuitStates.Of(s_circuits, s_doors, doors, [Layer], pay)!, doors);
    }

    private static PowerSwitchPlacement Switch(string actor) => new(Cell, actor, new Vector3D(0, 0, 0), new BunkerInteraction(StandardInteractionType.Hold, 3, 0.5, null), []);

    private static (DoorPowerState Power, DoorLockState Lock, DoorOpenState Open) State(DoorStates doors, int index)
    {
        DoorState state = doors.Get(index).State;
        return (state.Power, state.Lock, state.Open);
    }
}
