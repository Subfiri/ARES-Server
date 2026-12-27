using Ares.Common.GameData;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.World.Movement;

/// <summary>The values of the interact node's variables in a pawn frame, and the graph tags the node holds.</summary>
internal static class InteractNodeValues
{
    private static readonly PendulumQuaternionField s_warpRotation =
        (PendulumQuaternionField)PendulumRegistry.Descriptors[PawnInteractNodeState.DescriptorId].Fields[PawnInteractNodeState.WarpRotationField];

    /// <summary>
    /// The variable of one of the interact node's slots: a transition into, inside or out of the node, the node or one of its
    /// clips.
    /// </summary>
    /// <param name="layout">The node layout.</param>
    /// <param name="node">The node slot.</param>
    /// <param name="slot">The slot as the client numbers it.</param>
    /// <param name="position">The page of its variable.</param>
    /// <param name="nodeSlots">How the client numbers the node slots.</param>
    /// <param name="interaction">The interaction the receiver names, or 0 when it lacks it.</param>
    /// <param name="graph">The character graph's node ids.</param>
    /// <returns>The variable, or null when the slot is not one of the node's.</returns>
    public static PendulumSlot? Slot(NodeLayout layout, int node, int slot, int position, NodeSlots nodeSlots, ulong interaction, CharacterGraph graph)
    {
        if (layout.Interact is not { } interact)
        {
            return null;
        }

        uint start = interact.Node.Start;
        if (node == interact.Entry)
        {
            return Transition(slot, position, graph.Transition(CharacterGraphTransitionKind.InteractEntry), Absolute(start), nodeSlots.Slot(interact.EntryFrom), nodeSlots.Slot(interact.NodeSlot));
        }

        if (node == interact.Exit)
        {
            return Transition(slot, position, graph.Transition(interact.Failed ? CharacterGraphTransitionKind.InteractFailedExit : CharacterGraphTransitionKind.InteractExit),
                Absolute(interact.ExitStart), nodeSlots.Slot(interact.NodeSlot), nodeSlots.Slot(interact.ExitTo));
        }

        if (node == interact.Inner && interact is { InnerFrom: { } from, Clip: { } to })
        {
            return Transition(slot, position, graph.InteractClipTransition, Relative(interact.InnerStart, start), nodeSlots.Slot(from.Slot), nodeSlots.Slot(to.Slot));
        }

        if (node == interact.NodeSlot)
        {
            // An unending interaction keeps its container and says that its exit clip plays, which keeps the character in the node.
            bool held = interact is { Exiting: true, Failed: false, Node.Source.Unending: true };
            ulong flags = (interact.EnteredDowned ? PawnInteractNodeState.EnteredDownedFlag : 0) | (interact.PreExit ? PawnInteractNodeState.PlayingPreExitFlag : 0)
                | (held ? PawnInteractNodeState.PlayingExitFlag : 0) | (interact.Node.Source.Floating ? PawnInteractNodeState.FloatingAlignmentFlag : 0);
            List<PendulumValue> values =
            [
                new PendulumQuaternionValue(PawnInteractNodeState.WarpRotationField, PendulumRotations.FromYaw(interact.Node.WarpYaw, s_warpRotation)),
                new PendulumIntegerValue(PawnInteractNodeState.UnknownField8, PawnInteractNodeState.UnknownField8Value),
                new PendulumIntegerValue(PawnInteractNodeState.StartTimeField, Absolute(start)),
                new PendulumIntegerValue(PawnInteractNodeState.FlagsField, flags),
                new PendulumIntegerValue(PawnInteractNodeState.ChildSlotField, (ulong)nodeSlots.Slot(interact.Inner >= 0 ? interact.Inner : interact.Clip?.Slot ?? interact.NodeSlot)),
                new PendulumIntegerValue(PawnInteractNodeState.ContainerField, interact.Exiting && !held ? PawnInteractNodeState.NoContainer : (ulong)interact.Node.Source.Index),
            ];
            if (interaction != 0)
            {
                values.Add(new PendulumIntegerValue(PawnInteractNodeState.InteractionField, interaction));
            }

            return new PendulumSlot(slot, position, 1, PawnInteractNodeState.DescriptorId, PendulumCodec.Default.Value(PawnInteractNodeState.DescriptorId, values));
        }

        InteractClip? clip = node == interact.Clip?.Slot ? interact.Clip : node == interact.InnerFrom?.Slot ? interact.InnerFrom : null;
        if (clip is not { } shown)
        {
            return null;
        }

        List<PendulumValue> clipValues =
        [
            new PendulumIntegerValue(PawnInteractNodeState.ClipIdField, interact.Node.Source.FirstClip + (ulong)shown.Index),
            new PendulumIntegerValue(PawnInteractNodeState.ClipStartField, shown.First ? PawnSlideState.TimeBias : Relative(shown.Start, start)),
        ];
        return new PendulumSlot(slot, position, 1, PawnInteractNodeState.ClipDescriptorId, PendulumCodec.Default.Value(PawnInteractNodeState.ClipDescriptorId, clipValues));
    }

    /// <summary>
    /// The graph tags the interact node holds: while it holds the character, its root-motion tags and the displayed pose,
    /// the equip block only until its exit clip starts.
    /// </summary>
    /// <param name="data">The game data.</param>
    /// <param name="layout">The node layout.</param>
    /// <returns>The tags of the graph tag word.</returns>
    public static ulong GraphTags(GameDataSet data, NodeLayout layout)
    {
        if (layout.Interact is not { Exit: < 0 } interact)
        {
            return 0;
        }

        GraphTagBits tags = data.Names.GraphTags;
        ulong held = data.Names.GraphFlags.InteractionRootMotionNodeTags | tags.AnimationPendulumDisplaySyncedPose.Mask;
        return interact.Exiting ? held & ~tags.AbilityBlockEquipItemPendulumMove.Mask : held;
    }

    private static PendulumSlot Transition(int slot, int position, ulong kind, ulong startTime, int from, int to)
    {
        List<PendulumValue> values =
        [
            new PendulumIntegerValue(PawnTransitionState.UnknownField0, kind),
            new PendulumIntegerValue(PawnTransitionState.StartTimeField, startTime),
            new PendulumIntegerValue(PawnTransitionState.FromSlotField, (ulong)from),
            new PendulumIntegerValue(PawnTransitionState.ToSlotField, (ulong)to),
        ];
        return new PendulumSlot(slot, position, 1, PawnTransitionState.DescriptorId, PendulumCodec.Default.Value(PawnTransitionState.DescriptorId, values));
    }

    // A tick's simulation time as a node stores a start.
    private static ulong Absolute(uint tick) => PawnSlideState.TimeBias + ((ulong)tick * PawnBlackboard.TimePerTick);

    // A tick's time from the node's start, as the node's clips and the transitions between them store it.
    private static ulong Relative(uint tick, uint start) => PawnSlideState.TimeBias + ((ulong)(tick - start) * PawnBlackboard.TimePerTick);
}
