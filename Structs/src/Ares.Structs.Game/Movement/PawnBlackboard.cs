using Ares.Structs.Game.Pendulum;

namespace Ares.Structs.Game.Movement;

/// <summary>
/// The server pawn's blackboard (sent to the owning client). The client runs its character simulation
/// from these variables and rolls it back to the graph-state tick, so every frame carries its own tick;
/// the first frame also carries the spawn position. The other values are the initial state.
/// </summary>
public static class PawnBlackboard
{
    /// <summary>Slot of the graph-state variable.</summary>
    public const int GraphStateSlot = 0;

    /// <summary>Slot of the skill node's variable (<see cref="Skills.CharacterSkillState"/>).</summary>
    public const int SkillNodeSlot = 3;

    /// <summary>Slot of the movement-state variable.</summary>
    public const int MovementStateSlot = 7;

    /// <summary>Field of the graph-state variable holding the simulation tick, in client input frames.</summary>
    public const int TickField = 2;

    /// <summary>Field of the graph-state variable holding the simulation time (tick times <see cref="TimePerTick"/>).</summary>
    public const int TimeField = 3;

    /// <summary>Field of the movement-state variable holding the quantized world X position.</summary>
    public const int PositionXField = 29;

    /// <summary>Field of the movement-state variable holding the quantized world Y position.</summary>
    public const int PositionYField = 30;

    /// <summary>Field of the movement-state variable holding the quantized world Z position.</summary>
    public const int PositionZField = 31;

    /// <summary>Field of the movement-state variable holding quantized X velocity divided by three (Y and Z follow).</summary>
    public const int VelocityXField = 1;

    /// <summary>Field of the movement-state variable holding quantized Y velocity divided by three.</summary>
    public const int VelocityYField = 2;

    /// <summary>Field of the movement-state variable holding quantized Z velocity divided by three.</summary>
    public const int VelocityZField = 3;

    /// <summary>
    /// World units per second mapped onto each velocity field's range:
    /// quantized = floor((velocity + VelocityRange) * (maximum - 1) / (2 * VelocityRange)).
    /// </summary>
    public const double VelocityRange = 6000.0;

    /// <summary>Duration of one simulation tick in seconds.</summary>
    public const double TickSeconds = 1.0 / 30;

    /// <summary>Field of the movement-state variable holding the character's facing (a rotation about the vertical axis).</summary>
    public const int FacingField = 32;

    /// <summary>Slot of the interactor-state variable (focused and current interaction, interaction phase).</summary>
    public const int InteractorSlot = 9;

    /// <summary>Field of the interactor-state variable holding its flags.</summary>
    public const int InteractorFlagsField = 9;

    /// <summary>
    /// Interactor flag: the character may use its focused interaction. Only the server's simulation sets it;
    /// the client's interaction does not start (and plays no animation) without it.
    /// </summary>
    public const ulong CanAccessFocusedInteractionFlag = 1;

    /// <summary>Interactor flag: the gun put away for the interaction comes back into the hands when it is over.</summary>
    public const ulong ReequipWeaponFlag = 2;

    /// <summary>Field of the interactor-state variable holding the focused interaction.</summary>
    public const int FocusedInteractionField = 12;

    /// <summary>Name of the character's interactor component.</summary>
    public const string InteractorComponentName = "InteractorComponent";

    /// <summary>Field of the interactor-state variable holding the interaction under way.</summary>
    public const int CurrentInteractionField = 13;

    /// <summary>Field of the interactor-state variable holding the last interaction event.</summary>
    public const int LastInteractionEventField = 10;

    /// <summary>Field of the interactor-state variable holding when the interaction was requested.</summary>
    public const int InteractionRequestedTimeField = 0;

    /// <summary>Field of the interactor-state variable holding when the character started lining up.</summary>
    public const int AlignmentStartedTimeField = 1;

    /// <summary>Field of the interactor-state variable holding when the interaction (or its hold) started.</summary>
    public const int InteractionStartedTimeField = 2;

