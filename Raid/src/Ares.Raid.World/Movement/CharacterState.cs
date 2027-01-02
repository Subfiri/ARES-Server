using Ares.Common.GameData;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Movement;

/// <summary>Character state after an input frame.</summary>
/// <param name="Frame">Input frame number.</param>
/// <param name="Position">World position of the feet: simulated with <see cref="Body"/>, otherwise the reported one.</param>
/// <param name="Flashlight">Whether the flashlight is enabled.</param>
public readonly record struct CharacterState(uint Frame, Vector3D Position, bool Flashlight)
{
    /// <summary>
    /// Whether the camera is over the left shoulder (<c>Ability.ShoulderSwap</c>). Only the player's swap input
    /// changes it, as in the game's persistent action layer; the server keeps it so its frames do not swap it back.
    /// </summary>
    public bool ShoulderSwapped { get; init; }

    public Vector3D Velocity { get; init; }
    public double Yaw { get; init; }
    public double SimulationSeconds { get; init; }
    public double? MovementStartedAt { get; init; }
    public double? SprintStartedAt { get; init; }
    /// <summary>Stance of the action layer: what the character does, such as a slide.</summary>
    public CharacterStance Stance { get; init; }

    /// <summary>Locomotion of the action layer.</summary>
    public LocoMode Locomotion { get; init; }

    /// <summary>Stance of the movement state: the posture under the action, crouched during a slide.</summary>
    public CharacterStance MovementStance { get; init; }

    /// <summary>Locomotion of the movement state: the ground movement's, kept unchanged while a slide runs.</summary>
    public LocoMode MovementLocomotion { get; init; }

    public bool Shuffling { get; init; }
    public double? SlideStartedAt { get; init; }
    public SlideState? Slide { get; init; }
    public int SlideExitTicks { get; init; }

    /// <summary>The highest speed of the ground or air movement of the last tick that ran it: a sprint's, a walk's or a crouch's, in the wind that blew.</summary>
    public double MovementSpeed { get; init; }

    /// <summary>
    /// The highest horizontal speed the client's reports can give the character, or null while its move sets the speed itself
    /// (a dodge roll, a ram, a heavy landing, a knockback, a wall run, a pull, a rope or a ride). A slide only gets faster than at its
    /// start downhill.
    /// </summary>
    public double? ReachableSpeed => this switch
    {
        { Rolling: true } or { Ramming: true } or { Landing: not null } or { Pushed: true } or { WallRun: not null } or { WallRunExitTicks: > 0 } or { Zipline: not null }
            or { SnapHook.Busy: true } or { GrapplingHook.Hook: { Attached: true } or { Retracting: true } } or { Downed: not null } => null,
        { Slide: { Ticks: > 0 } slide } => SlidesDownhill
            ? slide.MaximumSpeed
            : Math.Max(MovementSpeed, Math.Sqrt((slide.InitialVelocity.X * slide.InitialVelocity.X) + (slide.InitialVelocity.Y * slide.InitialVelocity.Y))),
        _ => MovementSpeed,
    };

    /// <summary>The dodge roll under way, from the tick that starts it to the tick after its last step.</summary>
    public DodgeRollState? Roll { get; init; }

    /// <summary>Whether this tick took the roll's last step; the next tick still moves with the roll's animation.</summary>
    public bool RollFinished { get; init; }

    /// <summary>Ticks of the roll's exit blend taken so far (<see cref="DodgeRollParameters.ExitBlendTicks"/>); 0 while it rolls.</summary>
    public int RollExitTicks { get; init; }

    /// <summary>Whether this tick took a roll step: the character is rolling.</summary>
    public bool Rolling => Roll is { Ticks: > 0 } && RollExitTicks == 0;

    /// <summary>The ram under way, from the tick that starts it to the end of the blend out of it.</summary>
    public RamState? Ram { get; init; }

    /// <summary>Whether this tick took a step of a ram.</summary>
    public bool Ramming => Ram is { Ticks: > 0, ExitTicks: 0 };

    /// <summary>Ticks of the recovery from a heavy landing taken so far, this one included; 0 when none runs.</summary>
    public int HeavyLandingTicks { get; init; }

    /// <summary>The heavy landing under way, from its first step to the end of its hand-over blend.</summary>
    public HeavyLandingState? Landing { get; init; }

    /// <summary>Whether this tick took the landing's last step; the hand-over blend follows.</summary>
    public bool LandingFinished { get; init; }

    /// <summary>Ticks of the landing's hand-over blend taken so far, and how many it has.</summary>
    public (int Taken, int Total) LandingBlend { get; init; }

    /// <summary>Whether the landing's position follows the client's reports because the simulated path left them.</summary>
    public bool LandingFollowed { get; init; }

    /// <summary>The character's latest knockback, which stays known after its end; null before the first and once the character goes down.</summary>
    public KnockbackState? Knockback { get; init; }

    /// <summary>Whether a push moves the character: from a knockback's first tick to the end of the blend out of it.</summary>
    public bool Pushed => Knockback is { } knockback && (knockback.LeftAt is not { } left || Frame - left < KnockbackParameters.ExitTicks);

    /// <summary>When a press that can turn a heavy landing into a recovery roll was last counted, in simulation seconds.</summary>
    public double? RecoveryPressedAt { get; init; }

    /// <summary>Whether the landing-recovery tag is set; heavy landings write it and it keeps its value in between.</summary>
    public bool LandingRecoveryTag { get; init; }

    /// <summary>Air ticks since the take-off of a jump; 0 on the ground or in a fall.</summary>
    public int JumpAirTicks { get; init; }

    /// <summary>Whether the character still crouches from a slide or a dodge roll rather than by its crouch input.</summary>
    public bool CrouchLatched { get; init; }

    /// <summary>The ladder climb under way, while the simulation moves the character along the ladder's line.</summary>
    public LadderState? Ladder { get; init; }

    /// <summary>The ladder tags of this tick's ladder step.</summary>
    public ulong LadderFlags { get; init; }

    /// <summary>Whether the latest ladder step sprinted up the ladder, which drains stamina.</summary>
    public bool LadderSprinting { get; init; }

    /// <summary>
    /// Ticks of a ladder phase played by an animation the simulation does not model (top entry, climbing off the top,
    /// jumping off), the position then the one the client reports; 0 when none runs.
    /// </summary>
    public int LadderFollowedTicks { get; init; }

    /// <summary>Whether the climb's position left the client's reports, after which the body continues from them.</summary>
    public bool LadderDiverged { get; init; }

    /// <summary>The zipline ride the client is on; a landing during it counts only while the ride catches the rider.</summary>
    public ZiplineRide? Zipline { get; init; }

    /// <summary>Ticks the ladder's crouch-input block still lasts after the climb.</summary>
    public int CrouchBlockTicks { get; init; }

    /// <summary>Whether the character is on a ladder or in one of its animated phases.</summary>
    public bool OnLadder => Ladder is not null || LadderFollowedTicks > 0;

    /// <summary>The vault this tick stepped, from the tick that found it to its last step.</summary>
    public VaultState? Vault { get; init; }

    /// <summary>Whether this tick took the vault's last step; the next tick returns to ground or air movement.</summary>
    public bool VaultFinished { get; init; }

    /// <summary>Whether the client asked for a vault this tick and the search found none to play.</summary>
    public bool VaultMissed { get; init; }

    /// <summary>
    /// Ticks the character has vaulted along a path Raid does not know, its position the one its client reports; 0 when
    /// it does not.
    /// </summary>
    public int VaultFollowedTicks { get; init; }

    /// <summary>Whether the character vaults this tick, along a simulated path or a followed one.</summary>
    public bool Vaulting => Vault is not null || VaultFollowedTicks > 0;

    /// <summary>The run up a wall this tick stepped, from its first tick to its last.</summary>
    public WallRunState? WallRun { get; init; }

    /// <summary>Ticks of the blend from a wall run into ground movement taken so far; 0 when none runs.</summary>
    public int WallRunExitTicks { get; init; }

    /// <summary>The Snap Hook's hook, its move target and the pull it gives the character.</summary>
    public SnapHookUse SnapHook { get; init; } = SnapHookUse.None;

    /// <summary>The Grappling Hook's hook, its rope and the character's swing on it.</summary>
    public GrapplingHookUse GrapplingHook { get; init; } = GrapplingHookUse.None;

    /// <summary>
    /// The death and downed nodes' state while the character is down (from its downing to the tick it has stood up), or
    /// null.
    /// </summary>
    public DownedCharacter? Downed { get; init; }

    /// <summary>The scramble state a tick last ran, and that tick.</summary>
    public (ScrambleStatus Status, uint Frame) LastScramble { get; init; }

    /// <summary>
    /// Whether the character scrambles up or tumbles down steep ground. A move that doesn't run the state leaves it for
    /// <see cref="ScrambleParameters.KeptTicks"/>.
    /// </summary>
    public ScrambleStatus Scramble => Frame - LastScramble.Frame <= ScrambleParameters.KeptTicks ? LastScramble.Status : default;

    /// <summary>The wind the tick moved the character in, or null in a raid without a wind storm.</summary>
    public CharacterWind? Wind { get; init; }

    /// <summary>
    /// The velocity of the wind on the Frigate where the tick moved the character, zero where none blows, or null in a raid
    /// without a Frigate that has come down.
    /// </summary>
    public Vector3D? ShipWind { get; init; }

    /// <summary>
    /// Whether the character's capsule is the crouched one, which it is in a slide too. A downed character can lie on it while
    /// its movement state stands.
    /// </summary>
    public bool OnCrouchedCapsule => Downed is { Exited: false } down
        ? down.Crouched
        : Stance is CharacterStance.Crouch or CharacterStance.Slide || MovementStance == CharacterStance.Crouch;

    /// <summary>The graph-state tags of the character's carried load (<see cref="MovementModifiers.GraphTags"/>).</summary>
    public ulong LoadTags { get; init; }

    /// <summary>Whether a melee attack winds up or hits, or a gun bashes, which keeps the character from rolling, vaulting, interacting and equipping.</summary>
    public bool MeleeAttacking { get; init; }

    /// <summary>Whether the gun in hand bashes.</summary>
    public bool Bashing { get; init; }

    /// <summary>Whether a bash of the gun in hand could start.</summary>
    public bool BashAvailable { get; init; }

    /// <summary>Whether a Powered Descender in use works, which keeps gadget power from recharging.</summary>
    public bool DescenderWorks { get; init; }

    /// <summary>Whether that descender keeps the character from vaulting on the next tick.</summary>
    public bool DescenderBlocksVaults { get; init; }

    /// <summary>The graph-state flags the simulation decides (<see cref="GraphStateFlags.Simulated"/>).</summary>
    /// <param name="data">The game data: the graph state tag bits.</param>
    /// <returns>The flags.</returns>
    public ulong GraphFlags(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        GraphTagBits tags = data.Names.GraphTags;
        GraphStateFlags groups = data.Names.GraphFlags;
        ulong flags = (Flashlight ? tags.AbilityFlashlightActive.Mask : 0) | LoadTags
            | (Stamina.Fumes is not null ? tags.AttributeStaminaBlockDrainForrestRun.Mask : 0)
            | (Stamina.RechargeBlockedByFumes ? tags.AttributeStaminaBlockRechargeForrestRun.Mask : 0);
        if (Downed is { Exited: false } down)
        {
            // The death and downed nodes hold their own tags and leave the frozen ones as they were.
            return flags | down.Tags | down.FrozenFlags;
        }

        flags |= ShoulderSwapped ? tags.AbilityShoulderSwap.Mask : 0;
        flags |= Body is { Jumping: true, Touching: false } ? tags.AnimationAbilityJumpStarted.Mask : 0;
        flags |= Body is { JumpRequestedAt: not null } ? tags.AbilityJumpPending.Mask : 0;
        flags |= JumpAirTicks is > 0 and <= AirMovementParameters.JumpTagTicks ? tags.AbilityJump.Mask : 0;
        flags |= MovementLocomotion == LocoMode.Sprinting && !OnLadder ? tags.AbilitySprintActive.Mask : 0;
        flags |= MovementStance == CharacterStance.Crouch && Stance == CharacterStance.Crouch && !CrouchLatched ? tags.AbilityCrouch.Mask : 0;
        if (Stance == CharacterStance.Slide && Slide is { Ticks: > 0 and <= GraphStateFlags.SlideStaminaRechargeBlockedTicks } sliding)
        {
            flags |= tags.AttributeStaminaBlockRechargePendulumMove.Mask
                | (sliding.Ticks >= GraphStateFlags.SlideSprintInputBlockedFirstTick ? tags.AbilityBlockInputSprintPendulumMove.Mask : 0);
        }

        flags |= (Scramble.Active ? groups.Scrambling : 0) | (Scramble.Tumbling ? groups.Tumbling : 0);
        flags |= Rolling ? groups.DodgeRolling : 0;
        flags |= Ramming ? groups.Ramming : 0;
        flags |= HeavyLandingTicks > 0 ? groups.HeavyLandingRecovery : 0;
        flags |= Knockback is { Running: true } ? groups.KnockedBack : 0;
        flags |= Vaulting ? groups.Vaulting : 0;
        flags |= WallRun is not null ? groups.WallRunning : 0;
        flags |= LandingRecoveryTag ? tags.AbilityLandingRecovery.Mask : 0;
        flags |= CrouchBlockTicks > 0 ? tags.AbilityBlockInputCrouchPendulumMove.Mask : 0;
        flags |= HeldItem is { } held
            ? (held.Zoom ? tags.AbilityZooming.Mask : 0) | (held.PrimaryUseTag ? tags.AbilityFirePrimaryPendulumWep.Mask : 0)
                | (held.ReloadBlocked ? tags.AbilityBlockReloadPendulumMove.Mask : 0)
            : 0;
        flags |= MeleeAttacking ? groups.MeleeAttacking : 0;
        flags |= Bashing ? tags.AbilityBlockInputSprintFirearmBash.Mask : 0;
        flags |= (DescenderWorks ? tags.AttributePowerBlockRechargePendulumItem.Mask : 0) | (DescenderBlocksVaults ? tags.AbilityBlockVaultPendulumItem.Mask : 0);
        flags |= SnapHook.Pull is not null ? groups.SnapHookPulling : 0;
        flags |= GrapplingHook.SwingTags;
        flags |= Zipline is { LetGo: false } ? groups.ZiplineRiding : 0;
        return flags | (Ladder is not null ? LadderFlags : LadderFollowedTicks > 0 ? groups.LadderState : 0);
    }

    /// <summary>The graph-state tags from 64 the simulation decides (<see cref="GraphStateFlags.SimulatedUpper"/>).</summary>
    /// <param name="data">The game data: the graph state tag bits.</param>
    /// <returns>The tags.</returns>
    public ulong UpperGraphFlags(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        GraphTagBits tags = data.Names.GraphTags;
        return (GroundNode.SprintBoosted ? tags.UiSkillStateActiveSprintBoost.Mask : 0) | (Exhausted ? tags.StatusExhausted.Mask : 0)
            | (Bashing ? tags.UiSkillStateActiveFirearmBash.Mask : 0) | (BashAvailable ? tags.UiSkillStateAvailableFirearmBash.Mask : 0);
    }

    /// <summary>The character's stamina after the tick (<see cref="CharacterSimulation.StepStamina"/>).</summary>
    public StaminaState Stamina { get; init; } = StaminaState.Full(StaminaProfile.Default);

    /// <summary>How full the flow meter is, from 0 to 1 (<see cref="FlowState"/>); 0 without the skill for it.</summary>
    public double FlowMeter { get; init; }

    /// <summary>
    /// Whether the persistent action layer marks the character exhausted; its tag copies it every tick, and the next tick's
    /// movement reads it.
    /// </summary>
    public bool Exhausted => Stamina.Exhausted;

    /// <summary>
    /// What the held item leaves for the movement (aim, forced walk, sprint blocks), or null while the held item is not
    /// simulated; its tags (<see cref="GraphStateFlags.HeldItem"/>) then keep their initial values.
    /// </summary>
    public HeldItemState? HeldItem { get; init; }

    /// <summary>Whether the character is jumping, falling, landing or recovering from a heavy landing.</summary>
    public bool Unsettled { get; init; }

    /// <summary>The character's body in the level, when the simulation moves it through the level's collision.</summary>
    public BodyState? Body { get; init; }

    /// <summary>The ground-movement node's own variable.</summary>
    public GroundNodeState GroundNode { get; init; } = GroundNodeState.Initial;

    /// <summary>The pawn slots holding the movement nodes' variables.</summary>
    public NodeLayout Nodes { get; init; } = NodeLayout.Initial;

    /// <summary>The stored components of the movement state's unknown velocity (<see cref="PawnBlackboard.UnknownMovementVectorXField"/>), or null for the initial ones.</summary>
    public (ulong X, ulong Y, ulong Z)? UnknownMovementVector { get; init; }

    // Whether the character slides down ground steep enough to speed a slide up.
    private bool SlidesDownhill => Body is { Airborne: false, Ground: { Carries: true, Normal: var normal } }
        && normal.Z < Math.Cos(SlideMovementParameters.SlopeStartDegrees * Math.PI / 180)
        && (normal.X * Velocity.X) + (normal.Y * Velocity.Y) > 0;
}
