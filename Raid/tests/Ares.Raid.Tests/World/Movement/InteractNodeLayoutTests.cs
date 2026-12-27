using Ares.Common.GameData;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.Tests.World.Movement;

public sealed class InteractNodeLayoutTests
{
    private const uint Start = 12219;
    private const string PryFromBelow = "/Game/Pioneer/Characters/Avatar/Animations/DataAssets/DA_InteractionAnimation_PryFromBelow";

    // How a character gets into the seat of a capsule, up and downed, and out of it.
    private const string Seat = "/Game/Pioneer/Characters/Avatar/Animations/DataAssets/DA_InteractionAnimation_Extract_SkyBucket_00";
    private const string SeatDowned = "/Game/Pioneer/Characters/Avatar/Animations/DataAssets/DA_InteractionAnimation_Extract_SkyBucketDBNO_00";
    private const string SeatExit = "/Game/Pioneer/Characters/Avatar/Animations/DataAssets/DA_InteractionAnimation_Exit_SkyBucket_00";

    [Fact]
    public void A_pry_plays_its_way_in_its_loop_and_its_way_out_on_the_ticks_the_official_client_did()
    {
        GameDataSet data = TestGameData.Data;
        InteractNodeSource source = Source(data, PryFromBelow);
        Assert.Equal(TestGameData.Data.Movement.Graph.FirstClip(CharacterGraphClips.Interact) + 77, source.FirstClip);

        // The first tick: the transition into the node, the node and its first clip (the unconditioned way in, 82) in
        // 12, 13, 14, the ground node still in 8.
        NodeLayout layout = NodeLayout.Initial.StepInteract(Start, new InteractNodeStep(LastInteractionEvent.AlignmentStarted, Node(source)));
        InteractSlots interact = layout.Interact!.Value;
        Assert.Equal((12, 8, 13, 14, 82, 8, 12), (interact.Entry, interact.EntryFrom, interact.NodeSlot, interact.Clip!.Value.Slot, Id(source, interact.Clip.Value),
            layout.GroundSlot, layout.ActiveSlot));

        // The transition into the node ends 15 ticks later with the ground node; the loop (83) starts 36 ticks in, with a
        // transition from the first clip that lasts 10 ticks.
        layout = Run(layout, Start + 1, Start + 15, LastInteractionEvent.Started);
        Assert.Equal((-1, -1, 13), (layout.Interact!.Value.Entry, layout.GroundSlot, layout.ActiveSlot));
        layout = Run(layout, Start + 16, Start + 35, LastInteractionEvent.Started);
        Assert.Equal(82, Id(source, layout.Interact!.Value.Clip!.Value));
        layout = Run(layout, Start + 36, Start + 36, LastInteractionEvent.Started);
        interact = layout.Interact!.Value;
        Assert.Equal((8, 14, 12, 83, Start + 36), (interact.Inner, interact.InnerFrom!.Value.Slot, interact.Clip!.Value.Slot, Id(source, interact.Clip.Value),
            interact.Clip.Value.Start));
        layout = Run(layout, Start + 37, Start + 46, LastInteractionEvent.Started);
        Assert.Equal((-1, null), (layout.Interact!.Value.Inner, layout.Interact.Value.InnerFrom));

        // The container opens 135 ticks in: the way out (84) starts and the node stops naming the container; its exit
        // window opens 19 ticks later, when the transition back to ground movement and a new ground node start.
        layout = Run(layout, Start + 47, Start + 134, LastInteractionEvent.Started);
        layout = Run(layout, Start + 135, Start + 135, LastInteractionEvent.Restaged);
        interact = layout.Interact!.Value;
        Assert.Equal((true, 84, 8, 14), (interact.Exiting, Id(source, interact.Clip!.Value), interact.Inner, interact.Clip.Value.Slot));
        layout = Run(layout, Start + 136, Start + 153, LastInteractionEvent.Restaged);
        Assert.True(layout.InteractRunning);
        layout = Run(layout, Start + 154, Start + 154, LastInteractionEvent.Restaged);
        interact = layout.Interact!.Value;
        Assert.Equal((8, 12, 12, false, 8), (interact.Exit, interact.ExitTo, layout.GroundSlot, interact.Failed, layout.ActiveSlot));

        // The node's variables end with that transition, 15 ticks later.
        layout = Run(layout, Start + 155, Start + 168, LastInteractionEvent.Restaged);
        Assert.NotNull(layout.Interact);
        layout = Run(layout, Start + 169, Start + 169, LastInteractionEvent.Restaged);
        Assert.Equal((null, 12, 12), (layout.Interact, layout.GroundSlot, layout.ActiveSlot));
    }

