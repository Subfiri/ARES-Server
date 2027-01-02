using Ares.Common.GameData;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.World.Movement;

/// <summary>The character's movement in a pawn frame.</summary>
/// <param name="Position">World position.</param>
/// <param name="Velocity">Velocity in world units per second.</param>
/// <param name="Yaw">Facing in radians, or null to keep the initial facing.</param>
/// <param name="Character">Simulated stance, locomotion and flashlight, or null to keep the initial values.</param>
/// <param name="ActionRotation">The coarse control rotation of the tick's input (<see cref="PendulumInput.ActionRotationField"/>), which the action state takes over; null to use <paramref name="Yaw"/>.</param>
public readonly record struct PawnMotion(Vector3D Position, Vector3D Velocity = default, double? Yaw = null, CharacterState? Character = null,
    PendulumQuaternion? ActionRotation = null)
{
    /// <summary>How cold the character is under a round's cold, or null to keep the initial values.</summary>
    public ColdLevels? Cold { get; init; }

    /// <summary>Where ARCs hold on to the character.</summary>
    public GrabSides Grabbed { get; init; }

    /// <summary>The wind on the character under a round's storm, or null in a raid without one.</summary>
    public CharacterWind? Wind { get; init; } = Character?.Wind;

    /// <summary>Whether the raid's Frigate has come down, whose wind then moves the character.</summary>
    public bool OnFrigateRound { get; init; } = Character?.ShipWind is not null;

    /// <summary>The rotation of a character that does not turn with its player's look (in the seat of a capsule), or null to face <see cref="Yaw"/>.</summary>
    public Quaternion? Held { get; init; }
}

/// <summary>
/// The pawn's blackboard frames. The first (reset) frame holds the initial state at the client's latest input
/// frame with the spawn position and starts the client's character simulation, which then runs from the
/// client's own input. The client applies each later frame as its full character state, so later frames carry
/// the simulated velocity, stance and flashlight with the simulated position, or the position the client reported
/// when the body is not simulated.
/// </summary>
public static class PawnBlackboardFrames
{
    /// <summary>Earliest input frame a frame may use.</summary>
    public const uint FirstTick = 26;

    /// <summary>Latest input frame a frame may use.</summary>
    public const uint LastTick = 400_000;

    private const int PositionBits = 24;

    // The slide tick from which the action state's clock stops.
    private const int SlideClockStopTicks = 3;

    // Room for the values a movement adds to a variable's own, so that their list does not have to grow.
    private const int AddedValues = 8;

    // The initial variables as slots, for every character whose movement leaves them as they are. The inventory's alone takes
    // several kilobytes. A frame's slots are never changed once made.
    private static readonly Dictionary<PendulumVariable, PendulumSlot> s_initialSlots = PawnBlackboard.InitialState.ToDictionary(variable => variable,
        variable => Slot(variable, variable.Values));

    // Horizontal normal components below this are float noise of the ground plane fit.
    private const double LevelNormalTolerance = 1e-5;

    private static readonly PendulumQuaternionField s_actionRotation = (PendulumQuaternionField)PendulumRegistry.Descriptors[
        PawnBlackboard.InitialState.First(variable => variable.Slot == PawnBlackboard.ActionStateSlot).DescriptorId].Fields[PawnBlackboard.ActionRotationField];

    private static readonly PendulumScalarField s_inputStrength = (PendulumScalarField)PendulumRegistry.Descriptors[
        PawnBlackboard.InitialState.First(variable => variable.Slot == PawnBlackboard.ActionStateSlot).DescriptorId].Fields[PawnBlackboard.ActionInputStrengthField];

    private static readonly PendulumScalarField s_flowMeter = (PendulumScalarField)PendulumRegistry.Descriptors[
        PawnBlackboard.InitialState.First(variable => variable.Slot == PawnBlackboard.ActionStateSlot).DescriptorId].Fields[PawnBlackboard.FlowMeterField];

    private static readonly PendulumScalarField s_inCombatCooldown = (PendulumScalarField)PendulumRegistry.Descriptors[
        PawnBlackboard.InitialState.First(variable => variable.Slot == PawnBlackboard.ActionStateSlot).DescriptorId].Fields[MoodStateParameters.InCombatCooldownField];

    private static readonly IReadOnlyList<PendulumField> s_actionFields =
        PendulumRegistry.Descriptors[PawnBlackboard.InitialState.First(variable => variable.Slot == PawnBlackboard.ActionStateSlot).DescriptorId].Fields;

    private static readonly PendulumScalarField s_timeOffset = (PendulumScalarField)PendulumRegistry.Descriptors[
        PawnBlackboard.InitialState.First(variable => variable.Slot == PawnBlackboard.GraphStateSlot).DescriptorId].Fields[PawnBlackboard.TimeOffsetField];

    private static readonly IReadOnlyList<PendulumField> s_movementFields =
        PendulumRegistry.Descriptors[PawnBlackboard.InitialState.First(variable => variable.Slot == PawnBlackboard.MovementStateSlot).DescriptorId].Fields;

    private static readonly IReadOnlyList<PendulumField> s_slideFields = PendulumRegistry.Descriptors[PawnSlideState.DescriptorId].Fields;

    private static readonly PendulumQuaternionField s_rollOrientation =
        (PendulumQuaternionField)PendulumRegistry.Descriptors[PawnDodgeRollState.ClipDescriptorId].Fields[PawnDodgeRollState.ClipOrientationField];

    private static readonly PendulumBitfieldField s_inventoryFlags =
        (PendulumBitfieldField)PendulumRegistry.Descriptors[WeaponProtocol.InventoryDescriptor].Fields[InventoryStateFields.FlagsField];

