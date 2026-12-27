using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Physics;

namespace Ares.Raid.Tests.World.Movement;

public sealed class DeathMovementTests
{
    private const double Tick = 1.0 / 30;
    private const uint Start = 22000;
    private const sbyte Full = PendulumInput.MovementAxisMaximum;
    private static readonly VitalInput s_downed = new(VitalStatus.Downed);

    [Fact]
    public void Going_down_plays_the_death_animation_then_the_downed_node_holds_then_crawls()
    {
        (CharacterSimulation simulation, uint entry) = Walking();
        GraphStateFlags groups = TestGameData.Flags;
        GraphTagBits tags = TestGameData.Tags;
        CharacterState before = simulation.State;

        // The entry tick: the transition from the ground node (8) into the death node (13) and its clip node (14); no tags yet.
        CharacterState first = Down(simulation, entry);
        DeathSlots slots = Assert.NotNull(first.Nodes.Death);
        DeathTransition transition = Assert.NotNull(slots.Transition);
        Assert.Equal((12, CharacterGraphTransitionKind.GroundToDeath, 8, 13, 13, 14), (transition.Slot, transition.Kind, transition.From, transition.To, slots.Node, slots.Clip));
        Assert.Equal((12, 8), (first.Nodes.ActiveSlot, first.Nodes.GroundSlot));
        Assert.Equal(0UL, first.GraphFlags(TestGameData.Data) & (groups.DeathNodeTags | groups.DeathClipTags));
        Assert.Equal((before.Stance, before.Locomotion, before.MovementStance), (first.Stance, first.Locomotion, first.MovementStance));

        // From the next tick the node holds its tags and the downed stance; the movement state stands a tick later.
        CharacterState second = Down(simulation, entry + 1);
        Assert.Equal(groups.DeathNodeTags | groups.DeathClipTags, second.GraphFlags(TestGameData.Data) & (groups.DeathNodeTags | groups.DeathClipTags));
        Assert.Equal((CharacterStance.Dbno, LocoMode.Still, before.MovementStance), (second.Stance, second.Locomotion, second.MovementStance));
        Assert.Equal(CharacterStance.Stand, Down(simulation, entry + 2).MovementStance);

        // The transition lasts fifteen ticks and ends with the ground node.
        for (uint frame = entry + 3; frame < entry + 15; frame++)
        {
            Assert.Equal(12, Down(simulation, frame).Nodes.ActiveSlot);
        }

        CharacterState settled = Down(simulation, entry + 15);
        Assert.Equal((13, -1, null), (settled.Nodes.ActiveSlot, settled.Nodes.GroundSlot, settled.Nodes.Death!.Value.Transition));

        // The animation finishes its lead frames before its end: the clip's tags go, the node's stay.
        int finish = DeathMovement.FinishStep(Clip(settled));
        for (uint frame = entry + 16; frame < entry + (uint)finish - 1; frame++)
        {
            Assert.NotEqual(0UL, Down(simulation, frame).GraphFlags(TestGameData.Data) & groups.DeathClipTags);
        }

        CharacterState finished = Down(simulation, entry + (uint)finish - 1);
        Assert.Equal(groups.DeathNodeTags, finished.GraphFlags(TestGameData.Data) & (groups.DeathNodeTags | groups.DeathClipTags));

        // The next tick starts the transition into the downed node (12, into the ground node's slot 8) and holds the
        // character without tags.
        uint downed = entry + (uint)finish;
        CharacterState entering = Down(simulation, downed);
        DeathTransition into = Assert.NotNull(entering.Nodes.Death!.Value.Transition);
        Assert.Equal((12, CharacterGraphTransitionKind.DeathToDowned, 13, 8, 12), (into.Slot, into.Kind, into.From, into.To, entering.Nodes.ActiveSlot));
        Assert.Equal(0UL, entering.GraphFlags(TestGameData.Data) & (groups.DeathNodeTags | groups.DownedNodeTags | tags.AnimationPendulumStateDeathToDbno.Mask));
        Assert.Equal(default, entering.Velocity);

        // Then the downed node's tags with the going-down tag, for forty-five ticks from the node's entry.
        ulong holding = groups.DownedNodeTags | groups.DownedKnockbackBlock | tags.AnimationPendulumStateDeathToDbno.Mask;
        for (uint frame = downed + 1; frame < downed + 45; frame++)
        {
            CharacterState held = Down(simulation, frame, Full);
            Assert.Equal(holding, held.GraphFlags(TestGameData.Data) & (holding | groups.DeathNodeTags));
            Assert.Equal(default, held.Velocity);
            Assert.Equal(frame < downed + 15 ? 12 : 8, held.Nodes.ActiveSlot);
        }

        CharacterState crawling = Down(simulation, downed + 45, Full);
        Assert.Equal(groups.DownedNodeTags | groups.DownedKnockbackBlock, crawling.GraphFlags(TestGameData.Data) & (holding | groups.DeathNodeTags));
        Assert.True(crawling.Velocity.X > 30);
        Assert.Equal((LocoMode.Walking, CharacterStance.Stand), (crawling.Locomotion, crawling.MovementStance));
        Assert.Equal((-1, -1), (crawling.Nodes.Death!.Value.Node, crawling.Nodes.Death.Value.Clip));
    }