    /// <summary>Field of the interactor-state variable holding where the interaction started, in the space of its prompt (X; Y and Z follow), quantized like the times.</summary>
    public const int InteractionLocationXField = 3;

    /// <summary>Field of the interactor-state variable holding the animation set of the character's last interaction.</summary>
    public const int InteractionAnimationField = 14;

    /// <summary>Field of the interactor-state variable counting the character's interactions.</summary>
    public const int InteractionSequenceField = 8;

    /// <summary>
    /// Range in seconds of the interactor-state times: world time on the character's clock (world time minus the
    /// time offset), quantized over the field's whole range from minus to plus this value.
    /// </summary>
    public const double InteractionTimeRange = 1000000.0;

    /// <summary>Ground normal represented as a quantized rotation.</summary>
    public const int GroundNormalField = 0;

    /// <summary>Ground X velocity divided by three; Y and Z follow.</summary>
    public const int GroundVelocityDiv3XField = 7;

    /// <summary>Packed movement-state flags.</summary>
    public const int MovementFlagsField = 13;

    /// <summary>Broad movement mode.</summary>
    public const int RoughMovementModeField = 15;

    /// <summary>Character posture and traversal state.</summary>
    public const int CharacterStanceField = 17;

    /// <summary>Character locomotion intensity.</summary>
    public const int LocoModeField = 18;

    /// <summary>Physical surface type.</summary>
    public const int SurfaceTypeField = 20;

    /// <summary>Slot of persistent character actions.</summary>
    public const int ActionStateSlot = 2;

    /// <summary>Rotation of the action state; the character's pose turns with it.</summary>
    public const int ActionRotationField = 0;

    /// <summary>Action posture, including slide, air and ladder states.</summary>
    public const int ActionStanceField = 44;

    /// <summary>Action locomotion intensity.</summary>
    public const int ActionLocoModeField = 45;

    /// <summary>Eight-way direction of the movement input the action state follows (<see cref="InputDirection"/>).</summary>
    public const int ActionInputDirectionField = 46;

    /// <summary>
    /// Clock of the action state: the simulation time (<see cref="TimeField"/>) of the tick before the action state's
    /// latest update, plus one.
    /// </summary>
    public const int ActionClockField = 22;

    /// <summary>The character's temperature under a round's cold, from 0 to 1 (warm, the default).</summary>
    public const int ActionTemperatureField = 12;

    /// <summary>How wet the character is, from 0 (dry) to 1.</summary>
    public const int ActionWetnessField = 13;

    /// <summary>How much snow is on the character, from 0 to 1.</summary>
    public const int ActionSnowField = 14;

    /// <summary>How strong the wind blows on the character, from 0 to <see cref="ActionWindIntensityRange"/> (1 by default).</summary>
    public const int ActionWindIntensityField = 16;

    /// <summary>Upper end of the range of <see cref="ActionWindIntensityField"/>.</summary>
    public const double ActionWindIntensityRange = 2;

    /// <summary>The map condition that moves the character (<c>EMapConditionPendulumType</c>).</summary>
    public const int ActionMapConditionField = 42;

    /// <summary>Map condition (<see cref="ActionMapConditionField"/>) of a wind storm: the client lets its wind push the character.</summary>
    public const ulong WindStormMapCondition = 1;

    /// <summary>Map condition (<see cref="ActionMapConditionField"/>) of a round with the Frigate: the client lets the wind on the ship push the character.</summary>
    public const ulong FrigateMapCondition = 2;

    /// <summary>Packed flags of the action state (the persistent action layer's bools).</summary>
    public const int ActionFlagsField = 25;

    /// <summary>Action flag (<see cref="ActionFlagsField"/>) <c>bIsIndoor</c>: the character is indoors, sheltered from a round's cold and wind.</summary>
    public const ulong IndoorsActionFlag = 1UL << 2;