    /// <summary>The pawn's state at a tick.</summary>
    /// <param name="data">The game data: the graph state flags the simulation decides.</param>
    /// <param name="tick">Simulation tick (an input frame of the client).</param>
    /// <param name="motion">Character movement.</param>
    /// <param name="focus">Interaction the character may use (its focused button), or 0 for none.</param>
    /// <param name="inventory">The player's container state.</param>
    /// <param name="weapons">Weapon simulation variables replacing or extending the initial state.</param>
    /// <param name="timeOffset">Time units from the tick's simulation time to the server's time (see <see cref="PawnBlackboard.TimeOffsetField"/>).</param>
    /// <param name="interaction">The interaction under way and its last event, if the server runs one (an open container).</param>
    /// <param name="emptySlots">Slots that keep their place in the layout without a variable (see <c>RaidWeapons.EmptyItemSlots</c>).</param>
    /// <param name="equipPending">Whether the inventory had an equip target on the previous tick (<see cref="PawnBlackboard.EquipPendingActionFlag"/>).</param>
    /// <param name="mood">The character's mood after the tick, or null to keep the initial one.</param>
    /// <param name="skills">The character's skills, or null for none.</param>
    /// <param name="interactionCount">How many interactions the character had so far, for a state that shows none.</param>
    /// <returns>The slots by index.</returns>
    public static IReadOnlyDictionary<int, PendulumSlot> State(GameDataSet data, uint tick, PawnMotion motion, ulong focus, PendulumVariable? inventory = null,
        IReadOnlyList<PendulumVariable>? weapons = null, long timeOffset = 0, PawnInteraction? interaction = null, IReadOnlyList<PendulumSlot>? emptySlots = null,
        bool equipPending = false, PawnMood? mood = null, PawnSkills? skills = null, uint interactionCount = 0)
    {
        ArgumentNullException.ThrowIfNull(data);
        GraphStateFlags graphFlags = data.Names.GraphFlags;
        long storedOffset = s_timeOffset.Default + timeOffset;
        if (storedOffset < 0 || storedOffset >= s_timeOffset.Maximum)
        {
            throw new InvalidPacketException("Time offset outside its range");
        }

        if (tick is < FirstTick or > LastTick)
        {
            throw new InvalidPacketException("Blackboard tick outside its range");
        }

        Dictionary<int, PendulumSlot> slots = new(PendulumCodec.SlotCount / 2);
        NodeSlots nodeSlots = NodeSlots.After(PawnBlackboard.InitialState.Where(initial => initial.Slot != PawnGroundNodeState.InitialSlot)
            .Select(initial => inventory is not null && initial.Slot == inventory.Slot ? inventory : initial).Concat(weapons ?? []), emptySlots ?? []);
        foreach (PendulumSlot empty in emptySlots ?? [])
        {
            slots[empty.Slot] = empty;
        }

        foreach (PendulumVariable initial in PawnBlackboard.InitialState.Where(initial => weapons is null || weapons.All(item => item.Slot != initial.Slot))
            .Concat(weapons ?? []))
        {
            PendulumVariable variable = inventory is not null && initial.Slot == inventory.Slot ? inventory : initial;
            List<PendulumValue> values = new(variable.Values.Count + AddedValues);
            values.AddRange(variable.Values);
            switch (variable.Slot)
            {
                case PawnBlackboard.GraphStateSlot:
                    values.Add(new PendulumIntegerValue(PawnBlackboard.TickField, tick));
                    values.Add(new PendulumIntegerValue(PawnBlackboard.TimeField, (ulong)tick * PawnBlackboard.TimePerTick));
                    Replace(values, new PendulumIntegerValue(PawnBlackboard.TimeOffsetField, (ulong)storedOffset));
                    if (motion.Character is { } graph)
                    {
                        // The simulation decides its own flags; the others keep their initial values.
                        ulong flags = IntegerOf(values, PawnBlackboard.GraphTagsField) ?? 0;
                        ulong simulated = graphFlags.Simulated | (graph.HeldItem is not null ? graphFlags.HeldItem : 0);
                        Replace(values, new PendulumIntegerValue(PawnBlackboard.GraphTagsField, (flags & ~simulated) | graph.GraphFlags(data)));
                        ulong upper = IntegerOf(values, PawnBlackboard.GraphUpperTagsField) ?? 0;
                        Replace(values, new PendulumIntegerValue(PawnBlackboard.GraphUpperTagsField, (upper & ~graphFlags.SimulatedUpper) | graph.UpperGraphFlags(data)));

                        // Raid's frames differ from the client's prediction, so each one resyncs the client, and a resync
                        // drops the tags left out of this mask (official's mask leaves out the shoulder side, but its frames
                        // match and never resync). Listing the tag makes the client keep Raid's side.
                        GraphTagBit shoulder = data.Names.GraphTags.AbilityShoulderSwap;
                        AddBits(values, PawnBlackboard.GraphTagMaskField + shoulder.Word, shoulder.Mask);
                    }

                    HoldInteractionTags(values, data, interaction, motion.Character?.Nodes);
                    foreach ((int word, ulong tags) in skills?.GraphTags ?? [])
                    {
                        AddBits(values, PawnBlackboard.GraphTagsField + word, tags);
                        AddBits(values, PawnBlackboard.GraphTagMaskField + word, tags);
                    }

                    break;
                case PawnBlackboard.SkillNodeSlot:
                    values.AddRange(skills?.Node ?? []);
                    break;
                case PawnBlackboard.ActionStateSlot:
                    if (motion.ActionRotation is { } actionRotation)
                    {
                        Replace(values, new PendulumQuaternionValue(PawnBlackboard.ActionRotationField, actionRotation));
                    }
                    else if (motion.Yaw is { } actionYaw)
                    {
                        Replace(values, new PendulumQuaternionValue(PawnBlackboard.ActionRotationField, PendulumRotations.FromYaw(actionYaw, s_actionRotation)));
                    }

                    if (motion.Character is { } action)
                    {
                        Replace(values, new PendulumIntegerValue(PawnBlackboard.ActionStanceField, (ulong)action.Stance));
                        Replace(values, new PendulumIntegerValue(PawnBlackboard.ActionLocoModeField, (ulong)action.Locomotion));
                        // While down the ground node does not run; the action layer shows the player's input as the node reads it.
                        (InputDirection inputDirection, double inputStrength) = action.Downed is { Exited: false } lying
                            ? (lying.InputDirection, lying.InputStrength)
                            : (action.GroundNode.InputDirection, action.GroundNode.InputStrength);
                        Replace(values, new PendulumIntegerValue(PawnBlackboard.ActionInputDirectionField, (ulong)inputDirection));
                        Replace(values, new PendulumIntegerValue(PawnBlackboard.ActionInputStrengthField,
                            (ulong)Math.Round(inputStrength * (s_inputStrength.Maximum - 1))));
                        Replace(values, new PendulumIntegerValue(PawnBlackboard.ActionClockField, ActionClock(tick, action.Slide)));
                        Replace(values, new PendulumIntegerValue(PawnBlackboard.BlockItemFromSprintTimerField, action.GroundNode.SprintTimer));
                        // An aim that starts blocks the sprint input for its tick.
                        ulong aimSprintBlock = action.HeldItem is { ZoomStarted: true } ? PawnBlackboard.TimePerTick : 0UL;
                        Replace(values, new PendulumIntegerValue(PawnBlackboard.BlockSprintInputTimerField, Math.Max(SlideSprintTimer(action.Slide), aimSprintBlock)));
                    }

                    // Without it the client's prediction differs from every frame of a weapon switch, and resyncing drops
                    // client-kept state such as the camera's shoulder side.
                    ulong actionFlags = IntegerOf(values, PawnBlackboard.ActionFlagsField) ?? 0;
                    actionFlags = equipPending ? actionFlags | PawnBlackboard.EquipPendingActionFlag : actionFlags & ~PawnBlackboard.EquipPendingActionFlag;
                    if (motion.Character is { } tired)
                    {
                        actionFlags = tired.Exhausted ? actionFlags | PawnBlackboard.ExhaustedActionFlag : actionFlags & ~PawnBlackboard.ExhaustedActionFlag;
                        actionFlags = tired.Stamina.Fumes is not null ? actionFlags | PawnBlackboard.FumesActionFlag : actionFlags & ~PawnBlackboard.FumesActionFlag;
                        Replace(values, new PendulumIntegerValue(PawnBlackboard.FumesRechargeBlockField, (ulong)tired.Stamina.FumesRechargeBlock));
                        Replace(values, new PendulumIntegerValue(PawnBlackboard.FlowMeterField, (ulong)Math.Round(tired.FlowMeter * (s_flowMeter.Maximum - 1))));
                        // The client goes on from these on steep ground.
                        ScrambleStatus scramble = tired.Scramble;
                        Replace(values, new PendulumIntegerValue(PawnBlackboard.ScrambleStateField, (ulong)scramble.State));
                        Replace(values, new PendulumIntegerValue(PawnBlackboard.ScrambleTimerField, (ulong)scramble.Timer));
                        Replace(values, new PendulumIntegerValue(PawnBlackboard.ScrambleDecayField, (ulong)scramble.DecayTimer));
                        Replace(values, ActionShare(PawnBlackboard.SlopeForceField, scramble.Force));
                    }

                    if (motion.Cold is { } cold)
                    {
                        actionFlags = cold.Indoors ? actionFlags | PawnBlackboard.IndoorsActionFlag : actionFlags & ~PawnBlackboard.IndoorsActionFlag;
                        Replace(values, ActionShare(PawnBlackboard.ActionTemperatureField, cold.Temperature));
                        Replace(values, ActionShare(PawnBlackboard.ActionWetnessField, cold.Wetness));
                        Replace(values, ActionShare(PawnBlackboard.ActionSnowField, cold.Snow));
                    }

                    if (motion.Wind is { } wind)
                    {
                        // The map condition makes the client move its character by the wind, which it works out itself from then on.
                        actionFlags = wind.Indoors ? actionFlags | PawnBlackboard.IndoorsActionFlag : actionFlags & ~PawnBlackboard.IndoorsActionFlag;
                        Replace(values, ActionShare(PawnBlackboard.ActionWindIntensityField, wind.Blows ? 1 / PawnBlackboard.ActionWindIntensityRange : 0));
                        Replace(values, new PendulumIntegerValue(PawnBlackboard.ActionMapConditionField, PawnBlackboard.WindStormMapCondition));
                    }
                    else if (motion.OnFrigateRound)
                    {
                        // From then on the client works out the wind on the ship itself.
                        Replace(values, new PendulumIntegerValue(PawnBlackboard.ActionMapConditionField, PawnBlackboard.FrigateMapCondition));
                    }

                    if (mood is { } feeling)
                    {
                        // The client simulates its mood each tick; a frame without it would differ from every combat tick.
                        actionFlags &= ~(MoodStateParameters.LastFiredActionFlag | MoodStateParameters.LastReloadedActionFlag);
                        actionFlags |= (feeling.LastFired ? MoodStateParameters.LastFiredActionFlag : 0) | (feeling.LastReloaded ? MoodStateParameters.LastReloadedActionFlag : 0);
                        Replace(values, new PendulumIntegerValue(MoodStateParameters.InCombatCooldownField, feeling.CooldownValue(s_inCombatCooldown.Maximum)));
                        Replace(values, new PendulumIntegerValue(MoodStateParameters.AlertnessField, feeling.AlertnessValue));
                    }

                    actionFlags |= (motion.Grabbed.HasFlag(GrabSides.Front) ? PawnBlackboard.TickFrontActionFlag : 0)
                        | (motion.Grabbed.HasFlag(GrabSides.Left) ? PawnBlackboard.TickLeftActionFlag : 0)
                        | (motion.Grabbed.HasFlag(GrabSides.Right) ? PawnBlackboard.TickRightActionFlag : 0);
                    Replace(values, new PendulumIntegerValue(PawnBlackboard.ActionFlagsField, actionFlags));

                    break;
                case PawnBlackboard.MovementStateSlot:
                    values.Add(new PendulumIntegerValue(PawnBlackboard.PositionXField, Quantize(motion.Position.X)));
                    values.Add(new PendulumIntegerValue(PawnBlackboard.PositionYField, Quantize(motion.Position.Y)));
                    values.Add(new PendulumIntegerValue(PawnBlackboard.PositionZField, Quantize(motion.Position.Z)));
                    Replace(values, Velocity(PawnBlackboard.VelocityXField, motion.Velocity.X));
                    Replace(values, Velocity(PawnBlackboard.VelocityYField, motion.Velocity.Y));
                    Replace(values, Velocity(PawnBlackboard.VelocityZField, motion.Velocity.Z));
                    if (motion.Character is { } character)
                    {
                        Replace(values, new PendulumIntegerValue(PawnBlackboard.CharacterStanceField, (ulong)character.MovementStance));
                        Replace(values, new PendulumIntegerValue(PawnBlackboard.LocoModeField, (ulong)character.MovementLocomotion));
                        Replace(values, new PendulumIntegerValue(PawnBlackboard.ActiveNodeSlotField, (ulong)nodeSlots.Slot(character.Nodes.ActiveSlot)));
                        if (character.UnknownMovementVector is { } vector)
                        {
                            Replace(values, new PendulumIntegerValue(PawnBlackboard.UnknownMovementVectorXField, vector.X));
                            Replace(values, new PendulumIntegerValue(PawnBlackboard.UnknownMovementVectorXField + 1, vector.Y));
                            Replace(values, new PendulumIntegerValue(PawnBlackboard.UnknownMovementVectorXField + 2, vector.Z));
                        }

                        ulong movementFlags = IntegerOf(values, PawnBlackboard.MovementFlagsField) ?? 0;
                        DownedCharacter? down = character.Downed is { Exited: false } lying ? lying : null;
                        movementFlags = character.OnCrouchedCapsule ? movementFlags | PawnBlackboard.CrouchedMovementFlag : movementFlags & ~PawnBlackboard.CrouchedMovementFlag;
                        Replace(values, new PendulumIntegerValue(PawnBlackboard.MovementFlagsField, down is { ClipFlag: true }
                            ? movementFlags | PawnBlackboard.UnknownDeathClipMovementFlag
                            : movementFlags & ~PawnBlackboard.UnknownDeathClipMovementFlag));
                        if (character.Body is { } body)
                        {
                            bool inAir = down?.InAir ?? body is { Airborne: true, Touching: false };
                            Replace(values, new PendulumIntegerValue(PawnBlackboard.RoughMovementModeField, (ulong)(inAir ? RoughMovementMode.Air : RoughMovementMode.Ground)));
                            Replace(values, new PendulumIntegerValue(PawnBlackboard.SurfaceTypeField, (ulong)body.Ground.Surface));
                            Replace(values, new PendulumQuaternionValue(PawnBlackboard.GroundNormalField, GroundNormal(body.Ground.Normal)));
                            if (!body.Airborne)
                            {
                                Replace(values, GroundDistance(body.GroundDistance));
                                ulong traced = IntegerOf(values, PawnBlackboard.MovementFlagsField)!.Value;
                                Replace(values, new PendulumIntegerValue(PawnBlackboard.MovementFlagsField, body.FeetUnderGround
                                    ? traced | PawnBlackboard.FeetUnderGroundMovementFlag
                                    : traced & ~PawnBlackboard.FeetUnderGroundMovementFlag));
                            }
                        }
                    }

                    PendulumQuaternionField facing = (PendulumQuaternionField)s_movementFields[PawnBlackboard.FacingField];
                    if (motion.Held is { } seat)
                    {
                        Replace(values, new PendulumQuaternionValue(PawnBlackboard.FacingField, PendulumRotations.FromComponents(seat.X, seat.Y, seat.Z, seat.W, facing)));
                    }
                    else if (motion.Yaw is { } yaw)
                    {
                        Replace(values, new PendulumQuaternionValue(PawnBlackboard.FacingField, PendulumRotations.FromYaw(yaw, facing)));
                    }

                    break;
                case PawnBlackboard.InteractorSlot when focus != 0 || interaction is not null || interactionCount != 0:
                    if (focus != 0)
                    {
                        values.Add(new PendulumIntegerValue(PawnBlackboard.FocusedInteractionField, focus));
                    }

                    // A character busy with an interaction cannot use the focused one.
                    ulong interactorFlags = (focus != 0 && interaction is not { Event: LastInteractionEvent.Started or LastInteractionEvent.Restaged } ? PawnBlackboard.CanAccessFocusedInteractionFlag : 0)
                        | (interaction is { ReequipsGun: true } ? PawnBlackboard.ReequipWeaponFlag : 0);
                    if (interactorFlags != 0)
                    {
                        values.Add(new PendulumIntegerValue(PawnBlackboard.InteractorFlagsField, interactorFlags));
                    }

                    if (interaction is { } current)
                    {
                        values.Add(new PendulumIntegerValue(PawnBlackboard.CurrentInteractionField, current.Current));
                        values.Add(new PendulumIntegerValue(PawnBlackboard.LastInteractionEventField, (ulong)current.Event));
                        values.Add(new PendulumIntegerValue(PawnBlackboard.InteractionRequestedTimeField, InteractionTime(current.RequestedAt)));
                        values.Add(new PendulumIntegerValue(PawnBlackboard.AlignmentStartedTimeField, InteractionTime(current.AlignedAt)));
                        values.Add(new PendulumIntegerValue(PawnBlackboard.InteractionStartedTimeField, InteractionTime(current.StartedAt)));
                        values.Add(new PendulumIntegerValue(PawnBlackboard.InteractionSequenceField, 0x80000000UL + current.Sequence));
                        values.Add(new PendulumIntegerValue(PawnBlackboard.InteractionLocationXField, InteractionTime(current.Location.X)));
                        values.Add(new PendulumIntegerValue(PawnBlackboard.InteractionLocationXField + 1, InteractionTime(current.Location.Y)));
                        values.Add(new PendulumIntegerValue(PawnBlackboard.InteractionLocationXField + 2, InteractionTime(current.Location.Z)));
                        if (current.Animation != 0)
                        {
                            values.Add(new PendulumIntegerValue(PawnBlackboard.InteractionAnimationField, current.Animation));
                        }
                    }
                    else if (interactionCount != 0)
                    {
                        // The client numbers its next interaction from here.
                        values.Add(new PendulumIntegerValue(PawnBlackboard.InteractionSequenceField, 0x80000000UL + interactionCount));
                    }

                    break;
                // The held item's forced walk and sprint block, which the inventory state keeps.
                case WeaponProtocol.InventorySlot when motion.Character is { HeldItem: { } held } holder:
                    ulong inventoryFlags = IntegerOf(values, InventoryStateFields.FlagsField)
                        ?? s_inventoryFlags.Default;
                    Replace(values, new PendulumIntegerValue(InventoryStateFields.FlagsField,
                        (inventoryFlags & ~(InventoryStateFields.ItemForceWalkFlag | InventoryStateFields.ZoomFlag))
                        | (held.ForceWalk ? InventoryStateFields.ItemForceWalkFlag : 0) | (held.Zoom ? InventoryStateFields.ZoomFlag : 0)));
                    if (held.ZoomEndedAt is { } aimEnded)
                    {
                        uint ended = tick - (uint)Math.Round((holder.SimulationSeconds - aimEnded) / PawnBlackboard.TickSeconds);
                        Replace(values, new PendulumIntegerValue(InventoryStateFields.ZoomCancelledTickField, PawnSlideState.TimeBias + (ulong)SnapHookUse.Time(ended + 1)));
                    }

                    Replace(values, new PendulumIntegerValue(InventoryStateFields.BlockSprintFromFireTimerField, (ulong)held.UseSprintBlockTimer));
                    break;
                // The hand item nodes name their items by the installed build's usable index.
                case HandItemFields.RaiderToolHandle:
                    Replace(values, new PendulumIntegerValue(HandItemFields.RaiderToolAssetField, checked((ulong)data.Names.RaiderTool.UsableIndex)));
                    break;
                case WeaponProtocol.UnarmedHandle:
                    Replace(values, new PendulumIntegerValue(HandItemFields.UnarmedAssetField, checked((ulong)data.Names.Unarmed.UsableIndex)));
                    break;
            }

            slots[variable.Slot] = s_initialSlots.TryGetValue(variable, out PendulumSlot? unchanged) && values.SequenceEqual(variable.Values, ReferenceEqualityComparer.Instance) ? unchanged : Slot(variable, values);
        }

        // The movement nodes' own variables in the slots the simulation laid out for them; a slot whose node ended stays empty.
        if (motion.Character is not { } nodes)
        {
            return slots;
        }

        for (int slot = 0; slot < PendulumCodec.SlotCount; slot++)
        {
            if ((nodes.Nodes.LaidOut & (1UL << slot)) == 0)
            {
                continue;
            }

            PendulumSlot node = NodeSlot(data, tick, slot, nodes, nodeSlots, interaction?.Current ?? 0);
            slots[node.Slot] = node;
        }

        return slots;
    }