    [Fact]
    public void The_downed_node_turns_the_facing_to_the_control_yaw_over_six_ticks()
    {
        (CharacterSimulation simulation, uint entry) = Walking();
        uint frame = entry;
        while (Down(simulation, frame).Downed!.Stage == DownedStage.Dying)
        {
            frame++;
        }

        double from = simulation.State.Yaw;
        const double Target = -1.2;
        double[] facings = [.. Enumerable.Range(1, 7).Select(offset => Down(simulation, frame + (uint)offset, 0, Target).Yaw)];
        for (int offset = 1; offset <= 6; offset++)
        {
            Assert.Equal(from + (Math.IEEERemainder(Target - from, 2 * Math.PI) * offset / 6), facings[offset - 1], 9);
        }

        Assert.Equal(Target, facings[6], 9);
    }

    [Fact]
    public void Frames_carry_the_death_and_downed_variables_as_the_game_writes_them()
    {
        (CharacterSimulation simulation, uint entry) = Walking();
        CharacterState first = Down(simulation, entry);
        IReadOnlyDictionary<int, PendulumSlot> frame = Frame(first, entry);
        DeathSlots slots = first.Nodes.Death!.Value;
        PendulumSlot transition = frame[slots.Transition!.Value.Slot];
        Assert.Equal(TestGameData.Data.Movement.Graph.Transition(CharacterGraphTransitionKind.GroundToDeath), Integer(transition, PawnTransitionState.DescriptorId, PawnTransitionState.UnknownField0));
        Assert.Equal(PawnSlideState.TimeBias + (entry * 20UL), Integer(transition, PawnTransitionState.DescriptorId, PawnTransitionState.StartTimeField));

        PendulumSlot node = frame[slots.Node];
        Assert.Equal(PawnDeathNodeState.DescriptorId, node.DescriptorId);
        Assert.Equal(CharacterGraphLayout.IdBias + 8, Integer(node, PawnDeathNodeState.DescriptorId, PawnDeathNodeState.NodeIdField));
        Assert.Equal(PawnSlideState.TimeBias + (entry * 20UL), Integer(node, PawnDeathNodeState.DescriptorId, PawnDeathNodeState.StartTimeField));
        Assert.Equal((ulong)slots.Clip, Integer(node, PawnDeathNodeState.DescriptorId, PawnDeathNodeState.ClipSlotField));
        Assert.Equal(PawnDeathNodeState.SteeringAngle(slots.Death.Heading * 180 / Math.PI), Integer(node, PawnDeathNodeState.DescriptorId, PawnDeathNodeState.SteeringAngleField));

        PendulumSlot clip = frame[slots.Clip];
        Assert.Equal(PawnDeathClipState.DescriptorId, clip.DescriptorId);
        if (TestGameData.Data.Movement.DeathClipId(first.Downed!.Clip.Animation) is { } clipId)
        {
            Assert.Equal(clipId, Integer(clip, PawnDeathClipState.DescriptorId, PawnDeathClipState.ClipIdField));
        }

        Assert.Equal(2046UL, Integer(clip, PawnDeathClipState.DescriptorId, 2));

        uint downed = entry + 1;
        while (Down(simulation, downed).Downed!.Stage == DownedStage.Dying)
        {
            downed++;
        }

        CharacterState lying = default;
        for (uint tick = downed + 1; tick <= downed + 50; tick++)
        {
            lying = Down(simulation, tick, Full);
        }

        PendulumSlot downedNode = Frame(lying, downed + 50)[lying.Nodes.Death!.Value.Downed];
        Assert.Equal(PawnDownedNodeState.DescriptorId, downedNode.DescriptorId);
        Assert.Equal(2048UL, Integer(downedNode, PawnDownedNodeState.DescriptorId, PawnDownedNodeState.SlopeInputScalarField));
        Assert.Equal(205UL, Integer(downedNode, PawnDownedNodeState.DescriptorId, PawnDownedNodeState.CurrentMaxMoveSpeedField));
        Assert.Equal(CharacterGraphLayout.IdBias + 9, Integer(downedNode, PawnDownedNodeState.DescriptorId, PawnDownedNodeState.NodeIdField));
        Assert.Equal(PawnSlideState.TimeBias + (downed * 20UL), Integer(downedNode, PawnDownedNodeState.DescriptorId, PawnDownedNodeState.StartTimeField));
        Assert.Equal((ulong)InputDirection.Forward, Integer(downedNode, PawnDownedNodeState.DescriptorId, PawnDownedNodeState.ResultingInputDirectionField));
        Assert.Equal(0UL, Integer(downedNode, PawnDownedNodeState.DescriptorId, PawnDownedNodeState.PlayerInputDirectionField));

        // Other clients receive every field of these variables.
        Assert.All([PawnDownedNodeState.DescriptorId, PawnDeathNodeState.DescriptorId, PawnDeathClipState.DescriptorId, PawnTransitionState.DescriptorId],
            descriptor => Assert.All(PendulumRegistry.Descriptors[descriptor].Fields, field => Assert.True(field.Flags.HasFlag(PendulumFieldFlags.Others))));
    }

