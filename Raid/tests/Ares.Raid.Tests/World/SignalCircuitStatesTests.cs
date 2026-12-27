using System.Collections.Immutable;
using Ares.Raid.World.Actors;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Signal drop zones, triple relay (Ancient Fort) and standalone multi drop zone.</summary>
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
        SignalCircuitStates circuits = SignalCircuitStates.Of(s_circuits, s_doors, doors, [], static (_, _) => true)!;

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
    public void Standalone_drop_zone_powers_its_door_once_its_three_slots_are_full_and_its_hatch_is_shut()
    {
        DoorStates doors = new(s_doors, []);
        SignalCircuitStates circuits = SignalCircuitStates.Of(s_circuits, s_doors, doors, [], static (_, _) => true)!;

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
}