    private static PendulumSlot Slot(PendulumVariable variable, IReadOnlyList<PendulumValue> values) =>
        new(variable.Slot, variable.Position, variable.Size, variable.DescriptorId, PendulumCodec.Default.Value(variable.DescriptorId, values));

    // A node variable in the slot the client numbers it with (see NodeSlots).
    private static PendulumSlot NodeSlot(GameDataSet data, uint tick, int node, CharacterState character, NodeSlots nodeSlots, ulong interaction)
    {
        NodeLayout layout = character.Nodes;
        int slot = nodeSlots.Slot(node);
        int position = nodeSlots.Position(slot);
        if (WallNodeValues.Slot(layout, node, slot, position, nodeSlots, data.Movement.Graph) is { } wall)
        {
            return wall;
        }

        if (node == layout.GroundSlot || node == (layout.WallRun?.Ground ?? -1) || (layout.VaultEntrySlot >= 0 && node == layout.VaultEntrySlots.From))
        {
            return new PendulumSlot(slot, position, 1, PawnGroundNodeState.DescriptorId,
                PendulumCodec.Default.Value(PawnGroundNodeState.DescriptorId, character.GroundNode.Values()));
        }

        if (node == layout.TransitionSlot)
        {
            List<PendulumValue> transition =
            [
                new PendulumIntegerValue(PawnTransitionState.UnknownField0, data.Movement.Graph.Transition(layout.Transition switch
                {
                    NodeTransition.SlideExit => CharacterGraphTransitionKind.SlideExit,
                    NodeTransition.DodgeRollExit => layout.Ram is null ? CharacterGraphTransitionKind.DodgeRollExit : CharacterGraphTransitionKind.RamExit,
                    NodeTransition.VaultExit => CharacterGraphTransitionKind.VaultExit,
                    NodeTransition.VaultJumpExit => CharacterGraphTransitionKind.VaultJumpExit,
                    NodeTransition.VaultJumpLanding => CharacterGraphTransitionKind.VaultJumpLanding,
                    NodeTransition.WallRunExit => CharacterGraphTransitionKind.WallRunExit,
                    _ => CharacterGraphTransitionKind.SlideEntry,
                })),
                new PendulumIntegerValue(PawnTransitionState.StartTimeField, PawnSlideState.TimeBias + ((ulong)layout.TransitionStart * PawnBlackboard.TimePerTick)),
                new PendulumIntegerValue(PawnTransitionState.FromSlotField, (ulong)nodeSlots.Slot(layout.TransitionSlots.From)),
                new PendulumIntegerValue(PawnTransitionState.ToSlotField, (ulong)nodeSlots.Slot(layout.TransitionSlots.To)),
            ];
            return new PendulumSlot(slot, position, 1, PawnTransitionState.DescriptorId, PendulumCodec.Default.Value(PawnTransitionState.DescriptorId, transition));
        }

        if (node == layout.RollEntrySlot)
        {
            List<PendulumValue> entry =
            [
                new PendulumIntegerValue(PawnTransitionState.UnknownField0, data.Movement.Graph.Transition(CharacterGraphTransitionKind.SlideToDodgeRoll)),
                new PendulumIntegerValue(PawnTransitionState.StartTimeField, PawnSlideState.TimeBias + ((ulong)layout.RollStart * PawnBlackboard.TimePerTick)),
                new PendulumIntegerValue(PawnTransitionState.FromSlotField, (ulong)nodeSlots.Slot(layout.SlideSlot)),
                new PendulumIntegerValue(PawnTransitionState.ToSlotField, (ulong)nodeSlots.Slot(layout.RollSlot)),
            ];
            return new PendulumSlot(slot, position, 1, PawnTransitionState.DescriptorId, PendulumCodec.Default.Value(PawnTransitionState.DescriptorId, entry));
        }

        if (layout.Roll is { } roll && (node == layout.RollSlot || node == layout.RollClipSlot))
        {
            return node == layout.RollSlot
                ? new PendulumSlot(slot, position, 1, PawnDodgeRollState.DescriptorId,
                    PendulumCodec.Default.Value(PawnDodgeRollState.DescriptorId, RollValues(data, tick, layout, roll, nodeSlots)))
                : new PendulumSlot(slot, position, 1, PawnDodgeRollState.ClipDescriptorId,
                    PendulumCodec.Default.Value(PawnDodgeRollState.ClipDescriptorId, RollClipValues(data, roll)));
        }

        if (RamNodeValues.Slot(layout, node, slot, position, nodeSlots, data.Movement.Graph) is { } ramming)
        {
            return ramming;
        }

        if (DeathNodeValues.Slot(character, node, slot, position, nodeSlots, data.Movement.Graph) is { } down)
        {
            return down;
        }

        if (InteractNodeValues.Slot(layout, node, slot, position, nodeSlots, interaction, data.Movement.Graph) is { } interacting)
        {
            return interacting;
        }

        if (VaultNodeValues.Slot(layout, node, slot, position, nodeSlots, data.Movement.Graph) is { } vaulting)
        {
            return vaulting;
        }

        if (HeavyLandingNodeValues.Slot(layout, node, slot, position, nodeSlots, data.Movement.Graph) is { } landing)
        {
            return landing;
        }

        if (KnockbackNodeValues.Slot(layout, node, slot, position, nodeSlots, data.Movement.Graph) is { } pushed)
        {
            return pushed;
        }

        if (node == layout.SlideSlot && (character.Slide ?? layout.Slide) is { } slide)
        {
            return new PendulumSlot(slot, position, 1, PawnSlideState.DescriptorId,
                PendulumCodec.Default.Value(PawnSlideState.DescriptorId, SlideValues(tick, slide, character.Body is { Airborne: true, Touching: false })));
        }

        return new PendulumSlot(slot, position, 1, null, []);
    }