    [Fact]
    public void A_cancelled_pry_plays_its_failed_way_out_and_leaves_on_the_same_tick_for_30_ticks()
    {
        InteractNodeSource source = Source(TestGameData.Data, PryFromBelow);
        NodeLayout layout = NodeLayout.Initial.StepInteract(Start, new InteractNodeStep(LastInteractionEvent.AlignmentStarted, Node(source)));
        layout = Run(layout, Start + 1, Start + 94, LastInteractionEvent.Started);
        Assert.Equal(83, Id(source, layout.Interact!.Value.Clip!.Value));

        // Official: the failed way out (85) with its transition from the loop, then the failed transition back to ground
        // movement and a new ground node, all on one tick.
        layout = Run(layout, Start + 95, Start + 95, LastInteractionEvent.Failed);
        InteractSlots interact = layout.Interact!.Value;
        Assert.Equal((85, 8, 12, 14, 15, 16, true), (Id(source, interact.Clip!.Value), interact.Inner, interact.InnerFrom!.Value.Slot, interact.Clip.Value.Slot,
            interact.Exit, layout.GroundSlot, interact.Failed));

        // The clips stop; everything ends with the failed transition 30 ticks later.
        layout = Run(layout, Start + 96, Start + 124, LastInteractionEvent.Failed);
        Assert.Equal(8, layout.Interact!.Value.Inner);
        layout = Run(layout, Start + 125, Start + 125, LastInteractionEvent.Failed);
        Assert.Equal((null, 16), (layout.Interact, layout.GroundSlot));
    }

    [Fact]
    public void A_breach_plays_its_loop_again_each_time_it_ends_and_a_hold_ends_with_the_pre_exit_clip()
    {
        GameDataSet data = TestGameData.Data;
        InteractNodeSource breach = Source(data, data.Names.DoorBreachAnimation.Path);
        Assert.Equal(TestGameData.Data.Movement.Graph.FirstClip(CharacterGraphClips.Interact) + 13, breach.FirstClip);

        // Official: the loop (14) starts 32 ticks in and again 108 ticks after each start; the way out (15) lets the node go
        // 16 ticks after it starts.
        NodeLayout layout = NodeLayout.Initial.StepInteract(Start, new InteractNodeStep(LastInteractionEvent.AlignmentStarted, Node(breach)));
        List<(uint Tick, int Clip)> clips = [(0, Id(breach, layout.Interact!.Value.Clip!.Value))];
        uint exitAt = 0;
        for (uint tick = Start + 1; tick <= Start + 360 && layout.Interact is not null; tick++)
        {
            layout = Run(layout, tick, tick, tick < Start + 330 ? LastInteractionEvent.Started : LastInteractionEvent.Succeeded);
            if (layout.Interact?.Clip is { } clip && clip.Start == tick)
            {
                clips.Add((tick - Start, Id(breach, clip)));
            }

            if (exitAt == 0 && layout.Interact is { Exit: >= 0 })
            {
                exitAt = tick - Start;
            }
        }

        Assert.Equal([(0U, 13), (32, 14), (140, 14), (248, 14), (330, 15)], clips);
        Assert.Equal(346U, exitAt);

        // The descend hold's container plays its pre-exit clip (21) once the hold has 0.5 s left, and keeps it to the end.
        InteractNodeSource elevator = InteractNodeSource.Of(data, "/Game/Pioneer/Characters/Avatar/Animations/DataAssets/DA_InteractionAnimation_ExtractionElevatorBox",
            null, 0, 1, 5, restages: false)!;
        layout = NodeLayout.Initial.StepInteract(Start, new InteractNodeStep(LastInteractionEvent.AlignmentStarted, Node(elevator)));
        layout = Run(layout, Start + 1, Start + 165, LastInteractionEvent.Started);
        Assert.False(layout.Interact!.Value.PreExit);
        layout = Run(layout, Start + 166, Start + 166, LastInteractionEvent.Started);
        Assert.Equal((true, 21), (layout.Interact!.Value.PreExit, Id(elevator, layout.Interact.Value.Clip!.Value)));
    }

