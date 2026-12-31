using Ares.Common.GameData;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.World.Movement;

/// <summary>Which movement nodes a transition variable blends between.</summary>
public enum NodeTransition : byte
{
    /// <summary>From ground movement into a slide.</summary>
    SlideEntry,

    /// <summary>From a slide back to ground movement.</summary>
    SlideExit,

    /// <summary>From a dodge roll, or a ram in its place (<see cref="NodeLayout.Ram"/>), back to ground movement.</summary>
    DodgeRollExit,

    /// <summary>From a vault back to ground movement.</summary>
    VaultExit,

    /// <summary>From a jump off a vault back to ground movement once its animation is over.</summary>
    VaultJumpExit,

    /// <summary>From a jump off a vault back to ground movement when the feet land.</summary>
    VaultJumpLanding,

    /// <summary>From a wall run back to ground movement.</summary>
    WallRunExit,
}

/// <summary>What a tick does with the dodge roll's node.</summary>
public enum RollNodeStep : byte
{
    /// <summary>No roll runs on this tick (an exit transition may still blend out of one).</summary>
    None,

    /// <summary>The press tick: the roll's node and clip node start and the ground node ends.</summary>
    Start,

    /// <summary>The roll runs.</summary>
    Rolling,

    /// <summary>The roll's last tick: the transition back to ground movement and a new ground node start.</summary>
    Exit,
}