    // While an immobilizing interaction lines up or runs, the persistent action layer holds the interaction tags; while the
    // interact node holds the character, the node's own tags. A character that was down gives up the downed node's once the
    // interact node has taken over.
    private static void HoldInteractionTags(List<PendulumValue> values, GameDataSet data, PawnInteraction? interaction, NodeLayout? nodes)
    {
        GraphStateFlags graphFlags = data.Names.GraphFlags;
        ulong nodeTags = nodes is { } layout ? InteractNodeValues.GraphTags(data, layout) : 0;
        bool immobilized = interaction is { Immobilizes: true, Event: LastInteractionEvent.AlignmentStarted or LastInteractionEvent.Started or LastInteractionEvent.Restaged };
        if (!immobilized && nodeTags == 0)
        {
            return;
        }

        ulong flags = IntegerOf(values, PawnBlackboard.GraphTagsField) ?? 0;
        ulong ended = nodes is { Interact: { EnteredDowned: true, Entry: < 0, Exit: < 0 } } ? graphFlags.DownedNodeTags | graphFlags.DownedKnockbackBlock : 0;
        Replace(values, new PendulumIntegerValue(PawnBlackboard.GraphTagsField, (flags & ~ended) | nodeTags | (immobilized ? graphFlags.InteractionTags : 0)));
        if (!immobilized)
        {
            return;
        }

        ulong upper = IntegerOf(values, PawnBlackboard.GraphUpperTagsField) ?? 0;
        Replace(values, new PendulumIntegerValue(PawnBlackboard.GraphUpperTagsField, upper | graphFlags.InteractionUpperTags));
    }

