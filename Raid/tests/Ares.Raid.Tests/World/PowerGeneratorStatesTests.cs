using System.Collections.Immutable;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>A generator's drop box, switch and doors over time, on a made-up map.</summary>
public sealed class PowerGeneratorStatesTests
{
    private const string Layer = "Condition";
    private const string Cell = "/Game/Map/Cell";
    private const long Player = 42;

    private static readonly BunkerInteraction s_press = new(StandardInteractionType.Press, 0, 0.5, null);

    private static readonly ImmutableArray<PowerGenerator> s_generators =
    [
        new(Layer, Cell, "Generator", new DropBox(default, s_press, ["Carryable.Cell"], "/Game/Cell.Cell"), new Vector3D(100, 0, 0), s_press, [new PoweredDoor(Cell, "Tower", true)]),
    ];

    private static readonly ImmutableArray<DoorPlacement> s_doors =
    [
        new(Cell, "Other") { StartAsSealed = true, StartAsPowered = false },
        new(Cell, "Tower") { StartAsSealed = true, StartAsPowered = false, BreachOpensDoor = true },
    ];

    [Fact]
    public void Only_a_raid_with_the_generators_layer_has_it()
    {
        DoorStates doors = new(s_doors, []);
        Assert.Null(PowerGeneratorStates.Of(s_generators, s_doors, doors, ["Other"], Gives));
        Assert.Null(PowerGeneratorStates.Of([], s_doors, doors, [Layer], Gives));
        Assert.NotNull(PowerGeneratorStates.Of([s_generators[0] with { DataLayer = null }], s_doors, doors, [], Gives));
        ImmutableArray<PowerGenerator> unknown = [s_generators[0] with { Doors = [new PoweredDoor(Cell, "Missing", true)] }];
        Assert.Throws<WorldPreparationException>(() => PowerGeneratorStates.Of(unknown, s_doors, doors, [Layer], Gives));
    }

    [Fact]
    public void A_full_box_lets_anyone_use_the_switch_which_opens_the_doors()
    {
        (PowerGeneratorStates generators, DoorStates doors) = Raid(Gives);
        Assert.Equal((CurrentInteractionState.Idle, CurrentInteractionState.Disabled), Interactions(generators));
        Assert.False(generators.Hold(0, GeneratorUse.Switch, Player, 100));

        Assert.True(generators.Hold(0, GeneratorUse.Box, Player, 100));
        Assert.Equal((CurrentInteractionState.Ongoing, CurrentInteractionState.Disabled), Interactions(generators));
        generators.Advance(100.4);
        Assert.False(generators.Get(0).Full);
        generators.Advance(100.5);
        Assert.Equal((true, 100.5), (generators.Get(0).Full, generators.Get(0).FilledAt));
        Assert.Equal((CurrentInteractionState.SuccessDisabled, CurrentInteractionState.Idle), Interactions(generators));
        Assert.False(generators.Hold(0, GeneratorUse.Box, Player, 101));

        Assert.True(generators.Hold(0, GeneratorUse.Switch, Player + 1, 110));
        generators.Advance(110.5);
        Assert.Equal((GeneratorSwitchState.Activating, 0), (generators.Get(0).Switch, generators.Running));
        Assert.Equal((DoorPowerState.Unpowered, true), (doors.Get(1).State.Power, doors.Barricaded(1)));

        generators.Advance(110.5 + PowerGeneratorClasses.SwitchingSeconds);
        Assert.Equal((GeneratorSwitchState.Active, 1), (generators.Get(0).Switch, generators.Running));
        Assert.Equal((CurrentInteractionState.SuccessDisabled, CurrentInteractionState.SuccessDisabled), Interactions(generators));
        doors.Advance(112);
        Assert.Equal((false, DoorOpenState.Opening), (doors.Barricaded(1), doors.Get(1).State.Open));
        Assert.Equal((true, DoorOpenState.Closed), (doors.Barricaded(0), doors.Get(0).State.Open));

        // It stays on, whatever anyone does.
        Assert.False(generators.Hold(0, GeneratorUse.Switch, Player, 200));
        generators.Advance(300);
        Assert.Equal(1, generators.Running);
    }

    [Fact]
    public void A_player_who_lets_go_keeps_the_object()
    {
        int taken = 0;
        (PowerGeneratorStates generators, _) = Raid((_, _) => ++taken > 0);
        Assert.True(generators.Hold(0, GeneratorUse.Box, Player, 100));
        Assert.False(generators.Hold(0, GeneratorUse.Box, Player + 1, 100));
        Assert.False(generators.Release(Player + 1));
        Assert.True(generators.Release(Player));
        Assert.False(generators.Release(Player));
        generators.Advance(200);
        Assert.Equal((0, new PowerGeneratorState(GeneratorSwitchState.Inactive)), (taken, generators.Get(0)));
    }

    [Fact]
    public void A_box_stays_empty_when_the_object_left_the_hands_by_the_end()
    {
        List<(long, int)> asked = [];
        (PowerGeneratorStates generators, _) = Raid((player, generator) =>
        {
            asked.Add((player, generator));
            return false;
        });
        Assert.True(generators.Hold(0, GeneratorUse.Box, Player, 100));
        generators.Advance(200);
        Assert.Equal([(Player, 0)], asked);
        Assert.Equal((CurrentInteractionState.Idle, CurrentInteractionState.Disabled), Interactions(generators));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_timestamps_do_not_wedge_generator(double badTime)
    {
        (PowerGeneratorStates generators, _) = Raid(Gives);
        Assert.False(generators.Hold(0, GeneratorUse.Box, Player, badTime));
        Assert.Null(generators.Get(0).Hold);
        generators.Advance(badTime);
        Assert.Equal(GeneratorSwitchState.Inactive, generators.Get(0).Switch);

        Assert.True(generators.Hold(0, GeneratorUse.Box, Player, 100));
        generators.Advance(badTime);
        Assert.False(generators.Get(0).Full);
        generators.Advance(200);
        Assert.True(generators.Get(0).Full);
    }

    private static bool Gives(long player, int generator) => true;

    private static (PowerGeneratorStates Generators, DoorStates Doors) Raid(Func<long, int, bool> take)
    {
        DoorStates doors = new(s_doors, [Layer]);
        return (PowerGeneratorStates.Of(s_generators, s_doors, doors, [Layer], take)!, doors);
    }

    private static (CurrentInteractionState Box, CurrentInteractionState Switch) Interactions(PowerGeneratorStates generators) =>
        (generators.Get(0).Interaction(GeneratorUse.Box), generators.Get(0).Interaction(GeneratorUse.Switch));
}