    [Fact]
    public void A_dead_character_stays_in_the_downed_node_and_no_longer_moves_or_turns()
    {
        (CharacterSimulation simulation, uint frame) = Lying();
        CharacterState alive = Down(simulation, frame, Full);
        CharacterState dead = Step(simulation, frame + 1, new VitalInput(VitalStatus.Dead), Full, 1.0);
        Assert.Equal((alive.Nodes.Death, alive.GraphFlags(TestGameData.Data)), (dead.Nodes.Death, dead.GraphFlags(TestGameData.Data)));
        for (uint tick = frame + 2; tick < frame + 10; tick++)
        {
            dead = Step(simulation, tick, new VitalInput(VitalStatus.Dead), Full, 1.0);
        }

        Assert.Equal(default, dead.Velocity);
        Assert.Equal(alive.Yaw, dead.Yaw, 9);
        Assert.Equal(DownedStage.Downed, dead.Downed!.Stage);
    }

    [Fact]
    public void A_revived_character_stands_up_and_returns_to_ground_movement_through_a_transition()
    {
        (CharacterSimulation simulation, uint frame) = Lying();
        CharacterState state = simulation.State;
        while (state.Downed is not { Exited: true })
        {
            frame++;
            state = Step(simulation, frame, VitalInput.Alive, 0, 0);
            Assert.True(frame < 100_000);
        }

        int downedSlot = state.Nodes.Death!.Value.Downed;
        frame++;
        CharacterState standing = simulation.StepOnGround(new CharacterInput(frame, 0), new MovementInput(frame, 0, 0, MovementButtons.None), 0, Tick,
            GroundMovementParameters.Unarmed, true, true);
        DeathTransition back = Assert.NotNull(standing.Nodes.Death!.Value.Transition);
        Assert.Equal((CharacterGraphTransitionKind.DownedToGround, downedSlot, standing.Nodes.GroundSlot), (back.Kind, back.From, back.To));
        Assert.Null(standing.Downed);
        for (uint tick = frame + 1; tick <= frame + 15; tick++)
        {
            standing = simulation.StepOnGround(new CharacterInput(tick, 0), new MovementInput(tick, 0, 0, MovementButtons.None), 0, Tick, GroundMovementParameters.Unarmed, true, true);
        }

        Assert.Null(standing.Nodes.Death);
        Assert.Equal(standing.Nodes.GroundSlot, standing.Nodes.ActiveSlot);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(13)]
    [InlineData(14)]
    public void A_push_as_a_revived_character_has_stood_up_leaves_nothing_of_the_downed_node(int after)
    {
        Assert.NotEmpty(TestGameData.Data.Movement.KnockbackLevels);
        (CharacterSimulation simulation, uint frame) = Lying();
        while (simulation.State.Downed is not { Exited: true })
        {
            Step(simulation, ++frame, VitalInput.Alive, 0, 0);
            Assert.True(frame < 100_000);
        }

        for (int tick = 0; tick < after; tick++)
        {
            Walk(++frame);
        }

        List<CharacterState> states = [];
        Push push = new(ForceMagnitude.Medium, new Vector3D(0, 1, 0));
        while (simulation.KnockbackOn(++frame, 0, states.Count == 0 ? push : Push.None) is { } knockback)
        {
            states.Add(simulation.StepKnockback(new CharacterInput(frame, 0), 0, Tick, knockback));
        }

        Assert.True(states.Count > DeathMovementParameters.RevivedTicks);
        ObservedNodes.AllHaveValues(states);
        Assert.All(states.Skip(KnockbackParameters.EntryTicks), state => Assert.Equal((null, state.Nodes.Knockback!.Value.Node), (state.Nodes.Death, state.Nodes.ActiveSlot)));

        Assert.True(simulation.LeaveKnockback(frame));
        for (int tick = 0; tick <= KnockbackParameters.ExitTicks; tick++)
        {
            Walk(frame++);
        }

        Assert.Equal((null, null, simulation.State.Nodes.GroundSlot), (simulation.State.Nodes.Death, simulation.State.Nodes.Knockback, simulation.State.Nodes.ActiveSlot));
        return;

        void Walk(uint tick) =>
            simulation.StepOnGround(new CharacterInput(tick, 0), new MovementInput(tick, 0, 0, MovementButtons.None), 0, Tick, GroundMovementParameters.Unarmed, true, true);
    }

