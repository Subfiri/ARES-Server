using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.Tests.World.Movement;

public sealed class PlayerMovementTests
{
    private const uint Start = 30;
    private const ulong FlashlightDown = 1UL << PendulumInput.FlashlightDownBit;

    [Fact]
    public void Each_input_frame_is_simulated_once_in_order()
    {
        InputHistory history = new();
        Send(history, 0, Start + 3, _ => (PendulumInput.MovementAxisMaximum, MovementButtons.None, 0));
        PlayerMovement movement = new(TestGameData.Data, TestGameData.Dam, Start, default, 0);
        CharacterSimulation expected = new(TestGameData.Data, default);

        for (uint frame = Start + 1; frame <= Start + 3; frame++)
        {
            CharacterState state = movement.Advance(history, armed: true);
            CharacterState reference = expected.StepOnGround(new CharacterInput(frame, 0), new MovementInput(frame, PendulumInput.MovementAxisMaximum, 0, MovementButtons.None),
                0, PawnBlackboard.TickSeconds, GroundMovementParameters.Armed, true, false, sprint: SprintMovementParameters.Armed, slide: SlideMovementParameters.Default);
            Assert.Equal(reference.Velocity, state.Velocity);
            Assert.Equal(state, movement.State(frame));
        }

        Assert.Equal(Start + 3, movement.Frame);
        Assert.Equal(0, movement.MissingFrames);
        Assert.Null(movement.State(Start + 4));
    }

    [Fact]
    public void A_missing_frame_holds_the_previous_buttons_without_pressing_them_again()
    {
        InputHistory history = new();
        Send(history, 0, Start + 1, _ => (0, MovementButtons.Crouch, FlashlightDown));
        Send(history, Start + 1, Start + 5, _ => (0, MovementButtons.Crouch | MovementButtons.PreviousCrouch, 0));
        PlayerMovement movement = new(TestGameData.Data, TestGameData.Dam, Start, default, 0);

        Assert.True(movement.Advance(history, armed: true).Flashlight);
        CharacterState missing = movement.Advance(history, armed: true);

        Assert.Equal(1, movement.MissingFrames);
        Assert.True(missing.Flashlight);
        Assert.Equal(CharacterStance.Crouch, missing.Stance);
    }

    [Fact]
    public void A_missing_frame_does_not_repeat_a_shoulder_swap_and_a_restart_keeps_the_side()
    {
        InputHistory history = new();
        Send(history, 0, Start + 1, _ => (0, MovementButtons.None, 1UL << PendulumInput.ShoulderSwapRequestedBit));
        PlayerMovement movement = new(TestGameData.Data, TestGameData.Dam, Start, default, 0);

        Assert.True(movement.Advance(history, armed: false).ShoulderSwapped);
        CharacterState missing = movement.Advance(history, armed: true);

        Assert.Equal(1, movement.MissingFrames);
        Assert.True(missing.ShoulderSwapped);
        Assert.Equal(1, movement.ShoulderSwapRequests);
        movement.Restart(movement.Frame, default, 0);
        Assert.True(movement.Latest.ShoulderSwapped);
    }

    [Fact]
    public void After_a_restart_a_drawn_item_moves_the_node_slots_the_client_keeps()
    {
        // A roll or a jump laid out more node slots than the ground node's. The client keeps them after a teleport.
        ulong laidOut = NodeLayout.Initial.LaidOut | (0b11111UL << NodeLayout.FirstExtraSlot);
        CharacterState moved = new(Start, default, false) { Nodes = NodeLayout.Initial with { LaidOut = laidOut } };
        PlayerMovement movement = PlayerMovement.From(TestGameData.Data, TestGameData.Dam, Start, moved, 0);
        IReadOnlyDictionary<int, PendulumSlot> before = Frame([]);

        movement.Restart(Start, new Vector3D(3000, 0, 0), 0);
        IReadOnlyDictionary<int, PendulumSlot>? placed = PawnBlackboardFrames.WithEndedSlots(Frame([]), before);
        Assert.NotNull(placed);

        // The Snap Hook's node takes one slot but two pages, so everything after it moves on.
        QuickItemNodeLayout hook = QuickItemNodes.SnapHookNode;
        PendulumVariable node = new(NodeLayout.FirstExtraSlot, PawnBlackboard.InitialState.Max(variable => variable.Position + variable.Size), hook.Pages, hook.Descriptor, []);
        Assert.NotNull(PawnBlackboardFrames.WithEndedSlots(Frame([node]), placed));
        return;

        IReadOnlyDictionary<int, PendulumSlot> Frame(IReadOnlyList<PendulumVariable> items) =>
            PawnBlackboardFrames.State(TestGameData.Data, Start, new PawnMotion(movement.Latest.Position, default, 0, movement.Latest), 0, weapons: items);
    }