    /// <summary>
    /// Action flag (<see cref="ActionFlagsField"/>) <c>bIsForrestRunning</c>: the character sprints on for free with next to
    /// no stamina left. The server decides it. Its place is the one of the layer's bools in declaration order.
    /// </summary>
    public const ulong FumesActionFlag = 1UL << 0;

    /// <summary>
    /// Timer (simulation time units) <c>BlockStaminaRegenAfterForrestRunTimerTicks</c>: how long a run on fumes still keeps
    /// the stamina from recharging. The server decides it.
    /// </summary>
    public const int FumesRechargeBlockField = 28;

    /// <summary><c>ScrambleState</c>: whether the character scrambles up or tumbles down steep ground (<see cref="Movement.ScrambleState"/>).</summary>
    public const int ScrambleStateField = 41;

    /// <summary>Timer (simulation time units) <c>ScrambleStateTimer</c> of a scramble or a tumble.</summary>
    public const int ScrambleTimerField = 29;

    /// <summary><c>ScrambleDecayTicks</c>: the last part of that timer, over which a scramble runs out.</summary>
    public const int ScrambleDecayField = 30;

    /// <summary><c>SlopeForceIncrement</c>: how far the force that pushes the character down a slope has built up, from zero to one over the field's range.</summary>
    public const int SlopeForceField = 10;

    /// <summary><c>FlowStateMeter</c>: how full the flow meter is (<see cref="FlowStateParameters"/>), from zero to one over the field's range.</summary>
    public const int FlowMeterField = 20;

    /// <summary>
    /// Action flag (<see cref="ActionFlagsField"/>) <c>bIsExhausted</c>: the character ran out of stamina and has not
    /// recovered enough of it yet. The server decides it; the graph tag <c>Status.Exhausted</c> copies it every tick.
    /// </summary>
    public const ulong ExhaustedActionFlag = 1UL << 1;

    /// <summary>
    /// Action flag (<see cref="ActionFlagsField"/>) set while the inventory had an equip target on the previous tick: from
    /// the tick after an equip request to the tick the item in hand changes.
    /// Likely <c>FPendulumMoodState.bLastEquipped</c>.
    /// </summary>
    public const ulong EquipPendingActionFlag = 1UL << 6;

    /// <summary>
    /// Action flag (<see cref="ActionFlagsField"/>) <c>bTickAttachedLeft</c>: a Tick holds on to the character's left
    /// shoulder. Its place, like that of the two after it, is the one of the layer's bools in declaration order.
    /// </summary>
    public const ulong TickLeftActionFlag = 1UL << 7;

    /// <summary>Action flag (<see cref="ActionFlagsField"/>) <c>bTickAttachedRight</c>: a Tick holds on to the character's right shoulder.</summary>
    public const ulong TickRightActionFlag = 1UL << 8;

    /// <summary>Action flag (<see cref="ActionFlagsField"/>) <c>bTickAttachedFront</c>: a Tick holds on to the character's face.</summary>
    public const ulong TickFrontActionFlag = 1UL << 9;

    /// <summary>Strength of the movement input the action state keeps, over the field's range from zero to one.</summary>
    public const int ActionInputStrengthField = 17;

    /// <summary>Timer (simulation time units) after a vault request during which a vault may still start.</summary>
    public const int VaultCancelTimerField = 37;

    /// <summary>
    /// Timer (simulation time units) blocking the sprint input: <see cref="ActionBlockTimerValue"/> on the tick a slide
    /// has consumed the sprint input, then <see cref="TimePerTick"/> less each tick, down to zero.
    /// </summary>
    public const int BlockSprintInputTimerField = 38;

    /// <summary>Timer (simulation time units) blocking the crouch input.</summary>
    public const int BlockCrouchInputTimerField = 39;

    /// <summary>
    /// Timer (simulation time units) blocking item use after a sprint: <see cref="ActionBlockTimerValue"/> from a ground
    /// sprint's second tick, then <see cref="TimePerTick"/> less each tick after the sprint, down to zero.
    /// </summary>
    public const int BlockItemFromSprintTimerField = 40;