    // The roll node's variable: its start, when the body touches the ground (and whether it has), its clip node's slot.
    private static List<PendulumValue> RollValues(GameDataSet data, uint tick, NodeLayout layout, DodgeRollState roll, NodeSlots nodeSlots)
    {
        DodgeRollSequence sequence = data.Movement.DodgeRoll(roll.Kind);
        ulong contact = PawnDodgeRollState.ContactTime(sequence.ContactAnimationSeconds, sequence.Speed);
        bool touched = (ulong)(tick - layout.RollStart) * PawnBlackboard.TimePerTick >= contact;
        return
        [
            new PendulumIntegerValue(PawnDodgeRollState.UnknownField0, PawnDodgeRollState.UnknownField0Value),
            new PendulumIntegerValue(PawnDodgeRollState.StartTimeField, PawnSlideState.TimeBias + ((ulong)layout.RollStart * PawnBlackboard.TimePerTick)),
            new PendulumIntegerValue(PawnDodgeRollState.ContactTimeField, PawnSlideState.TimeBias + contact),
            new PendulumIntegerValue(PawnDodgeRollState.FlagsField, touched ? PawnDodgeRollState.BodyContactFlag : 0),
            new PendulumIntegerValue(PawnDodgeRollState.ClipSlotField, (ulong)nodeSlots.Slot(layout.RollClipSlot)),
        ];
    }