    [Fact]
    public void Armed_characters_run_slower_than_unarmed_ones()
    {
        InputHistory history = new();
        PlayerMovement armed = new(TestGameData.Data, TestGameData.Dam, Start, default, 0);
        PlayerMovement unarmed = new(TestGameData.Data, TestGameData.Dam, Start, default, 0);
        for (uint latest = Start + 3; latest <= Start + 60; latest += 3)
        {
            Send(history, latest == Start + 3 ? 0 : latest - 3, latest, _ => (PendulumInput.MovementAxisMaximum, MovementButtons.None, 0));
            for (int frame = 0; frame < 3; frame++)
            {
                armed.Advance(history, armed: true);
                unarmed.Advance(history, armed: false);
            }
        }

        Assert.Equal(GroundMovementParameters.Armed.MaximumSpeed, Speed(armed.Latest), 3);
        Assert.Equal(GroundMovementParameters.Unarmed.MaximumSpeed, Speed(unarmed.Latest), 3);
    }

    [Theory]
    [InlineData(true, 30)]
    [InlineData(false, 30)]
    [InlineData(false, 120)]
    public void An_electrified_character_moves_at_a_fifth_of_its_speed_for_three_seconds_at_most_with_its_flashlight_off_until_it_ends(bool armed, int ticks)
    {
        const uint Struck = Start + 30;
        uint over = Struck + (uint)ticks;
        InputHistory history = new();
        List<CharacterState> states = [];
        PlayerMovement movement = new(TestGameData.Data, TestGameData.Dam, Start, default, 0);
        for (uint latest = Start + 3; latest <= over + 30; latest += 3)
        {
            Send(history, latest == Start + 3 ? 0 : latest - 3, latest, frame => (PendulumInput.MovementAxisMaximum, MovementButtons.None, frame switch
            {
                Start + 1 => FlashlightDown,
                > Struck when frame <= over => 1UL << ZiplineParameters.ElectrifiedBit,
                _ => 0,
            }));
            for (int frame = 0; frame < 3; frame++)
            {
                states.Add(movement.Advance(history, armed));
            }
        }

        double run = (armed ? GroundMovementParameters.Armed : GroundMovementParameters.Unarmed).MaximumSpeed;
        CharacterState before = states[(int)(Struck - Start) - 1];
        CharacterState slowed = states[(int)(Struck - Start) + 29];
        CharacterState last = states[(int)(over - Start) - 1];
        Assert.Equal((run, true), (Math.Round(Speed(before), 3), before.Flashlight));
        Assert.Equal((run / 5, false), (Math.Round(Speed(slowed), 3), slowed.Flashlight));
        Assert.Equal((ticks > 90 ? run : run / 5, false), (Math.Round(Speed(last), 3), last.Flashlight));
        Assert.Equal(run, Speed(movement.Latest), 3);
        Assert.False(movement.Latest.Flashlight);
    }

    [Fact]
    public void An_electrified_character_does_not_roll()
    {
        Assert.NotNull(Roll(0).Roll);
        Assert.Null(Roll(1UL << ZiplineParameters.ElectrifiedBit).Roll);
        return;

        static CharacterState Roll(ulong claims)
        {
            InputHistory history = new();
            Send(history, 0, Start + 1, _ => (PendulumInput.MovementAxisMaximum, MovementButtons.DodgeRoll, claims));
            return new PlayerMovement(TestGameData.Data, TestGameData.Dam, Start, default, 0).Advance(history, armed: true);
        }
    }

