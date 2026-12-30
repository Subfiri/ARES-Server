using System.Numerics;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World.Movement;

/// <summary>A Powered Descender's push on the character who uses it.</summary>
public sealed class DescenderMovementTests
{
    private const double Tick = 1.0 / 30;
    private const uint Second = 30;
    private static readonly PoweredDescender s_thrust = PoweredDescender.Default with { SidewaysAcceleration = 100 };
    private static readonly CollisionWorld s_floor = ScriptedClient.World((new Vector3D(0, 0, -10), new Vector3(20000, 20000, 10)));

    [Theory]
    [InlineData(1, 0.0, 1500 + (250 * 0.1 / 30))]
    [InlineData(30, -25.0, 1500 + (250 * 0.55))]
    [InlineData(30, -500.0, 1750)]
    [InlineData(90, -500.0, 1925)]
    public void Its_push_grows_while_its_holder_falls(int ticks, double fallSpeed, double acceleration)
    {
        DescenderUse use = new(s_thrust, 100, 100, uint.MaxValue);
        Vector3D push = use.Push(100 + (uint)ticks - 1, fallSpeed, new Vector3D(0, 1, 0), Tick);
        Assert.Equal((0, 100 * Tick), (push.X, push.Y));
        Assert.Equal(acceleration * Tick, push.Z, 9);
    }

    [Fact]
    public void A_fall_hardly_gets_faster_under_it_and_ends_softly()
    {
        const uint Opened = 10;
        List<CharacterState> free = Fall(null);
        List<CharacterState> slowed = Fall(new DescenderUse(s_thrust, Opened, Opened, uint.MaxValue));

        Assert.Equal(free[(int)Opened - 2].Velocity.Z, slowed[(int)Opened - 2].Velocity.Z);
        double before = slowed[(int)Opened - 2].Velocity.Z;
        CharacterState opened = slowed[(int)Opened - 1];
        Assert.Equal(before + ((1500 + (250 * Tick) - AirMovementParameters.FallAcceleration) * Tick), opened.Velocity.Z, 6);
        Assert.True(opened.DescenderWorks);

        Assert.True(slowed.Count > free.Count + Second);
        Assert.NotNull(free[^1].Landing);
        Assert.Null(slowed[^1].Landing);
    }

    [Fact]
    public void It_moves_nobody_on_the_ground()
    {
        CharacterSimulation simulation = new(TestGameData.Data, default, world: s_floor);
        CharacterState state = simulation.State;
        for (uint frame = 1; frame <= Second; frame++)
        {
            state = Step(simulation, frame, new DescenderUse(s_thrust, 1, 1, uint.MaxValue));
        }

        Assert.Equal(default, state.Velocity);
        Assert.True(state.DescenderBlocksVaults);
        Assert.NotEqual(0UL, state.GraphFlags(TestGameData.Data) & TestGameData.Data.Names.GraphTags.AttributePowerBlockRechargePendulumItem.Mask);
    }

    [Fact]
    public void Reports_of_an_even_fall_under_it_do_not_stand_for_ground()
    {
        // The client falls at one speed far above the ground, as with a push that has grown to the fall acceleration.
        PlayerMovement movement = new(TestGameData.Data, TestGameData.Dam, 0, new Vector3D(0, 0, 9000), 0, s_floor);
        List<CharacterState> states = ScriptedClient.Deliver(movement, frame => new ScriptedFrame(new Vector3D(0, 0, 9000 - (15.0 * frame))), ScriptedClient.InOrder(3, 100),
            heldItem: new HeldItemInput(HeldItemMovementParameters.Default) { Descender = new DescenderUse(s_thrust, 1, 1, uint.MaxValue) });
        Assert.All(states.Skip(10), state => Assert.Equal((CharacterStance.InAir, true), (state.Stance, state.Body?.Airborne)));
    }

    // Falls 30 metres to the ground.
    private static List<CharacterState> Fall(DescenderUse? use)
    {
        CharacterSimulation simulation = new(TestGameData.Data, new Vector3D(0, 0, 3000), world: s_floor);
        List<CharacterState> states = [];
        while (states.Count == 0 || states[^1].Body is { Airborne: true })
        {
            Assert.True(states.Count < 1000);
            states.Add(Step(simulation, (uint)states.Count + 1, use));
        }

        return states;
    }

    private static CharacterState Step(CharacterSimulation simulation, uint frame, DescenderUse? use)
    {
        CharacterState before = simulation.State;
        MovementInput movement = new(frame, 0, 0, MovementButtons.None);
        simulation.StepOnGround(new CharacterInput(frame, 0), movement, 0, Tick, GroundMovementParameters.Unarmed, steerAboveMaximum: true, fixBrakingOvershoot: true,
            heldItem: new HeldItemInput(HeldItemMovementParameters.Default) { Descender = use });
        return simulation.StepStamina(before, movement, null, StaminaProfile.Default, descender: use);
    }
}