    // The roll's clip node variable: the roll's fixed heading and its variant.
    private static List<PendulumValue> RollClipValues(GameDataSet data, DodgeRollState roll) =>
    [
        new PendulumQuaternionValue(PawnDodgeRollState.ClipOrientationField,
            PendulumRotations.FromYaw(Math.Atan2(roll.Direction.Y, roll.Direction.X), s_rollOrientation)),
        new PendulumIntegerValue(PawnDodgeRollState.ClipUnknownField1,
            PawnDodgeRollState.ClipUnknownField1Value(roll.Kind, data.Movement.Graph.FirstClip(CharacterGraphClips.DodgeRoll))),
    ];

    // The slide's own variable; on the press tick it holds its initial values apart from the slide's start.
    private static List<PendulumValue> SlideValues(uint tick, SlideState slide, bool falling)
    {
        List<PendulumValue> start =
        [
            new PendulumIntegerValue(PawnSlideState.UnknownField6, PawnSlideState.UnknownField6Value),
            new PendulumIntegerValue(PawnSlideState.StartTimeField, PawnSlideState.TimeBias + ((ulong)slide.StartFrame * PawnBlackboard.TimePerTick)),
        ];
        if (slide.Ticks == 0)
        {
            return start;
        }

        return
        [
            .. start,
            Centered(s_slideFields, PawnSlideState.InitialDirectionXField, slide.InitialVelocity.X),
            Centered(s_slideFields, PawnSlideState.InitialDirectionXField + 1, slide.InitialVelocity.Y),
            Centered(s_slideFields, PawnSlideState.InitialDirectionXField + 2, slide.InitialVelocity.Z),
            Scaled(PawnSlideState.CurrentMaxMoveSpeedField, slide.MaximumSpeed / PawnSlideState.MaxMoveSpeedRange),
            Scaled(PawnSlideState.SlowDownAmountField, slide.Slowdown),
            new PendulumIntegerValue(PawnSlideState.FlagsField, (tick - slide.StartFrame >= PawnSlideState.ConsumedSprintInputTicks ? PawnSlideState.ConsumedSprintInputFlag : 0)
                | (falling ? PawnSlideState.FallingFlag : 0)),
        ];
    }