    /// <summary>Value the action state's block timers start from.</summary>
    public const ulong ActionBlockTimerValue = 120;

    /// <summary>
    /// Field of the movement state holding the height of the feet above the ground as the last ground trace measured it:
    /// the field's range maps onto <see cref="GroundContactParameters.GroundDistanceMinimum"/> to
    /// <see cref="GroundContactParameters.GroundDistanceMaximum"/>.
    /// </summary>
    public const int GroundDistanceField = 11;

    /// <summary>Field of the movement state holding the slot of the active movement node's variable (a running transition's first).</summary>
    public const int ActiveNodeSlotField = 14;

    /// <summary>
    /// Field of the movement state holding the X component of an unknown velocity (Y and Z follow), quantized like the
    /// velocity; the simulation keeps it unchanged.
    /// </summary>
    public const int UnknownMovementVectorXField = 4;

    /// <summary>Movement flag (<see cref="MovementFlagsField"/>) set while the character crouches or slides.</summary>
    public const ulong CrouchedMovementFlag = 1UL << 1;

    /// <summary>Movement flag (<see cref="MovementFlagsField"/>) set while the last ground trace found the character's feet under the ground.</summary>
    public const ulong FeetUnderGroundMovementFlag = 1UL << 6;

    /// <summary>Unknown movement flag (<see cref="MovementFlagsField"/>), set while the death node plays its animation.</summary>
    public const ulong UnknownDeathClipMovementFlag = 1UL << 7;

    /// <summary>Graph-state tag word holding the tracked tags 0–63 (<see cref="GraphTagBit.Word"/> 0).</summary>
    public const int GraphTagsField = 7;

    /// <summary>First graph-state tag mask word: field + <see cref="GraphTagBit.Word"/> masks that tag word.</summary>
    public const int GraphTagMaskField = 5;

    /// <summary>Graph-state tag word holding the tracked tags from 64 (<see cref="GraphTagBit.Word"/> 1).</summary>
    public const int GraphUpperTagsField = 8;

    /// <summary>Simulation time units per tick.</summary>
    public const int TimePerTick = 20;

    /// <summary>Simulation time units per second.</summary>
    public const int TimePerSecond = 600;

    /// <summary>
    /// Field of the graph-state variable holding the character's time offset: its simulation time plus this offset
    /// is the server's time (the time server packets carry), in simulation time units. Clients place other
    /// characters' frames on the server's clock with it. The field's default is an offset of zero.
    /// </summary>
    public const int TimeOffsetField = 4;

    /// <summary>The game moves a character's time offset in steps of this many time units.</summary>
    public const int TimeOffsetStep = 3 * TimePerTick;

    /// <summary>
    /// World units mapped onto the 24-bit position range around the origin:
    /// quantized = round((world + PositionRange) * (2^24 - 1) / (2 * PositionRange)).
    /// </summary>
    public const double PositionRange = 800000.0;

