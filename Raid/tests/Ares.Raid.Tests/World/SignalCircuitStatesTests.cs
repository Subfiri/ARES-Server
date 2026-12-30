using System.Collections.Immutable;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Signal drop zones, triple relay (Ancient Fort), standalone multi drop zone and hidden buttons (Raider's Refuge).</summary>
public sealed class SignalCircuitStatesTests
{
    private const string Cell = "/Game/Map/Cell";
    private const long Player = 42;

    private static readonly BunkerInteraction s_press = new(StandardInteractionType.Press, 0, 0.5, null);

    private static readonly ImmutableArray<DoorPlacement> s_doors =
    [
        new(Cell, "RootCellar") { StartAsSealed = true, StartAsPowered = false },
        new(Cell, "StandaloneDoor") { StartAsSealed = true, StartAsPowered = false },
    ];

    private static readonly ImmutableArray<SignalCircuit> s_circuits =
    [
        new(
            null,
            new SignalRelayPlacement(Cell, "TripleRelay", ClassPaths.BpSignalRelayTripleC, 3),
            [
                new SignalDropzonePlacement(Cell, "Box1", ClassPaths.BpSignalDropzoneC, new DropBox(default, s_press, ["Carryable.FuelCell"], "/Game/FuelCell.FuelCell"), 1, 1.5),
                new SignalDropzonePlacement(Cell, "Box2", ClassPaths.BpSignalDropzoneC, new DropBox(default, s_press, ["Carryable.FuelCell"], "/Game/FuelCell.FuelCell"), 1, 1.5),
                new SignalDropzonePlacement(Cell, "Box3", ClassPaths.BpSignalDropzoneC, new DropBox(default, s_press, ["Carryable.FuelCell"], "/Game/FuelCell.FuelCell"), 1, 1.5),
            ],
            [new PoweredDoor(Cell, "RootCellar", true)]),
        new(
            null,
            null,
            [
                new SignalDropzonePlacement(Cell, "MultiBox", ClassPaths.BpSignalMultiDropzoneC, new DropBox(default, s_press, ["Carryable.MultiPowerStation"], "/Game/Crate.Crate"), 3, 1),
            ],
            [new PoweredDoor(Cell, "StandaloneDoor", true)]),
    ];

    [Fact]
    public void Triple_relay_powers_root_cellar_only_after_all_three_dropzones_activate()
    {
        DoorStates doors = new(s_doors, []);
        SignalCircuitStates circuits = SignalCircuitStates.Of(s_circuits, s_doors, doors, [], static (_, _) => true, 1)!;

        // Device indices: 0=Box1, 1=Box2, 2=Box3, 3=MultiBox, 4=TripleRelay.
        Assert.Equal(5, circuits.Count);
        Assert.Equal((0, 3, SignalState.Inactive), (circuits.Get(4).Progress, circuits.Get(4).Required, circuits.Get(4).State));

        for (int box = 0; box < 2; box++)
        {
            double at = (box + 1) * 10;
            Assert.True(circuits.Hold(box, Player, at));
            circuits.Advance(at + 0.5);
            Assert.Equal((true, SignalState.Transitioning), (circuits.Get(box).Satisfied, circuits.Get(box).State));
            circuits.Advance(at + 1.9);
            Assert.Equal((SignalState.Transitioning, box), (circuits.Get(box).State, circuits.Get(4).Progress));
            circuits.Advance(at + 2);
            Assert.Equal((SignalState.Active, at + 2), (circuits.Get(box).State, circuits.Get(box).ChangedAt));
            Assert.Equal(box + 1, circuits.Get(4).Progress);
            Assert.Equal(SignalState.Inactive, circuits.Get(4).State);
            Assert.Equal(DoorPowerState.Unpowered, doors.Get(0).State.Power);
        }

        Assert.True(circuits.Hold(2, Player, 30));
        circuits.Advance(30.5);
        Assert.Equal((2, DoorPowerState.Unpowered), (circuits.Get(4).Progress, doors.Get(0).State.Power));
        circuits.Advance(32.1);
        Assert.Equal((3, true, SignalState.Active, 32.0),
            (circuits.Get(4).Progress, circuits.Get(4).Satisfied, circuits.Get(4).State, circuits.Get(4).ChangedAt));
        Assert.Equal(DoorPowerState.Powered, doors.Get(0).State.Power);
        Assert.False(circuits.Hold(4, Player, 40));
    }

    [Fact]
    public void Four_buttons_in_any_order_power_the_door_of_their_relay()
    {
        DoorStates doors = new(s_doors, []);
        SignalCircuitStates circuits = Buttons(doors, 1);

        // Device indices: 0=QuadRelay, 1 to 4=the buttons.
        Assert.Equal((1, 5), (circuits.PlacedCount, circuits.Count));
        Assert.Equal((0, 4, SignalState.Inactive), (circuits.Get(0).Progress, circuits.Get(0).Required, circuits.Get(0).State));
        Assert.False(circuits.Hold(0, Player, 1));

        int progress = 0;
        foreach (int button in (int[])[3, 1, 4, 2])
        {
            Assert.Equal((CurrentInteractionState.Idle, DoorPowerState.Unpowered), (circuits.Get(button).Interaction, doors.Get(0).State.Power));
            double at = ++progress * 10;
            Assert.True(circuits.Hold(button, Player, at));
            Assert.False(circuits.Hold(button, Player + 1, at));
            circuits.Advance(at + 0.4);
            Assert.Equal((SignalState.Inactive, progress - 1), (circuits.Get(button).State, circuits.Get(0).Progress));
            circuits.Advance(at + 0.5);
            Assert.Equal(new SignalDevice(1, 1, true, SignalState.Active, at + 0.5), circuits.Get(button));
            Assert.Equal((progress, progress == 4), (circuits.Get(0).Progress, circuits.Get(0).Satisfied));
            Assert.False(circuits.Hold(button, Player, at + 1));
        }

        Assert.Equal((SignalState.Active, DoorPowerState.Powered), (circuits.Get(0).State, doors.Get(0).State.Power));
    }

    [Fact]
    public void A_button_that_is_let_go_early_does_not_count()
    {
        SignalCircuitStates circuits = Buttons(new DoorStates(s_doors, []), 1);
        Assert.True(circuits.Hold(1, Player, 10));
        circuits.Release(Player);
        circuits.Advance(20);
        Assert.Equal((0, SignalState.Inactive, 0), (circuits.Get(1).Progress, circuits.Get(1).State, circuits.Get(0).Progress));
    }

    [Fact]
    public void The_raid_s_seed_picks_one_of_the_places_of_each_button()
    {
        Assert.Equal(Places(7), Places(7));
        double[] drawn = [.. Enumerable.Range(0, 40).SelectMany(Places)];
        Assert.Equal([100, 200, 300], drawn.Distinct().Order());
        return;

        static double[] Places(int seed)
        {
            SignalCircuitStates circuits = Buttons(new DoorStates(s_doors, []), seed);
            return [.. Enumerable.Range(1, 4).Select(button => circuits.ButtonPlace(button).Location.X)];
        }
    }

    // The raid's circuit of four buttons that power the first door, each at one of three places.
    private static SignalCircuitStates Buttons(DoorStates doors, int seed)
    {
        ImmutableArray<DynamicLootPoint> points = [.. Enumerable.Range(1, 3).Select(place => new DynamicLootPoint(new Vector3D(place * 100, 0, 0), default, 1))];
        SignalCircuit circuit = new(
            null,
            new SignalRelayPlacement(Cell, "QuadRelay", ClassPaths.BpSignalRelayQuadC, 4),
            [],
            [new PoweredDoor(Cell, "RootCellar", true)],
            [.. Enumerable.Range(1, 4).Select(button => new SignalButtonSpawner(Cell, $"Spawner{button}", ClassPaths.BpSignalButtonC, s_press, new Vector3D(10, 0, 110), points))]);
        return SignalCircuitStates.Of([circuit], s_doors, doors, [], static (_, _) => true, seed)!;
    }

    [Fact]
    public void Standalone_drop_zone_powers_its_door_once_its_three_slots_are_full_and_its_hatch_is_shut()
    {
        DoorStates doors = new(s_doors, []);
        SignalCircuitStates circuits = SignalCircuitStates.Of(s_circuits, s_doors, doors, [], static (_, _) => true, 1)!;

        for (int drop = 1; drop <= 3; drop++)
        {
            Assert.Equal((drop - 1, SignalState.Inactive), (circuits.Get(3).Progress, circuits.Get(3).State));
            Assert.True(circuits.Hold(3, Player, drop * 10));
            circuits.Advance((drop * 10) + 0.5);
        }

        Assert.Equal((3, SignalState.Transitioning), (circuits.Get(3).Progress, circuits.Get(3).State));
        Assert.False(circuits.Hold(3, Player, 31));
        Assert.Equal(DoorPowerState.Unpowered, doors.Get(1).State.Power);

        circuits.Advance(31.5);
        Assert.Equal(SignalState.Active, circuits.Get(3).State);
        Assert.Equal(DoorPowerState.Powered, doors.Get(1).State.Power);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_timestamps_are_ignored(double badTime)
    {
        DoorStates doors = new(s_doors, []);
        SignalCircuitStates circuits = SignalCircuitStates.Of(s_circuits, s_doors, doors, [], static (_, _) => true, 1)!;
        Assert.False(circuits.Hold(0, Player, badTime));
        Assert.Null(circuits.Get(0).Hold);
        Assert.Equal(CurrentInteractionState.Idle, circuits.Get(0).Interaction);

        Assert.True(circuits.Hold(0, Player, 10));
        circuits.Advance(badTime);
        Assert.False(circuits.Get(0).Satisfied);
        Assert.Equal(CurrentInteractionState.Ongoing, circuits.Get(0).Interaction);

        circuits.Advance(10.5);
        Assert.True(circuits.Get(0).Satisfied);
        Assert.Equal(SignalState.Transitioning, circuits.Get(0).State);
    }
}