    // The action state's clock: it stops on a slide's third tick and stays there to the slide's finishing tick.
    private static ulong ActionClock(uint tick, SlideState? slide)
    {
        uint clocked = slide is { Ticks: >= SlideClockStopTicks } sliding ? sliding.StartFrame + SlideClockStopTicks - 1 : tick;
        return ((ulong)(clocked - 1) * PawnBlackboard.TimePerTick) + 1;
    }

    // The action state's timer that starts when a slide has consumed the sprint input.
    private static ulong SlideSprintTimer(SlideState? slide)
    {
        if (slide is not { Ticks: >= PawnSlideState.ConsumedSprintInputTicks } sliding)
        {
            return 0;
        }

        ulong elapsed = (ulong)(sliding.Ticks - PawnSlideState.ConsumedSprintInputTicks) * PawnBlackboard.TimePerTick;
        return elapsed < PawnBlackboard.ActionBlockTimerValue ? PawnBlackboard.ActionBlockTimerValue - elapsed : 0;
    }

    /// <summary>A component of a vector on the scale the game gives vectors without one of their own, around zero.</summary>
    /// <param name="fields">The descriptor's fields.</param>
    /// <param name="field">The component's field.</param>
    /// <param name="value">The component.</param>
    /// <returns>The value.</returns>
    internal static PendulumIntegerValue Centered(IReadOnlyList<PendulumField> fields, int field, double value)
    {
        PendulumScalarField scalar = (PendulumScalarField)fields[field];
        double quantized = Math.Round((value + PawnSlideState.InitialDirectionRange) * (scalar.Maximum - 1) / (2 * PawnSlideState.InitialDirectionRange), MidpointRounding.ToEven);
        return new PendulumIntegerValue(field, (ulong)Math.Clamp(quantized, 0, scalar.Maximum - 1));
    }

    // A slide-state share of its field's range from zero.
    private static PendulumIntegerValue Scaled(int field, double share)
    {
        PendulumScalarField scalar = (PendulumScalarField)s_slideFields[field];
        return new PendulumIntegerValue(field, (ulong)Math.Clamp(Math.Round(share * (scalar.Maximum - 1)), 0, scalar.Maximum - 1));
    }

    /// <summary>Writes a frame body coded against the previous frame.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="state">The frame's state.</param>
    /// <param name="previous">The previous frame's state (empty for the reset frame).</param>
    /// <param name="codec">The codec: the owner's (default) or <see cref="PendulumCodec.Others"/> for other clients.</param>
    public static void Write(BitWriter writer, IReadOnlyDictionary<int, PendulumSlot> state, IReadOnlyDictionary<int, PendulumSlot> previous,
        PendulumCodec? codec = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        (codec ?? PendulumCodec.Default).WriteFrame(writer, state.Values, previous);
    }

    /// <summary>
    /// A frame's state with the slots its baseline holds and it does not name. A frame cannot take a slot out of the
    /// client's layout: the client keeps what its baseline has in a slot the frame does not name. A slot whose variable
    /// ended (a dropped weapon's, the Snap Hook's pull node) stays laid out without a variable, as the game keeps it.
    /// </summary>
    /// <param name="state">The frame's state.</param>
    /// <param name="baseline">The state of the frame it is coded against.</param>
    /// <returns>
    /// The state to send and to code the next frame against; null when an ended slot shares pages with the state's own
    /// slots, which only a reset frame can clear.
    /// </returns>
    internal static IReadOnlyDictionary<int, PendulumSlot>? WithEndedSlots(IReadOnlyDictionary<int, PendulumSlot> state,
        IReadOnlyDictionary<int, PendulumSlot> baseline)
    {
        PendulumSlot[] ended = [.. baseline.Values.Where(slot => !state.ContainsKey(slot.Slot))];
        if (ended.Length == 0)
        {
            return state;
        }

        HashSet<int> pages = [.. state.Values.SelectMany(slot => Enumerable.Range(slot.Position, slot.Size))];
        if (ended.Any(slot => Enumerable.Range(slot.Position, slot.Size).Any(pages.Contains)))
        {
            return null;
        }

        Dictionary<int, PendulumSlot> kept = new(state);
        foreach (PendulumSlot slot in ended)
        {
            kept[slot.Slot] = slot with { DescriptorId = null, Value = [] };
        }

        return kept;
    }

    // The ground normal's stored rotation. On level ground the body's plane fit leaves float noise far below the
    // terrain's own precision; such a normal is stored as straight up.
    private static PendulumQuaternion GroundNormal(System.Numerics.Vector3 normal)
    {
        PendulumQuaternionField field = (PendulumQuaternionField)s_movementFields[PawnBlackboard.GroundNormalField];
        bool level = Math.Abs(normal.X) < LevelNormalTolerance && Math.Abs(normal.Y) < LevelNormalTolerance;
        return level ? PendulumRotations.FromGroundNormal(0, 0, 1, field) : PendulumRotations.FromGroundNormal(normal.X, normal.Y, normal.Z, field);
    }