    [Fact]
    public void The_seat_of_a_capsule_holds_the_character_in_the_pose_its_way_out_ends_with()
    {
        GameDataSet data = TestGameData.Data;
        InteractNodeSource source = InteractNodeSource.Of(data, Seat, null, 0, 0.8, 5, restages: false)!;
        Assert.Equal((true, false), (source.Unending, Source(data, PryFromBelow).Unending));

        NodeLayout layout = NodeLayout.Initial.StepInteract(Start, new InteractNodeStep(LastInteractionEvent.AlignmentStarted, Node(source)));
        layout = Run(layout, Start + 1, Start + 180, LastInteractionEvent.Started);
        layout = Run(layout, Start + 181, Start + 181, LastInteractionEvent.Succeeded);
        int pose = layout.Interact!.Value.Clip!.Value.Index;
        Assert.Equal((true, InteractionAnimationType.DetachmentSuccess), (layout.Interact.Value.Exiting, source.Container.Animations[pose].Type));

        // Far longer than the clip.
        layout = Run(layout, Start + 182, Start + 3000, LastInteractionEvent.Succeeded);
        Assert.Equal((true, pose), (layout.InteractRunning, layout.Interact!.Value.Clip!.Value.Index));
    }

    [Fact]
    public void A_downed_character_leaves_its_downed_node_for_the_interaction()
    {
        GameDataSet data = TestGameData.Data;
        InteractNodeSource source = InteractNodeSource.Of(data, SeatDowned, null, 0, 0.8, 5, restages: false)!;
        NodeLayout lying = NodeLayout.Initial.NextDowned(Start - 200, new DeathNodeStep(DeathNodeAction.Downed, CharacterGraphTransitionKind.DeathToDowned, Duration: 2));
        for (uint tick = Start - 199; tick < Start; tick++)
        {
            lying = lying.NextDowned(tick, default);
        }

        int downed = lying.Death!.Value.Downed;
        Assert.Equal(downed, lying.ActiveSlot);

        // The transition into the interaction blends out of the downed node, which ends with it.
        NodeLayout layout = lying.StepInteract(Start, new InteractNodeStep(LastInteractionEvent.AlignmentStarted, Node(source)));
        Assert.Equal((downed, true, layout.Interact!.Value.Entry), (layout.Interact.Value.EntryFrom, layout.Interact.Value.EnteredDowned, layout.ActiveSlot));
        ObservedNodes.AllHaveValues([ObservedNodes.With(layout)]);
        layout = Run(layout, Start + 1, Start + PawnInteractNodeState.EntryTicks, LastInteractionEvent.AlignmentStarted);
        Assert.Equal((null, layout.Interact!.Value.NodeSlot), (layout.Death, layout.ActiveSlot));
        Assert.Equal(PawnInteractNodeState.EnteredDownedFlag | PawnInteractNodeState.FloatingAlignmentFlag, Flags(layout));

        layout = Run(layout, Start + PawnInteractNodeState.EntryTicks + 1, Start + 180, LastInteractionEvent.Started);
        layout = Run(layout, Start + 181, Start + 3000, LastInteractionEvent.Succeeded);
        ObservedNodes.AllHaveValues([ObservedNodes.With(layout)]);
        const ulong Held = PawnInteractNodeState.EnteredDownedFlag | PawnInteractNodeState.PlayingExitFlag | PawnInteractNodeState.FloatingAlignmentFlag;
        Assert.Equal((layout.Interact!.Value.NodeSlot, Held), (layout.ActiveSlot, Flags(layout)));
    }