    /// <summary>Initial variables, by slot. Per-frame fields are left at their defaults.</summary>
    public static IReadOnlyList<PendulumVariable> InitialState { get; } =
    [
        new(0, 0, 1, 81, [
            new PendulumIntegerValue(0, 2147483648UL),
            new PendulumIntegerValue(1, 2147483649UL),
            new PendulumIntegerValue(4, 2147773508UL),
            new PendulumIntegerValue(5, 6845471433603153919UL),
            new PendulumIntegerValue(6, 263882790666367UL),
            new PendulumIntegerValue(7, 536870912UL),
            new PendulumIntegerValue(9, 1UL),
        ]),
        new(1, 1, 1, 71, [
            new PendulumIntegerValue(0, 2147483649UL),
            new PendulumArrayValue(1,
            [
                new PendulumArrayElement(0, [
                    new PendulumIntegerValue(0, 2UL),
                ]),
                new PendulumArrayElement(1, [
                    new PendulumIntegerValue(0, 3UL),
                ]),
                new PendulumArrayElement(2, [
                    new PendulumIntegerValue(0, 4UL),
                ]),
                new PendulumArrayElement(3, [
                    new PendulumIntegerValue(0, 7UL),
                ]),
                new PendulumArrayElement(4, [
                    new PendulumIntegerValue(0, 9UL),
                ]),
            ]),
        ]),
        new(2, 2, 2, 77, [
            new PendulumQuaternionValue(0, new PendulumQuaternion(8U, 9U, 61U, 0U, 1, 0, 1, 2)),
            new PendulumIntegerValue(21, 2147483651UL),
            new PendulumIntegerValue(22, 19261UL),
            new PendulumIntegerValue(45, 3UL),
            new PendulumIntegerValue(46, 6UL),
        ]),
        new(3, 4, 1, 83, [
            new PendulumIntegerValue(0, 2147483671UL),
        ]),
        new(4, 5, 3, 66, [
            new PendulumIntegerValue(4, 4339UL),
            new PendulumIntegerValue(7, 8958UL),
            new PendulumIntegerValue(11, 3277UL),
            new PendulumIntegerValue(12, 8738UL),
            new PendulumIntegerValue(13, 4245UL),
            new PendulumIntegerValue(17, 6554UL),
            new PendulumIntegerValue(18, 6554UL),
            new PendulumIntegerValue(19, 6554UL),
            new PendulumIntegerValue(20, 2621UL),
            new PendulumIntegerValue(21, 1966UL),
            new PendulumIntegerValue(22, 2505UL),
            new PendulumIntegerValue(23, 3277UL),
            new PendulumIntegerValue(32, 2147483672UL),
            new PendulumIntegerValue(33, 2147483708UL),
            new PendulumIntegerValue(37, 3402UL),
            new PendulumIntegerValue(39, 6UL),
            new PendulumIntegerValue(44, 1536UL),
            new PendulumIntegerValue(45, 3UL),
            new PendulumIntegerValue(46, 11UL),
            new PendulumIntegerValue(48, 5UL),
            new PendulumIntegerValue(49, 6UL),
            new PendulumIntegerValue(50, 6UL),
            new PendulumIntegerValue(52, 11UL),
            new PendulumIntegerValue(54, 2UL),
            new PendulumIntegerValue(55, 11UL),
            new PendulumIntegerValue(58, 7UL),
            new PendulumIntegerValue(59, 4UL),
            new PendulumIntegerValue(60, 5UL),
            new PendulumIntegerValue(61, 1UL),
            new PendulumIntegerValue(62, 1UL),
            new PendulumIntegerValue(63, 16UL),
            new PendulumIntegerValue(64, 1UL),
            new PendulumArrayValue(66,
            [
                new PendulumArrayElement(0, [
                    new PendulumIntegerValue(0, 2147483684UL),
                ]),
            ]),
        ]),
        new(5, 8, 1, 72, [
            new PendulumIntegerValue(1, 2147483675UL),
            new PendulumIntegerValue(3, 2147483649UL),
            new PendulumIntegerValue(13, 45UL),
            new PendulumIntegerValue(14, 65535UL),
        ]),
        new(6, 9, 1, 95, [
            new PendulumIntegerValue(1, 2147483674UL),
            new PendulumIntegerValue(3, 2147483649UL),
            new PendulumIntegerValue(7, 852UL),
            new PendulumIntegerValue(8, 65535UL),
        ]),
        new(7, 10, 2, 73, [
            new PendulumQuaternionValue(0, new PendulumQuaternion(10U, 3U, 26U, 0U, 15, 1, 0, 2)),
            new PendulumIntegerValue(1, 1947UL),
            new PendulumIntegerValue(2, 2190UL),
            new PendulumIntegerValue(3, 2078UL),
            new PendulumIntegerValue(11, 179UL),
            new PendulumIntegerValue(12, 2147483650UL),
            new PendulumIntegerValue(13, 76UL),
            new PendulumIntegerValue(14, 8UL),
            new PendulumIntegerValue(18, 3UL),
            new PendulumIntegerValue(20, 26UL),
            new PendulumQuaternionValue(32, new PendulumQuaternion(0U, 0U, 3991U, 0U, 15, 0, 1, 2)),
        ]),
        new(8, 12, 1, 74, [
            new PendulumIntegerValue(0, 8388616UL),
            new PendulumIntegerValue(1, 2046UL),
            new PendulumIntegerValue(2, 1331UL),
            new PendulumIntegerValue(3, 8389446UL),
            new PendulumIntegerValue(4, 2147483652UL),
            new PendulumIntegerValue(5, 2147483648UL),
            new PendulumIntegerValue(8, 2147498328UL),
            new PendulumIntegerValue(9, 2147500408UL),
            new PendulumIntegerValue(12, 6UL),
            new PendulumIntegerValue(13, 6UL),
            new PendulumIntegerValue(14, 3UL),
        ]),
        new(9, 13, 1, 65, [
            new PendulumIntegerValue(6, 2147483670UL),
        ]),
        new(10, 14, 19, 40, [
            new PendulumIntegerValue(1, 7UL),
            new PendulumIntegerValue(2, 30UL),
            new PendulumIntegerValue(4, 8UL),
            new PendulumArrayValue(6,
            [
                new PendulumArrayElement(0, [
                    new PendulumIntegerValue(0, 2147484867UL),
                    new PendulumIntegerValue(1, 5UL),
                    new PendulumIntegerValue(2, 13UL),
                    new PendulumIntegerValue(3, 0UL),
                    new PendulumIntegerValue(4, 5UL),
                ]),
                new PendulumArrayElement(1, [
                    new PendulumIntegerValue(0, 2147484868UL),
                    new PendulumIntegerValue(1, 5UL),
                    new PendulumIntegerValue(2, 6UL),
                    new PendulumIntegerValue(3, 0UL),
                    new PendulumIntegerValue(4, 16UL),
                ]),
                new PendulumArrayElement(2, [
                    new PendulumIntegerValue(0, 2147484869UL),
                    new PendulumIntegerValue(1, 5UL),
                    new PendulumIntegerValue(2, 2UL),
                    new PendulumIntegerValue(3, 0UL),
                    new PendulumIntegerValue(4, 4UL),
                ]),
                new PendulumArrayElement(3, [
                    new PendulumIntegerValue(0, 2147484870UL),
                    new PendulumIntegerValue(1, 5UL),
                    new PendulumIntegerValue(2, 2UL),
                    new PendulumIntegerValue(3, 0UL),
                    new PendulumIntegerValue(4, 1UL),
                ]),
                new PendulumArrayElement(4, [
                    new PendulumIntegerValue(0, 2147484871UL),
                    new PendulumIntegerValue(1, 5UL),
                    new PendulumIntegerValue(2, 2UL),
                    new PendulumIntegerValue(3, 0UL),
                ]),
                new PendulumArrayElement(5, [
                    new PendulumIntegerValue(0, 2147484872UL),
                    new PendulumIntegerValue(1, 1UL),
                    new PendulumIntegerValue(2, 2UL),
                    new PendulumIntegerValue(3, 0UL),
                    new PendulumIntegerValue(4, 4UL),
                ]),
                new PendulumArrayElement(6, [
                    new PendulumIntegerValue(0, 2147484873UL),
                    new PendulumIntegerValue(1, 1UL),
                    new PendulumIntegerValue(2, 2UL),
                    new PendulumIntegerValue(3, 0UL),
                ]),
            ]),
            new PendulumArrayValue(7,
            [
                new PendulumArrayElement(0, [
                    new PendulumIntegerValue(0, 1UL),
                    new PendulumIntegerValue(1, 0UL),
                    new PendulumIntegerValue(2, 16384UL),
                    new PendulumIntegerValue(4, 13568UL),
                    new PendulumIntegerValue(5, 128UL),
                    new PendulumIntegerValue(6, 243UL),
                    new PendulumIntegerValue(8, 21UL),
                    new PendulumIntegerValue(9, 20UL),
                    new PendulumIntegerValue(10, 16UL),
                    new PendulumIntegerValue(11, 5UL),
                ]),
                new PendulumArrayElement(2, [
                    new PendulumIntegerValue(0, 1UL),
                    new PendulumIntegerValue(1, 0UL),
                    new PendulumIntegerValue(2, 16384UL),
                    new PendulumIntegerValue(4, 13570UL),
                    new PendulumIntegerValue(5, 128UL),
                    new PendulumIntegerValue(8, 3UL),
                    new PendulumIntegerValue(9, 0UL),
                    new PendulumIntegerValue(10, 16UL),
                    new PendulumIntegerValue(11, 6UL),
                ]),
                new PendulumArrayElement(3, [
                    new PendulumIntegerValue(0, 1UL),
                    new PendulumIntegerValue(1, 0UL),
                    new PendulumIntegerValue(2, 16384UL),
                    new PendulumIntegerValue(4, 13571UL),
                    new PendulumIntegerValue(5, 128UL),
                    new PendulumIntegerValue(8, 45UL),
                ]),
                new PendulumArrayElement(4, [
                    new PendulumIntegerValue(0, 1UL),
                    new PendulumIntegerValue(1, 0UL),
                    new PendulumIntegerValue(2, 16384UL),
                    new PendulumIntegerValue(4, 13572UL),
                    new PendulumIntegerValue(5, 128UL),
                    new PendulumIntegerValue(8, 852UL),
                ]),
                new PendulumArrayElement(5, [
                    new PendulumIntegerValue(0, 36UL),
                    new PendulumIntegerValue(1, 0UL),
                    new PendulumIntegerValue(2, 16384UL),
                    new PendulumIntegerValue(4, 13573UL),
                    new PendulumIntegerValue(5, 128UL),
                    new PendulumIntegerValue(8, 176UL),
                    new PendulumIntegerValue(9, 0UL),
                    new PendulumIntegerValue(10, 16UL),
                ]),
            ]),
        ]),
        new(11, 33, 1, 102, [
            new PendulumIntegerValue(2, 46UL),
            new PendulumIntegerValue(4, 2147483673UL),
            new PendulumIntegerValue(6, 2147483649UL),
            new PendulumIntegerValue(13, 4UL),
            new PendulumIntegerValue(17, 128UL),
            new PendulumIntegerValue(18, 448UL),
            new PendulumIntegerValue(19, 21UL),
            new PendulumIntegerValue(20, 62535UL),
            new PendulumIntegerValue(21, 600UL),
            new PendulumIntegerValue(22, 240UL),
            new PendulumIntegerValue(23, 120UL),
            new PendulumIntegerValue(24, 150UL),
            new PendulumIntegerValue(25, 3000UL),
            new PendulumIntegerValue(26, 360UL),
            new PendulumIntegerValue(27, 20UL),
            new PendulumIntegerValue(29, 20UL),
        ]),
    ];
}

/// <summary>Last interaction event in the interactor-state variable.</summary>
public enum LastInteractionEvent
{
    /// <summary>No interaction.</summary>
    None = 0,

    /// <summary>The player asked to interact.</summary>
    Requested = 1,

    /// <summary>The character lines up with the interaction.</summary>
    AlignmentStarted = 2,

    /// <summary>The interaction (or its hold) runs.</summary>
    Started = 3,

    /// <summary>The hold is over and the interaction stays on (a searched container is open).</summary>
    Restaged = 4,

    /// <summary>The interaction ended successfully.</summary>
    Succeeded = 5,

    /// <summary>The interaction ended unsuccessfully.</summary>
    Failed = 6,
}