/// <summary>
/// Which pawn slots hold the movement nodes' own variables. A node that starts takes the lowest free node slot (the
/// ground node's initial slot, then the slots after the fixed variables, laid out in turn); a slot whose node ends
/// keeps its place in the layout, empty. A slide adds the transition into it and the slide's variable on its press
/// tick; when the transition's <see cref="PawnTransitionState.Ticks"/> are over, it ends together with the ground
/// node. The slide's finishing tick adds the transition out of it and a new ground node; when that transition is over,
/// it ends together with the slide's variable. A slide another movement ends early (a vault, a jump, a ladder) leaves
/// its slots empty and the ground node running again. A dodge roll adds its node and clip node on its press tick
/// without a transition, and the ground node ends (a transition into the ground node then blends into the roll). Out of
/// a slide, the press tick first adds a transition from the slide into the roll (a transition into the slide then
/// blends into that one), and the slide's variable stays with it until the roll's last tick. That last tick ends them,
/// adds the transition out of the roll and a new ground node, and the roll's variables end with that transition.
/// </summary>
public readonly partial record struct NodeLayout
{
    /// <summary>The first node slot after the pawn's initial variables.</summary>
    public static int FirstExtraSlot { get; } = PawnBlackboard.InitialState.Where(variable => variable.Slot != PawnGroundNodeState.InitialSlot)
        .Max(variable => variable.Slot) + 1;

    private static readonly int s_firstExtraPosition = PawnBlackboard.InitialState.Max(variable => variable.Position + variable.Size);

    private static readonly int s_groundPosition = PawnBlackboard.InitialState.First(variable => variable.Slot == PawnGroundNodeState.InitialSlot).Position;

    /// <summary>The layout of the pawn's initial state: the ground node in its initial slot.</summary>
    public static NodeLayout Initial { get; } = new()
    {
        LaidOut = 1UL << PawnGroundNodeState.InitialSlot,
        GroundSlot = PawnGroundNodeState.InitialSlot,
        TransitionSlot = -1,
        SlideSlot = -1,
        RollSlot = -1,
        RollClipSlot = -1,
        RollEntrySlot = -1,
        VaultEntrySlot = -1,
        VaultSlot = -1,
        VaultClipSlot = -1,
    };

    /// <summary>
    /// The layout of a character placed at rest: no node runs but the ground node in its initial slot, and the slots laid
    /// out so far stay, empty. The client keeps them, so they have to go on moving with the variables before them.
    /// </summary>
    /// <returns>The layout.</returns>
    public NodeLayout AtRest() => Initial with { LaidOut = Initial.LaidOut | LaidOut };

    /// <summary>Node slots in the layout, one bit per slot.</summary>
    public ulong LaidOut { get; init; }

    /// <summary>Slot of the ground node's variable, or -1 while it has none.</summary>
    public int GroundSlot { get; init; }

    /// <summary>Slot of the slide's variable, or -1.</summary>
    public int SlideSlot { get; private init; }

    /// <summary>Slot of the running transition's variable, or -1.</summary>
    public int TransitionSlot { get; init; }

    /// <summary>Ticks the running transition has lasted after its first one.</summary>
    private int TransitionTicks { get; init; }

    /// <summary>Which nodes the running transition blends between.</summary>
    public NodeTransition Transition { get; private init; }

    /// <summary>Whether the running transition leaves a slide (else it enters one or leaves a roll).</summary>
    public bool TransitionOut => Transition == NodeTransition.SlideExit;

    /// <summary>First tick of the running transition.</summary>
    public uint TransitionStart { get; private init; }

    /// <summary>Slots of the node variables the running transition blends from and to.</summary>
    public (int From, int To) TransitionSlots { get; private init; }

    /// <summary>Slot of the dodge roll node's variable, or -1.</summary>
    public int RollSlot { get; private init; }

    /// <summary>Slot of the dodge roll's clip node variable, or -1.</summary>
    public int RollClipSlot { get; private init; }

    /// <summary>Slot of the transition from a slide into the roll, which lasts until the roll's last tick, or -1.</summary>
    public int RollEntrySlot { get; private init; }

    /// <summary>The roll's press tick, which its node counts from.</summary>
    public uint RollStart { get; private init; }

    /// <summary>The roll whose variables the layout holds, which they keep until they end.</summary>
    public DodgeRollState? Roll { get; private init; }

    /// <summary>The ram whose variables the layout holds in place of a dodge roll's, or null.</summary>
    public RamSlots? Ram { get; private init; }

    /// <summary>The knockback whose variables the layout holds, or null.</summary>
    public KnockbackSlots? Knockback { get; private init; }

    /// <summary>Slot of the transition into the vault, or -1 once it is over.</summary>
    public int VaultEntrySlot { get; private init; }

    /// <summary>Slots of the node variables the transition into the vault blends from and to.</summary>
    public (int From, int To) VaultEntrySlots { get; private init; }

    /// <summary>Slot of the vault node's variable, or -1.</summary>
    public int VaultSlot { get; private init; }

    /// <summary>Slot of the vault's clip node variable, or -1.</summary>
    public int VaultClipSlot { get; private init; }

    /// <summary>The vault's first tick, which its node and the transition into it count from.</summary>
    public uint VaultStart { get; private init; }

    /// <summary>The vault whose variables the layout holds, which they keep until they end.</summary>
    public VaultNode? Vault { get; private init; }

    /// <summary>Whether the transition into the vault leaves a wall run instead of ground movement.</summary>
    public bool VaultOffWallRun { get; private init; }

    // Ticks the transition into the vault has lasted after its first one.
    private int VaultEntryTicks { get; init; }

    /// <summary>
    /// The slots of a jump off the vault, or null once its variables have ended. The player's own client gets no frame while the
    /// layout holds them, unless the character is down.
    /// </summary>
    public VaultJumpSlots? VaultJump { get; private init; }

    /// <summary>The slots of a wall run, or null once its variables have ended; the player's own client gets no frame meanwhile either.</summary>
    public WallRunSlots? WallRun { get; private init; }

    /// <summary>The heavy landing whose variables the layout holds, or null.</summary>
    public HeavyLandingSlots? HeavyLanding { get; private init; }

    /// <summary>The interact node's slots, or null while none is laid out.</summary>
    public InteractSlots? Interact { get; private init; }

    /// <summary>The death and downed nodes' slots, or null while neither runs.</summary>
    public DeathSlots? Death { get; private init; }

    /// <summary>
    /// Slot of the active node's variable. While a downed character's transition into an interaction runs: that transition.
    /// While the death or downed node is laid out: its running transition, else the
    /// death node, else the downed node. Otherwise: the earliest of the running transition and the ones into the vault, a jump
    /// off it and a wall run, else the one from a slide into the roll, else the roll's, else that of a jump off a vault, else
    /// the vault's, else a running wall run's, else the ground node's, else the slide's. While a heavy landing's variables are laid out: the transition out of
    /// it, else the running transition, else the transition into the landing, else its node. A knockback's come before both: the
    /// transition out of it, else the one into it, else its node.
    /// </summary>
    public int ActiveSlot => Interact is { EnteredDowned: true, Entry: >= 0 } entering ? entering.Entry : DeathActiveSlot ?? InteractActiveSlot ?? KnockbackActiveSlot ?? HeavyLandingActiveSlot ?? MovementActiveSlot;

    // Slot of the active node's variable without a death, an interaction, a knockback or a heavy landing.
    private int MovementActiveSlot => BlendingSlot ?? (RollEntrySlot >= 0 ? RollEntrySlot
        : RollSlot >= 0 ? RollSlot : VaultJump is { } jump ? jump.Node : VaultSlot >= 0 ? VaultSlot
        : WallRun is { Leaving: 0 } wall ? wall.Node
        : GroundSlot >= 0 ? GroundSlot : SlideSlot);

    // Slot of the transition that started first of those that run; it blends into the later ones.
    private int? BlendingSlot
    {
        get
        {
            (int Slot, uint Start)? first = null;
            Consider(VaultEntrySlot, VaultStart);
            Consider(WallRun?.Entry ?? -1, WallRun?.Start ?? 0);
            Consider(VaultJump?.Entry ?? -1, VaultJump?.Start ?? 0);
            Consider(TransitionSlot, TransitionStart);
            return first?.Slot;

            void Consider(int slot, uint start) => first = slot >= 0 && (first is not { } earlier || start < earlier.Start) ? (slot, start) : first;
        }
    }

    /// <summary>Whether this tick added the ground node's variable.</summary>
    public bool GroundAdded { get; private init; }

    /// <summary>The slide's last state, which its variable keeps until it ends.</summary>
    public SlideState? Slide { get; private init; }

    // Whether the running transition blends out of the roll.
    private bool LeavingRoll => TransitionSlot >= 0 && Transition == NodeTransition.DodgeRollExit;

    /// <summary>The layout of a frame's slots, the running transition counted from its start.</summary>
    /// <param name="frame">The frame's slots.</param>
    /// <param name="tick">The frame's tick.</param>
    /// <param name="graph">The character graph's node ids the frame names nodes by.</param>
    /// <returns>The layout.</returns>
    public static NodeLayout From(IReadOnlyDictionary<int, PendulumSlot> frame, uint tick, CharacterGraph graph)
    {
        ArgumentNullException.ThrowIfNull(graph);
        // The frame's node slots follow its other variables (equipped weapons move them); the layout numbers them as
        // if they started at FirstExtraSlot.
        int firstSlot = frame.Values.Where(slot => slot.DescriptorId is { } descriptor && !IsNodeDescriptor(descriptor))
            .Max(slot => slot.Slot) + 1;
        NodeLayout layout = new()
        {
            LaidOut = frame.Keys.Where(slot => slot == PawnGroundNodeState.InitialSlot || slot >= firstSlot)
                .Aggregate(0UL, (mask, slot) => mask | (1UL << Logical(slot))),
            GroundSlot = Find(PawnGroundNodeState.DescriptorId),
            SlideSlot = Find(PawnSlideState.DescriptorId),
            TransitionSlot = -1,
            RollSlot = Find(PawnDodgeRollState.DescriptorId),
            RollClipSlot = Find(PawnDodgeRollState.ClipDescriptorId),
            RollEntrySlot = -1,
            VaultEntrySlot = -1,
            VaultSlot = -1,
            VaultClipSlot = -1,
        };
        layout = ReadVault(layout, frame, tick, Logical, graph);
        layout = ReadKnockback(ReadHeavyLanding(layout, frame, tick, Logical, graph), frame, Logical, graph);
        if (layout.RollSlot >= 0)
        {
            PendulumSlot roll = frame.Values.First(slot => slot.DescriptorId == PawnDodgeRollState.DescriptorId);
            layout = layout with { RollStart = Time(roll, PawnDodgeRollState.StartTimeField), Roll = RollOf() };
        }

        layout = ReadRam(layout, frame, Logical, graph);

        // A transition from a slide into the roll is the roll's entry; another one is the running transition.
        IReadOnlyList<PendulumField> fields = PendulumRegistry.Descriptors[PawnTransitionState.DescriptorId].Fields;
        foreach (PendulumSlot transition in frame.Values.Where(slot => slot.DescriptorId == PawnTransitionState.DescriptorId))
        {
            int from = Logical((int)PendulumCodec.Integer(fields[PawnTransitionState.FromSlotField], transition.Value));
            int to = Logical((int)PendulumCodec.Integer(fields[PawnTransitionState.ToSlotField], transition.Value));
            if (Logical(transition.Slot) == layout.VaultEntrySlot || layout.HoldsHeavyLanding(Logical(transition.Slot))
                || layout.HoldsKnockback(Logical(transition.Slot)) || layout.HoldsRam(Logical(transition.Slot)))
            {
                continue;
            }

            if (from == layout.SlideSlot && to >= 0 && to == layout.RollSlot)
            {
                layout = layout with { RollEntrySlot = Logical(transition.Slot) };
                continue;
            }

            uint start = Time(transition, PawnTransitionState.StartTimeField);
            layout = layout with
            {
                TransitionSlot = Logical(transition.Slot),
                TransitionStart = start,
                TransitionTicks = (int)(tick - start),
                TransitionSlots = (from, to),
                Transition = from == layout.SlideSlot ? NodeTransition.SlideExit
                    : from >= 0 && from == layout.RollSlot ? NodeTransition.DodgeRollExit
                    : from >= 0 && from == layout.VaultSlot ? NodeTransition.VaultExit
                    : NodeTransition.SlideEntry,
            };
        }

        return layout;

        int Logical(int slot) => slot is PawnGroundNodeState.InitialSlot or < 0 ? slot : slot - firstSlot + FirstExtraSlot;
        int Find(int descriptor) => Logical(frame.Values.FirstOrDefault(slot => slot.DescriptorId == descriptor)?.Slot ?? -1);

        static uint Time(PendulumSlot variable, int field) =>
            (uint)((PendulumCodec.Integer(PendulumRegistry.Descriptors[variable.DescriptorId!.Value].Fields[field], variable.Value) - PawnSlideState.TimeBias)
                / PawnBlackboard.TimePerTick);

        // The roll's variant and heading as its clip node stores them.
        DodgeRollState? RollOf()
        {
            if (frame.Values.FirstOrDefault(slot => slot.DescriptorId == PawnDodgeRollState.ClipDescriptorId) is not { } clip)
            {
                return null;
            }

            IReadOnlyList<PendulumField> clipFields = PendulumRegistry.Descriptors[PawnDodgeRollState.ClipDescriptorId].Fields;
            DodgeRollKind? kind = PawnDodgeRollState.KindOf(PendulumCodec.Integer(clipFields[PawnDodgeRollState.ClipUnknownField1], clip.Value),
                graph.FirstClip(CharacterGraphClips.DodgeRoll));
            PendulumQuaternionField orientation = (PendulumQuaternionField)clipFields[PawnDodgeRollState.ClipOrientationField];
            double heading = PendulumRotations.Yaw(PendulumCodec.Quaternion(orientation, clip.Value), orientation);
            return kind is { } variant ? new DodgeRollState(variant, new Vector3D(Math.Cos(heading), Math.Sin(heading), 0)) : null;
        }
    }

    // Whether a descriptor is a movement node's variable.
    private static bool IsNodeDescriptor(int descriptor) =>
        descriptor is PawnGroundNodeState.DescriptorId or PawnSlideState.DescriptorId or PawnTransitionState.DescriptorId
            or PawnDodgeRollState.DescriptorId or PawnDodgeRollState.ClipDescriptorId or PawnRamState.DescriptorId or PawnVaultState.DescriptorId or PawnVaultState.ClipDescriptorId
            or PawnVaultJumpState.DescriptorId or PawnVaultJumpState.ClipDescriptorId or PawnWallRunState.DescriptorId
            or PawnHeavyLandingState.DescriptorId or PawnHeavyLandingState.ClipDescriptorId or PawnKnockbackState.DescriptorId
            or PawnInteractNodeState.DescriptorId or PawnInteractNodeState.ClipDescriptorId
            or PawnDownedNodeState.DescriptorId or PawnDeathNodeState.DescriptorId or PawnDeathClipState.DescriptorId or PawnDiedAgainState.DescriptorId;

    /// <summary>Position of a node slot's variable in the blackboard.</summary>
    /// <param name="slot">The node slot.</param>
    /// <returns>Its position.</returns>
    public static int Position(int slot) => slot == PawnGroundNodeState.InitialSlot ? s_groundPosition : s_firstExtraPosition + slot - FirstExtraSlot;

    /// <summary>The layout after a tick.</summary>
    /// <param name="frame">The tick's input frame.</param>
    /// <param name="slide">The slide this tick shows, or null.</param>
    /// <param name="exitTicks">Ticks of the slide's exit taken so far (1 on its finishing tick).</param>
    /// <param name="roll">What the tick does with the dodge roll's node.</param>
    /// <param name="rolled">The roll under way on this tick, if any.</param>
    /// <param name="vault">What the tick does with the vault's node.</param>
    /// <param name="vaulted">The vault that starts on this tick (<see cref="VaultNodeStep.Start"/>).</param>
    /// <param name="landing">What the tick does with the heavy landing's node.</param>
    /// <param name="death">What the tick does with the death and downed nodes.</param>
    /// <param name="wallRun">What the tick does with the wall run's node.</param>
    /// <param name="ran">What the wall run's node shows after the tick, or null for what it showed before.</param>
    /// <param name="jumped">What the nodes of a jump off a vault show after the tick, or null for what they showed before.</param>
    /// <param name="rammed">The ram that takes the roll's place on this tick, if any.</param>
    /// <returns>The next layout.</returns>
    public NodeLayout Next(uint frame, SlideState? slide, int exitTicks, RollNodeStep roll = RollNodeStep.None, DodgeRollState? rolled = null,
        VaultNodeStep vault = VaultNodeStep.None, VaultNode? vaulted = null, HeavyLandingNodeStep landing = default, DeathNodeStep death = default,
        WallRunNodeStep wallRun = WallRunNodeStep.None, WallRunNode? ran = null, VaultJumpNode? jumped = null, RamState? rammed = null)
    {
        // Any tick another move runs ends a knockback: with the ground node back first, unless a heavy landing takes over.
        NodeLayout left = landing.Action == HeavyLandingNodeAction.Landing ? this : ExitKnockback(frame);
        bool restarted = left.GroundAdded && KnockbackRunning;
        NodeLayout next = left.NextNodes(frame, slide, exitTicks, roll, rolled, rammed is not null).StepRam(frame, roll, rammed).StepWallRun(frame, wallRun, ran, vault).StepVault(frame, vault, vaulted, jumped)
            .StepHeavyLanding(frame, landing).StepDeath(frame, death).StepKnockbackExit(frame);
        return restarted ? next with { GroundAdded = true } : next;
    }

    /// <summary>The layout after a tick of the death or downed node, which no other movement node shares.</summary>
    /// <param name="frame">The tick's input frame.</param>
    /// <param name="death">What the tick does with the death and downed nodes.</param>
    /// <returns>The next layout.</returns>
    public NodeLayout NextDowned(uint frame, DeathNodeStep death) => (this with { GroundAdded = false }).StepDeath(frame, death);

    // The layout after a tick's slide, roll and ground steps.
    private NodeLayout NextNodes(uint frame, SlideState? slide, int exitTicks, RollNodeStep roll, DodgeRollState? rolled, bool rams)
    {
        NodeLayout next = this with { GroundAdded = false, Slide = slide ?? Slide, Roll = rolled ?? Roll };
        if (roll == RollNodeStep.None && RollSlot >= 0 && !LeavingRoll)
        {
            // Another movement ended the roll before its exit: the roll's variables end (with a transition blending
            // into it) and the ground node runs again.
            next = next.EndRoll();
            if (next.TransitionSlot >= 0 && (next.TransitionSlots.To == RollSlot || next.TransitionSlots.To == RollEntrySlot))
            {
                next = next with { TransitionSlot = -1, TransitionTicks = 0, SlideSlot = next.TransitionOut ? -1 : next.SlideSlot };
            }

            if (RollEntrySlot >= 0)
            {
                next = next with { SlideSlot = -1, Slide = null };
            }

            if (next is { GroundSlot: < 0, SlideSlot: < 0 })
            {
                int ground = next.Free();
                return next with { GroundSlot = ground, LaidOut = next.LaidOut | (1UL << ground), GroundAdded = true };
            }
        }

        if (slide is null && next is { SlideSlot: >= 0, RollEntrySlot: < 0 } and not { TransitionSlot: >= 0, TransitionOut: true })
        {
            // Another movement ended the slide before its exit: the slide's variables end and the ground node runs again,
            // unless a roll took its place.
            next = next with { SlideSlot = -1, Slide = null, TransitionSlot = -1, TransitionTicks = 0 };
            if (next.GroundSlot >= 0 || next.RollSlot >= 0)
            {
                return next;
            }

            int restarted = next.Free();
            return next with { GroundSlot = restarted, LaidOut = next.LaidOut | (1UL << restarted), GroundAdded = true };
        }

        if (TransitionSlot >= 0)
        {
            next = TransitionTicks + 1 < (Transition == NodeTransition.WallRunExit ? s_wallRunTicks : PawnTransitionState.Ticks)
                ? next with { TransitionTicks = TransitionTicks + 1 }
                : Transition switch
                {
                    NodeTransition.SlideExit => next with { TransitionSlot = -1, TransitionTicks = 0, SlideSlot = -1, Slide = null },
                    NodeTransition.DodgeRollExit => next.EndRoll() with { TransitionSlot = -1, TransitionTicks = 0 },
                    NodeTransition.VaultExit or NodeTransition.VaultJumpExit or NodeTransition.VaultJumpLanding => next.EndVault() with { TransitionSlot = -1, TransitionTicks = 0 },
                    NodeTransition.WallRunExit => next with { TransitionSlot = -1, TransitionTicks = 0 },
                    _ => next with { TransitionSlot = -1, TransitionTicks = 0, GroundSlot = -1 },
                };
        }

        switch (roll)
        {
            case RollNodeStep.Start:
                return next.StartRoll(frame, rams);
            case RollNodeStep.Exit when next.RollSlot >= 0:
                return next.ExitRoll(frame);
        }

        if (slide is { Ticks: 0 } && next.SlideSlot < 0)
        {
            // A slide that starts while the roll's exit still blends ends the roll's variables first.
            next = next.LeavingRoll ? next.EndRoll() with { TransitionSlot = -1, TransitionTicks = 0 } : next;
            int transition = next.Free();
            int sliding = next.Free(transition);
            return next with
            {
                LaidOut = next.LaidOut | (1UL << transition) | (1UL << sliding),
                TransitionSlot = transition,
                TransitionTicks = 0,
                Transition = NodeTransition.SlideEntry,
                TransitionStart = frame,
                TransitionSlots = (next.GroundSlot, sliding),
                SlideSlot = sliding,
                Slide = slide,
            };
        }

        if (exitTicks != 1 || slide is null || next.SlideSlot < 0)
        {
            return next;
        }

        next = next with { TransitionSlot = -1 };
        int exitTransition = next.Free();
        bool added = next.GroundSlot < 0;
        int groundSlot = added ? next.Free(exitTransition) : next.GroundSlot;
        return next with
        {
            LaidOut = next.LaidOut | (1UL << exitTransition) | (1UL << groundSlot),
            TransitionSlot = exitTransition,
            TransitionTicks = 0,
            Transition = NodeTransition.SlideExit,
            TransitionStart = frame,
            TransitionSlots = (next.SlideSlot, groundSlot),
            GroundSlot = groundSlot,
            GroundAdded = added,
        };
    }

    // The press tick of a roll. The roll's node and clip node take the lowest free slots, the ground node still holding
    // its own; then the ground node ends, and a transition into it blends into the roll instead. A roll that starts while
    // the last one's exit still blends ends that one's variables first. A ram never leaves a slide, only one's exit.
    private NodeLayout StartRoll(uint frame, bool rams)
    {
        NodeLayout next = LeavingRoll ? EndRoll() with { TransitionSlot = -1, TransitionTicks = 0 } : this;
        if (next.SlideSlot >= 0 && !rams)
        {
            // Out of a slide: the transition into the roll, then the roll's node and clip node; the ground node
            // ends with the transition into the slide, which now blends into the new one.
            int entry = next.Free();
            int fromSlide = next.Free(entry);
            int slideClip = next.Free(entry, fromSlide);
            return next with
            {
                LaidOut = next.LaidOut | (1UL << entry) | (1UL << fromSlide) | (1UL << slideClip),
                RollEntrySlot = entry,
                RollSlot = fromSlide,
                RollClipSlot = slideClip,
                RollStart = frame,
                TransitionSlots = next.TransitionSlot >= 0 && next.TransitionSlots.To == next.SlideSlot
                    ? (next.TransitionSlots.From, entry)
                    : next.TransitionSlots,
            };
        }

        int rolling = next.Free();
        int clip = next.Free(rolling);
        bool retarget = next.TransitionSlot >= 0 && next.TransitionSlots.To == next.GroundSlot;
        return next with
        {
            LaidOut = next.LaidOut | (1UL << rolling) | (1UL << clip),
            RollSlot = rolling,
            RollClipSlot = clip,
            RollStart = frame,
            GroundSlot = -1,
            TransitionSlots = retarget ? (next.TransitionSlots.From, rolling) : next.TransitionSlots,
        };
    }

    // The roll's last tick: the transition out of it and a new ground node (a slide the roll left ends here).
    private NodeLayout ExitRoll(uint frame)
    {
        NodeLayout next = RollEntrySlot >= 0
            ? this with { RollEntrySlot = -1, SlideSlot = -1, Slide = null, TransitionSlot = -1, TransitionTicks = 0 }
            : this with { TransitionSlot = -1, TransitionTicks = 0 };
        int exit = next.Free();
        bool restarted = next.GroundSlot < 0;
        int ground = restarted ? next.Free(exit) : next.GroundSlot;
        return next with
        {
            LaidOut = next.LaidOut | (1UL << exit) | (1UL << ground),
            TransitionSlot = exit,
            TransitionTicks = 0,
            Transition = NodeTransition.DodgeRollExit,
            TransitionStart = frame,
            TransitionSlots = (next.RollSlot, ground),
            GroundSlot = ground,
            GroundAdded = restarted,
        };
    }

    // The layout without the roll's variables (their slots stay laid out, empty).
    private NodeLayout EndRoll() => this with { RollSlot = -1, RollClipSlot = -1, RollEntrySlot = -1, Roll = null, Ram = null };

    // The lowest node slot no node variable holds, other than ones just taken.
    private int Free(int taken = -1, int alsoTaken = -1)
    {
        for (int slot = PawnGroundNodeState.InitialSlot; slot < PendulumCodec.SlotCount; slot = slot == PawnGroundNodeState.InitialSlot ? FirstExtraSlot : slot + 1)
        {
            if (slot != taken && slot != alsoTaken && Unheld(slot))
            {
                return slot;
            }
        }

        throw new InvalidOperationException("No free node slot");
    }

    // Whether no running node holds a variable in the slot.
    private bool Unheld(int slot) =>
        slot != GroundSlot && slot != SlideSlot && slot != TransitionSlot && slot != RollSlot && slot != RollClipSlot && slot != RollEntrySlot && !HoldsRam(slot)
        && slot != VaultEntrySlot && slot != VaultSlot && slot != VaultClipSlot && !HoldsVaultEntrySource(slot) && !HoldsVaultJump(slot)
        && !HoldsWallRun(slot) && !HoldsHeavyLanding(slot) && !HoldsKnockback(slot) && !HoldsInteract(slot) && !HoldsDeath(slot);
}