    [Fact]
    public void A_cancelled_way_into_a_seat_no_longer_names_what_it_played()
    {
        InteractNodeSource source = InteractNodeSource.Of(TestGameData.Data, Seat, null, 0, 0.8, 5, restages: false)!;
        NodeLayout layout = NodeLayout.Initial.StepInteract(Start, new InteractNodeStep(LastInteractionEvent.AlignmentStarted, Node(source)));
        layout = Run(layout, Start + 1, Start + 60, LastInteractionEvent.Started);
        layout = Run(layout, Start + 61, Start + 61, LastInteractionEvent.Failed);
        Assert.False(layout.InteractRunning);
        PendulumSlot node = ObservedNodes.Only(ObservedNodes.Seen(ObservedNodes.With(layout)), PawnInteractNodeState.DescriptorId);
        Assert.Equal((PawnInteractNodeState.NoContainer, PawnInteractNodeState.FloatingAlignmentFlag), (Value(node, PawnInteractNodeState.ContainerField), Value(node, PawnInteractNodeState.FlagsField)));
        Assert.Null(Run(layout, Start + 62, Start + 62 + PawnInteractNodeState.FailedExitTicks, LastInteractionEvent.Failed).Interact);
    }

    [Theory]
    [InlineData(Seat, true)]
    [InlineData(PryFromBelow, false)]
    public void Only_a_seat_outlasts_a_client_that_was_silent_for_long(string container, bool stays)
    {
        InteractNodeSource source = Source(TestGameData.Data, container);
        CharacterState still = ObservedNodes.With(NodeLayout.Initial);
        PawnInteraction shown = new(7, LastInteractionEvent.Started, 0, 0, 0, 1);
        (ObservedInteractNodes nodes, _) = default(ObservedInteractNodes).Apply(still, Start, shown, source, aligning: true);
        (nodes, CharacterState seen) = nodes.Apply(still, Start + 20, shown, source, aligning: true);
        Assert.True(seen.Nodes.InteractRunning);

        (_, seen) = nodes.Apply(still, Start + 20 + InputHistory.MostSkippedFrames + 1000, shown with { Event = LastInteractionEvent.Succeeded }, source, aligning: true);
        Assert.Equal(stays, seen.Nodes.InteractRunning);
    }

    [Fact]
    public void A_character_who_dies_in_a_seat_is_seen_dying()
    {
        InteractNodeSource source = Source(TestGameData.Data, Seat);
        CharacterState still = ObservedNodes.With(NodeLayout.Initial);
        PawnInteraction shown = new(7, LastInteractionEvent.Started, 0, 0, 0, 1);
        (ObservedInteractNodes nodes, _) = default(ObservedInteractNodes).Apply(still, Start, shown, source, aligning: true);
        shown = shown with { Event = LastInteractionEvent.Succeeded };
        (nodes, _) = nodes.Apply(still, Start + 20, shown, source, aligning: true);

        CharacterState dead = ObservedNodes.With(still.Nodes.NextDowned(Start + 21,
            new DeathNodeStep(DeathNodeAction.Death, CharacterGraphTransitionKind.GroundToDeath, new DeathNode(CharacterGraphLayout.IdBias + 2, 0, 128), DeathMovementParameters.EntryTicks)));
        (nodes, CharacterState seen) = nodes.Apply(dead, Start + 21, shown, source, aligning: true);
        Assert.Equal((null, dead.Nodes), (nodes.Layout, seen.Nodes));
        (nodes, _) = nodes.Apply(dead, Start + 22, shown, source, aligning: true);
        Assert.Null(nodes.Layout);
    }

