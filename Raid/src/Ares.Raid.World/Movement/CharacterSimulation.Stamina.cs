using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Movement;

/// <summary>The character's stamina, which its movement spends and the exhausted state it decides limits.</summary>
public sealed partial class CharacterSimulation
{
    /// <summary>
    /// The stamina part of a tick, after its movement: what the moves that started cost, the drain of a sprint, the
    /// recharge for what the character does, and whether it is exhausted, which the next tick's movement reads.
    /// </summary>
    /// <param name="before">The character before the tick.</param>
    /// <param name="movement">The tick's movement input.</param>
    /// <param name="vaulted">The vault the simulation moved the character by, also when the client's reports then took over from it.</param>
    /// <param name="profile">The character's stamina profile.</param>
    /// <param name="given">Stamina the character is given on the tick, apart from its recharge.</param>
    /// <param name="melee">The attack of the melee item in hand, or null; what it blocks, it blocks from the next tick on.</param>
    /// <param name="bash">The bash of the gun in hand, or null; it blocks from the next tick on too.</param>
    /// <param name="descender">The Powered Descender in use, or null; what it blocks, it blocks from the next tick on.</param>
    /// <returns>The resulting character state.</returns>
    public CharacterState StepStamina(CharacterState before, MovementInput movement, VaultState? vaulted, StaminaProfile profile, float given = 0,
        MeleeMovement? melee = null, BashMovement? bash = null, DescenderUse? descender = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        DescenderUse? working = descender?.Works(State.Frame) == true ? descender : null;
        double flow = FlowState.Drained(before);
        // A zipline's rider holds on to the line: neither falling nor hanging on a rope, it recharges nothing.
        CharacterStance stance = State.Zipline is not null ? CharacterStance.Uncontrolled : State.Stance;
        bool climbing = DodgeRollMovement.Direction(movement) is not (InputDirection.None or InputDirection.Left or InputDirection.Right);
        StaminaCosts costs = Costs(before, vaulted, profile) with { Melee = melee?.StaminaCost ?? 0, Bash = bash?.StaminaCost ?? 0 };
        StaminaInput input = new(stance, State.Locomotion, Drain(before), costs,
            AimMoving: State.HeldItem is { } held && (held.ForceWalk || held.Zoom),
            Hanging: (stance == CharacterStance.Ladder && !climbing) || State.GrapplingHook.Swing is not null,
            RechargeBlocked: (State.GraphFlags(_data) & _data.Names.GraphTags.AttributeStaminaBlockRechargePendulumMove.Mask) != 0,
            Given: given, FlowCostMultiplier: FlowState.CostMultiplier(flow));
        bool chained = _skills.KeepsFlow
            && (vaulted is { Ticks: 1, Jump: null } or { Jump.Started: true } || (State.Landing is { Recovery: true } landing && landing.StartFrame == State.Frame));
        State = State with
        {
            Stamina = StaminaSimulation.Step(State.Stamina, input, profile),
            FlowMeter = chained ? FlowState.Chained(flow) : flow,
            MeleeAttacking = melee is { BlocksActions: true } || bash is { Running: true },
            Bashing = bash is { Running: true },
            BashAvailable = bash is { Available: true },
            DescenderWorks = working is not null,
            DescenderBlocksVaults = working is { } use && DescenderBlocksVaults(use, before),
        };
        return State;
    }

    /// <summary>The character took damage before the next tick: its flow and its run on fumes end.</summary>
    public void TakeHit() => State = State with { FlowMeter = 0, Stamina = State.Stamina.EndRunOnFumes() };

    // The node whose sprint drain is active: the ladder's while the character sprints up it, else the ground node's while
    // it moves on the ground sprinting. The ground node still runs while a slide or a vault takes over from it, and starts
    // its drain a tick after it takes over again; a heavy landing is assumed to end the same way.
    private StaminaDrainSource? Drain(CharacterState before) => State switch
    {
        { Ladder: not null } => State.LadderSprinting ? StaminaDrainSource.LadderSprint : null,
        { WallRun.Finished: false } => StaminaDrainSource.WallRun,
        { LadderFollowedTicks: > 0 } or { VaultFollowedTicks: > 0 } => null,
        // Also on the tick these end, which they still moved; the ground movement already moves the one after a followed move.
        _ when HeldElsewhere(State) || HeldElsewhere(before) => null,
        { Nodes: { GroundSlot: >= 0, GroundAdded: false }, MovementLocomotion: LocoMode.Sprinting, MovementStance: not CharacterStance.InAir } => StaminaDrainSource.GroundSprint,
        _ => null,
    };

    // Whether something other than the ground movement moves the character, whose locomotion is then an old one.
    private static bool HeldElsewhere(CharacterState state) =>
        state is { Ladder: not null } or { SnapHook.Pull: not null } or { GrapplingHook.Swing: not null } or { Zipline: not null } or { Downed: not null };

    // The costs of the moves that started on this tick. A vault the simulation did not find costs nothing: it does not
    // know what the client crosses. That is an assumption, not the game's rule.
    private StaminaCosts Costs(CharacterState before, VaultState? vaulted, StaminaProfile profile)
    {
        double jump = JumpsOff(before) ? StaminaParameters.JumpCost : 0;
        double vault = vaulted is { Ticks: 1, Jump: null } vaulting && !profile.FreeVaults ? StaminaSimulation.VaultCost(vaulting.Height) : 0;
        double roll = State.Roll is { Ticks: 0 } rolling ? _data.Movement.DodgeRoll(rolling.Kind).StaminaCost : 0;
        double slide = State.Slide is { Ticks: 0 } sliding && sliding.StartFrame == State.Frame ? StaminaParameters.SlideCost : 0;
        double ram = State.Ram is { Ticks: 0 } ? RamParameters.StaminaCost : 0;
        return new StaminaCosts(jump + vault, roll, slide) { Ram = ram, Swing = State.GrapplingHook.StaminaCost };
    }

    // Whether a jump takes off: it acts, and costs, on the last tick on the ground after its press; a character that has
    // left the ground before that jumps at once.
    private bool JumpsOff(CharacterState before) => State.Body switch
    {
        { JumpRequestedAt: { } pressedAt } => State.Frame + 1 == pressedAt + (uint)AirMovementParameters.JumpDelayTicks,
        { Jumping: true } => before.Body is { JumpRequestedAt: { } pressedAt } && State.Frame < pressedAt + (uint)AirMovementParameters.JumpDelayTicks,
        _ => false,
    };
}