    [Fact]
    public void A_frame_while_a_character_stands_up_tells_when_that_began_in_the_downed_nodes_own_time()
    {
        (CharacterSimulation simulation, uint frame) = Lying();
        int steps = simulation.State.Downed!.Node.Ticks;
        PendulumSlot lying = Frame(simulation.State, frame)[simulation.State.Nodes.Death!.Value.Downed];
        Assert.Equal(PawnSlideState.TimeBias, Integer(lying, PawnDownedNodeState.DescriptorId, PawnDownedNodeState.OutOfDownedTimeField));

        // The client holds the character until two seconds of the node's time after this one: a time of the raid instead
        // would hold it for minutes.
        for (uint tick = frame + 1; tick <= frame + 20; tick++)
        {
            CharacterState standing = Step(simulation, tick, VitalInput.Alive, 0, 0);
            PendulumSlot node = Frame(standing, tick)[standing.Nodes.Death!.Value.Downed];
            Assert.Equal(PawnSlideState.TimeBias + ((ulong)(steps + 1) * 20), Integer(node, PawnDownedNodeState.DescriptorId, PawnDownedNodeState.OutOfDownedTimeField));
        }
    }

    [Fact]
    public void A_character_revived_during_its_death_animation_finishes_it_then_stands_up_through_the_downed_node()
    {
        (CharacterSimulation simulation, uint frame) = Walking();
        Down(simulation, frame);
        Down(simulation, frame + 1);
        frame += 2;
        int finish = DeathMovement.FinishStep(Clip(simulation.State));

        // Revived: the animation runs on to its end.
        CharacterState state = Step(simulation, frame, VitalInput.Alive, 0, 0);
        Assert.Equal(DownedStage.Dying, state.Downed!.Stage);
        while (state.Downed is { Stage: DownedStage.Dying })
        {
            Assert.True(frame < Start + 20 + (uint)finish + 5);
            state = Step(simulation, ++frame, VitalInput.Alive, 0, 0);
        }

        // Then the downed node, which stands the character up and hands it back to ground movement.
        DeathTransition into = Assert.NotNull(state.Nodes.Death!.Value.Transition);
        Assert.Equal(CharacterGraphTransitionKind.DeathToDowned, into.Kind);
        while (state.Downed is not { Exited: true })
        {
            Assert.Equal(DownedStage.Downed, state.Downed!.Stage);
            state = Step(simulation, ++frame, VitalInput.Alive, 0, 0);
            Assert.True(frame < 100_000);
        }

        frame++;
        CharacterState standing = simulation.StepOnGround(new CharacterInput(frame, 0), new MovementInput(frame, 0, 0, MovementButtons.None), 0, Tick,
            GroundMovementParameters.Unarmed, true, true);
        Assert.Equal(CharacterGraphTransitionKind.DownedToGround, standing.Nodes.Death!.Value.Transition!.Value.Kind);
        Assert.Null(standing.Downed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_character_killed_during_its_death_animation_stays_in_the_death_node(bool killedOutright)
    {
        (CharacterSimulation simulation, uint frame) = Walking();
        GraphStateFlags groups = TestGameData.Flags;
        VitalInput dead = new(VitalStatus.Dead);
        CharacterState state = killedOutright ? Step(simulation, frame, dead, 0, 0) : Down(simulation, frame);
        Assert.Equal(CharacterGraphTransitionKind.GroundToDeath, state.Nodes.Death!.Value.Transition!.Value.Kind);
        int node = state.Nodes.Death.Value.Node;
        int finish = DeathMovement.FinishStep(Clip(state));
        for (uint tick = frame + 1; tick < frame + (uint)finish + 60; tick++)
        {
            state = Step(simulation, tick, dead, Full, 1.0);
            DeathSlots slots = state.Nodes.Death!.Value;
            Assert.Equal(DownedStage.Dying, state.Downed!.Stage);
            Assert.Equal((node, -1), (slots.Node, slots.Downed));
            Assert.NotEqual(CharacterGraphTransitionKind.DeathToDowned, slots.Transition?.Kind);
            Assert.Equal(0UL, state.GraphFlags(TestGameData.Data) & (groups.DownedNodeTags | TestGameData.Tags.AnimationPendulumStateDeathToDbno.Mask));
        }

        Assert.True(state.Downed!.ClipFinished);
        Assert.Equal((node, node), (state.Nodes.ActiveSlot, state.Nodes.Death!.Value.Node));
        Assert.Equal(groups.DeathNodeTags, state.GraphFlags(TestGameData.Data) & (groups.DeathNodeTags | groups.DeathClipTags));
        Assert.Equal(default, state.Velocity);
    }

    [Fact]
    public void Going_down_again_while_standing_up_sets_the_died_again_variable_and_returns_to_the_death_node()
    {
        (CharacterSimulation simulation, uint frame) = Lying();
        frame++;
        Step(simulation, frame, VitalInput.Alive, 0, 0);
        frame++;
        CharacterState again = Down(simulation, frame);
        Assert.True(again.Downed!.DiedAgain);
        int query = again.Nodes.Death!.Value.Query;
        PendulumSlot variable = Frame(again, frame)[query];
        Assert.Equal((PawnDiedAgainState.DescriptorId, PawnDiedAgainState.DiedAgainFlag), (variable.DescriptorId, Integer(variable, PawnDiedAgainState.DescriptorId, PawnDiedAgainState.FlagsField)));

        CharacterState dying = Down(simulation, frame + 1);
        DeathTransition back = Assert.NotNull(dying.Nodes.Death!.Value.Transition);
        Assert.Equal((CharacterGraphTransitionKind.DownedToDeath, DeathMovementParameters.DiedAgainTicks, -1), (back.Kind, back.Duration, dying.Nodes.Death.Value.Query));
        Assert.Equal(DownedStage.Dying, dying.Downed!.Stage);
    }

    [Fact]
    public void A_downed_character_that_is_held_in_place_does_not_crawl()
    {
        (CharacterSimulation crawling, uint frame) = Lying();
        (CharacterSimulation held, _) = Lying();
        for (uint tick = frame + 1; tick <= frame + 30; tick++)
        {
            Step(crawling, tick, s_downed, Full, 0);
            Step(held, tick, s_downed with { Immobilized = true }, Full, 0);
        }

        Assert.True(crawling.State.Velocity.X > 0);
        Assert.Equal(default, held.State.Velocity);
    }

    [Fact]
    public void Steep_ground_makes_a_downed_character_tumble_down_without_the_hold()
    {
        const double Radians = 55 * Math.PI / 180;
        Vector3D steep = new(Math.Sin(Radians), 0, Math.Cos(Radians));
        DownedStep step = DownedMovement.Step(TestGameData.Data, default,
            new DownedInput(new MovementInput(0, 0, 0, MovementButtons.None), 0, true, false, true, steep), default, Tick, true, true);
        Assert.True(step.State.Scramble.Tumbling);
        Assert.True(step.State.SkipGoingDown);
        Assert.Equal(TestGameData.Flags.Tumbling | TestGameData.Flags.Scrambling, step.GraphTags & (TestGameData.Flags.Tumbling | TestGameData.Flags.Scrambling));
        DownedStep next = DownedMovement.Step(TestGameData.Data, step.State,
            new DownedInput(new MovementInput(0, 0, 0, MovementButtons.None), 0, true, false, true, steep), step.Velocity, Tick, true, true);
        Assert.Equal(DownedPhase.Crawling, next.Phase);
        Assert.True(next.State.Scramble.Force > step.State.Scramble.Force);
    }

    [Fact]
    public void The_death_node_stores_its_steering_angle_in_256_steps()
    {
        Assert.Equal(166UL, PawnDeathNodeState.SteeringAngle(53.4));
        Assert.Equal(128UL, PawnDeathNodeState.SteeringAngle(0));
        Assert.Equal(0UL, PawnDeathNodeState.SteeringAngle(-180));
    }

    [Fact]
    public void The_graph_numbers_the_death_transitions_after_the_ground_to_death_one()
    {
        Assert.Equal(8, CharacterGraphLayout.TransitionIndex(CharacterGraphTransitionKind.GroundToDeath));
        Assert.Equal(64, CharacterGraphLayout.TransitionIndex(CharacterGraphTransitionKind.DeathToDowned));
        Assert.Equal(68, CharacterGraphLayout.TransitionIndex(CharacterGraphTransitionKind.DownedToDeath));
    }

    // A character walking forward on level ground, and the first tick it goes down.
    private static (CharacterSimulation Simulation, uint Entry) Walking()
    {
        CharacterSimulation simulation = new(TestGameData.Data, new Vector3D(0, 0, 0));
        for (uint frame = Start; frame < Start + 20; frame++)
        {
            simulation.StepOnGround(new CharacterInput(frame, 0), new MovementInput(frame, Full, 0, MovementButtons.None), 0, Tick, GroundMovementParameters.Unarmed, true, true);
        }

        return (simulation, Start + 20);
    }

    // A character crawling in the downed node, and its latest tick.
    private static (CharacterSimulation Simulation, uint Frame) Lying()
    {
        (CharacterSimulation simulation, uint frame) = Walking();
        while (Down(simulation, frame).Downed is not { Stage: DownedStage.Downed, Node.Ticks: >= 50 })
        {
            frame++;
        }

        return (simulation, frame);
    }

    private static CharacterState Down(CharacterSimulation simulation, uint frame, sbyte forward = 0, double yaw = 0) =>
        Step(simulation, frame, s_downed, forward, yaw);

    private static CharacterState Step(CharacterSimulation simulation, uint frame, VitalInput vitals, sbyte forward, double yaw) =>
        simulation.StepDowned(new CharacterInput(frame, 0), new MovementInput(frame, forward, 0, MovementButtons.None), yaw, Tick, vitals, true, true);

    private static DeathAnimationClip? Clip(CharacterState state) =>
        state.Downed!.Clip.Animation is >= 0 and var index && index < TestGameData.Data.Movement.DeathAnimations.Clips.Count
            ? TestGameData.Data.Movement.DeathAnimations.Clips[index]
            : null;

    private static ulong Integer(PendulumSlot slot, int descriptor, int field) => PendulumCodec.Integer(PendulumRegistry.Descriptors[descriptor].Fields[field], slot.Value);

    private static IReadOnlyDictionary<int, PendulumSlot> Frame(CharacterState state, uint tick) =>
        PawnBlackboardFrames.State(TestGameData.Data, tick, new PawnMotion(default, Character: state), 0);
}