    private static void Replace(List<PendulumValue> values, PendulumValue value)
    {
        for (int index = values.Count - 1; index >= 0; index--)
        {
            if (values[index].Field == value.Field)
            {
                values.RemoveAt(index);
            }
        }

        values.Add(value);
    }

    // The integer a field has been given last; null for none.
    private static ulong? IntegerOf(List<PendulumValue> values, int field)
    {
        for (int index = values.Count - 1; index >= 0; index--)
        {
            if (values[index] is PendulumIntegerValue integer && integer.Field == field)
            {
                return integer.Value;
            }
        }

        return null;
    }

    private static void AddBits(List<PendulumValue> values, int field, ulong bits)
    {
        ulong set = IntegerOf(values, field) ?? 0;
        Replace(values, new PendulumIntegerValue(field, set | bits));
    }

    // A velocity component in world units per second, rounded to the nearest step (halves down).
    private static PendulumIntegerValue Velocity(int field, double velocity)
    {
        PendulumScalarField scalar = (PendulumScalarField)s_movementFields[field];
        double quantized = Math.Ceiling(((velocity + PawnBlackboard.VelocityRange) * (scalar.Maximum - 1) / (2 * PawnBlackboard.VelocityRange)) - 0.5);
        return new PendulumIntegerValue(field, (ulong)Math.Clamp(quantized, 0, scalar.Maximum - 1));
    }

    // The height of the feet above the ground on the field's scale, whose ends are the lowest and greatest heights.
    private static PendulumIntegerValue GroundDistance(double distance)
    {
        PendulumScalarField scalar = (PendulumScalarField)s_movementFields[PawnBlackboard.GroundDistanceField];
        double share = (distance - GroundContactParameters.GroundDistanceMinimum)
            / (GroundContactParameters.GroundDistanceMaximum - GroundContactParameters.GroundDistanceMinimum);
        return new PendulumIntegerValue(PawnBlackboard.GroundDistanceField, (ulong)Math.Clamp(Math.Round(share * (scalar.Maximum - 1)), 0, scalar.Maximum - 1));
    }

    // A share from 0 to 1 as a field of the action state.
    private static PendulumIntegerValue ActionShare(int field, double share)
    {
        ulong most = ((PendulumScalarField)s_actionFields[field]).Maximum - 1;
        return new PendulumIntegerValue(field, (ulong)Math.Round(Math.Clamp(share, 0, 1) * most));
    }

    // A world coordinate on the blackboard's position scale. The simulation can carry a character at the edge of the range
    // a little past it, which must not end the players who see it.
    private static ulong Quantize(double world)
    {
        double quantized = Math.Round((world + PawnBlackboard.PositionRange) * ((1 << PositionBits) - 1) / (2 * PawnBlackboard.PositionRange), MidpointRounding.ToEven);
        return (ulong)Math.Clamp(quantized, 0, (1 << PositionBits) - 1);
    }

    // An interactor-state time (seconds on the character's clock) as its quantized field value.
    private static ulong InteractionTime(double seconds)
    {
        const double Middle = 1 << 23;
        double quantized = Math.Round(Middle + (seconds * Middle / PawnBlackboard.InteractionTimeRange));
        return (ulong)Math.Clamp(quantized, 0, (2 * Middle) - 1);
    }
}

/// <summary>An interaction the server runs for the character, as its interactor state shows it.</summary>
/// <param name="Current">The interaction component.</param>
/// <param name="Event">Its last event.</param>
/// <param name="RequestedAt">When it was requested, in seconds on the character's clock.</param>
/// <param name="AlignedAt">When the character started lining up.</param>
/// <param name="StartedAt">When it (or its hold) started.</param>
/// <param name="Sequence">The character's interaction count, this one included.</param>
/// <param name="Location">Where it started, in the space of the interaction's prompt.</param>
/// <param name="Animation">Animation set the character plays for it (0 for none).</param>
/// <param name="Immobilizes">
/// Whether the character holds the interaction tags (<see cref="GraphStateFlags.InteractionTags"/>) while it lines up and
/// runs, as for a search or a breach.
/// </param>
public readonly record struct PawnInteraction(ulong Current, LastInteractionEvent Event, double RequestedAt, double AlignedAt, double StartedAt, uint Sequence,
    Vector3D Location = default, ulong Animation = 0, bool Immobilizes = false)
{
    /// <summary>Whether the gun that was put away for the interaction comes back into the hands when it is over.</summary>
    public bool ReequipsGun { get; init; }
}

/// <summary>
/// How the client numbers the movement nodes' slots: the ground node's initial slot, then the slots after every other
/// variable (a second weapon moves them on by one), with their variables on the pages after the others'.
/// </summary>
/// <param name="FirstSlot">The first node slot after the other variables.</param>
/// <param name="FirstPosition">The first page after the other variables.</param>
internal readonly record struct NodeSlots(int FirstSlot, int FirstPosition)
{
    private static readonly int s_groundPosition = PawnBlackboard.InitialState.First(variable => variable.Slot == PawnGroundNodeState.InitialSlot).Position;

    /// <summary>The node slots after the given variables and laid-out slots without one.</summary>
    public static NodeSlots After(IEnumerable<PendulumVariable> others, IEnumerable<PendulumSlot> empty)
    {
        List<(int Slot, int End)> layout = [.. others.Select(variable => (variable.Slot, variable.Position + variable.Size)),
            .. empty.Select(slot => (slot.Slot, slot.Position + slot.Size))];
        return new NodeSlots(layout.Max(entry => entry.Slot) + 1, layout.Max(entry => entry.End));
    }

    /// <summary>The slot of a node slot as <see cref="NodeLayout"/> numbers it.</summary>
    public int Slot(int node) => node is PawnGroundNodeState.InitialSlot or < 0 ? node : FirstSlot + node - NodeLayout.FirstExtraSlot;

    /// <summary>The page of a node slot's variable.</summary>
    public int Position(int slot) => slot == PawnGroundNodeState.InitialSlot ? s_groundPosition : FirstPosition + slot - FirstSlot;
}