    [Fact]
    public void An_exit_clip_without_a_known_length_lets_the_character_go()
    {
        InteractNodeSource source = InteractNodeSource.Of(TestGameData.Data, SeatExit, null, 0, 0.2, 1, restages: false)!;
        Assert.Null(source.Container.Animations.Single(animation => animation.Type == InteractionAnimationType.DetachmentSuccess).Length);
        NodeLayout layout = NodeLayout.Initial.StepInteract(Start, new InteractNodeStep(LastInteractionEvent.AlignmentStarted, Node(source)));
        layout = Run(layout, Start + 1, Start + 60, LastInteractionEvent.Started);
        layout = Run(layout, Start + 61, Start + 62 + PawnInteractNodeState.ExitTicks, LastInteractionEvent.Succeeded);
        Assert.Null(layout.Interact);
    }

    [Fact]
    public void A_seat_warps_the_character_to_face_it_and_may_leave_the_ground()
    {
        GameDataSet data = TestGameData.Data;
        InteractNodeSource seat = InteractNodeSource.Of(data, Seat, null, 0, 0.8, 5, restages: false)!;
        Assert.Equal((InteractionAlignment.ComponentAlignment, true, Math.PI), (seat.Container.Alignment, seat.Floating, Node(seat).WarpYaw));
        NodeLayout layout = NodeLayout.Initial.StepInteract(Start, new InteractNodeStep(LastInteractionEvent.AlignmentStarted, Node(seat)));
        Assert.Equal(PawnInteractNodeState.FloatingAlignmentFlag, Flags(layout));

        // A container the character looks at from where it stands.
        InteractNodeSource pry = Source(data, PryFromBelow);
        Assert.Equal((false, Math.PI), (pry.Floating, Node(pry).WarpYaw));
        Assert.Equal(Math.PI / 2, new InteractNode(pry, Start, new Vector3D(0, -100, 0), PawnInteractNodeState.StandingHalfHeight).WarpYaw);
    }

    [Fact]
    public void Validations_pick_the_way_in_for_where_the_interaction_is()
    {
        InteractNodeSource low = InteractNodeSource.Of(TestGameData.Data, PryFromBelow, new Vector3D(0, 0, -70), 0, 1, 3.5, restages: true)!;
        InteractNodeSource high = low with { Point = new Vector3D(0, 0, 80) };
        Assert.Equal(3, new InteractNode(low, Start, new Vector3D(100, 0, 0), PawnInteractNodeState.StandingHalfHeight).Find(InteractionAnimationType.Attachment, 0));
        Assert.Equal(0, new InteractNode(high, Start, new Vector3D(100, 0, 0), PawnInteractNodeState.StandingHalfHeight).Find(InteractionAnimationType.Attachment, 0));
        Assert.Null(InteractNodeSource.Of(TestGameData.Data, "/Game/Pioneer/Characters/Avatar/Animations/DataAssets/DA_InteractionAnimation_Loot_Locker", null, 0, 1, 3,
            restages: true));
    }

    private static InteractNodeSource Source(GameDataSet data, string container) =>
        InteractNodeSource.Of(data, container, new Vector3D(0, 0, 0), 0, 1, 3.5, restages: true)!;

    private static InteractNode Node(InteractNodeSource source) => new(source, Start, new Vector3D(100, 0, 0), PawnInteractNodeState.StandingHalfHeight);

    // A clip's id less the bias, as the official frames show it.
    // A clip's position in the graph's interaction clip run.
    private static int Id(InteractNodeSource source, InteractClip clip) =>
        (int)(source.FirstClip + (ulong)clip.Index - TestGameData.Data.Movement.Graph.FirstClip(CharacterGraphClips.Interact));

    // The flags of the interact node others see.
    private static ulong Flags(NodeLayout layout) =>
        Value(ObservedNodes.Only(ObservedNodes.Seen(ObservedNodes.With(layout)), PawnInteractNodeState.DescriptorId), PawnInteractNodeState.FlagsField);

    private static ulong Value(PendulumSlot node, int field) => PendulumCodec.Integer(PendulumRegistry.Descriptors[PawnInteractNodeState.DescriptorId].Fields[field], node.Value);

    private static NodeLayout Run(NodeLayout layout, uint from, uint to, LastInteractionEvent @event)
    {
        for (uint tick = from; tick <= to; tick++)
        {
            layout = layout.Next(tick, null, 0).StepInteract(tick, new InteractNodeStep(@event));
        }

        return layout;
    }
}