    [Fact]
    public void A_jump_press_takes_the_character_off_the_ground()
    {
        InputHistory history = new();
        Send(history, 0, Start + 3, frame => (0, frame switch
        {
            Start + 2 => MovementButtons.Jump,
            Start + 3 => MovementButtons.Jump | MovementButtons.PreviousJump,
            _ => MovementButtons.None,
        }, 0));
        PlayerMovement movement = new(TestGameData.Data, TestGameData.Dam, Start, default, 0);

        Assert.False(movement.Advance(history, armed: true).Unsettled);
        Assert.True(movement.Advance(history, armed: true).Unsettled);
        Assert.True(movement.Advance(history, armed: true).Unsettled);
        Assert.True(movement.Copy().Advance(history, armed: true).Unsettled);
    }

    [Fact]
    public void A_copy_simulates_independently()
    {
        InputHistory history = new();
        Send(history, 0, Start + 2, _ => (PendulumInput.MovementAxisMaximum, MovementButtons.None, 0));
        PlayerMovement movement = new(TestGameData.Data, TestGameData.Dam, Start, default, 0);
        movement.Advance(history, armed: true);

        PlayerMovement copy = movement.Copy();
        copy.Advance(history, armed: true);

        Assert.Equal(Start + 1, movement.Frame);
        Assert.Null(movement.State(Start + 2));
        Assert.Equal(Start + 2, copy.Frame);
    }

    private static double Speed(CharacterState state) => Math.Sqrt((state.Velocity.X * state.Velocity.X) + (state.Velocity.Y * state.Velocity.Y));

    // A payload with the movement and claims slots of the frames after the baseline (at most three, like the client).
    internal static void Send(InputHistory history, uint baseline, uint latest, Func<uint, (sbyte Forward, MovementButtons Buttons, ulong Claims)> input)
    {
        BitWriter writer = new();
        writer.WriteBit(true);
        writer.WriteBounded(baseline, PendulumFrames.BaselineRange);
        PendulumFrames.WriteRelative(writer, latest, baseline);
        Dictionary<int, PendulumSlot> previous = baseline == 0 ? [] : Slots(baseline);
        for (uint frame = Math.Max(baseline + 1, latest - 2); frame <= latest; frame++)
        {
            Dictionary<int, PendulumSlot> current = Slots(frame);
            PendulumCodec.Input.WriteFrame(writer, current.Values, previous);
            previous = current;
        }

        history.Read(writer.ToArray());
        return;

        Dictionary<int, PendulumSlot> Slots(uint frame)
        {
            (sbyte forward, MovementButtons buttons, ulong claims) = input(frame);
            int movement = PendulumInput.SlotDescriptors[PendulumInput.MovementSlot];
            int character = PendulumInput.SlotDescriptors[PendulumInput.CharacterClaimsSlot];
            byte[] movementValue = PendulumCodec.Default.Value(movement,
            [
                new PendulumIntegerValue(PendulumInput.ForwardField, (ulong)(forward + PendulumInput.MovementAxisBias)),
                new PendulumIntegerValue(PendulumInput.RightField, PendulumInput.MovementAxisBias),
                new PendulumIntegerValue(PendulumInput.MovementFlagsField, (ulong)buttons),
            ]);
            byte[] claimsValue = PendulumCodec.Default.Value(character, [new PendulumIntegerValue(PendulumInput.CharacterClaimsFlagsField, claims)]);
            return new Dictionary<int, PendulumSlot>
            {
                [PendulumInput.MovementSlot] = new(PendulumInput.MovementSlot, 0, (movementValue.Length + 255) / 256, movement, movementValue),
                [PendulumInput.CharacterClaimsSlot] = new(PendulumInput.CharacterClaimsSlot, (movementValue.Length + 255) / 256, (claimsValue.Length + 255) / 256, character, claimsValue),
            };
        }
    }
}
