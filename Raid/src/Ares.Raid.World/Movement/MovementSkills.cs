using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Movement;

/// <summary>
/// What a character's skills change in how it moves. Its client predicts all of it, so the simulation has to do the same.
/// The defaults are those of a character without skills; the skills do not change during a raid. What they change in its
/// stamina is in <see cref="StaminaProfile"/>.
/// </summary>
public sealed record MovementSkills
{
    /// <summary>A character without skills.</summary>
    public static MovementSkills None { get; } = new();

    /// <summary>Skill value <c>CrouchMovementSpeedMultiplier</c>: scales crouched movement, but not its first steps (the shuffle).</summary>
    public double CrouchSpeedMultiplier { get; init; } = 1;

    /// <summary>Skill effect <c>EncumberedSprinting</c>: a super-heavy load does not keep the character from sprinting.</summary>
    public bool EncumberedSprinting { get; init; }

    /// <summary>Skill value <c>EncumberedMoveSpeedMultiplier</c>: scales the speeds of a character with a super-heavy load.</summary>
    public double EncumberedMoveSpeedMultiplier { get; init; } = 1;

    /// <summary>Skill value <c>SprintBoostDurationIncrease</c>: seconds a sprint's burst stays at its peak.</summary>
    public double SprintBurstSeconds { get; init; }

    /// <summary>Skill value <c>ScrambleStateDurationIncrease</c>: seconds a sprint keeps a scramble up steep ground up for longer (<see cref="ScrambleMovement"/>).</summary>
    public double ScrambleSeconds { get; init; }

    /// <summary>Skill value <c>SlideFrictionMultiplier</c>.</summary>
    public double SlideFrictionMultiplier { get; init; } = 1;

    /// <summary>Skill value <c>ClimbSpeedMultiplier</c>: scales vaults, and climbing a ladder without sprinting or sliding.</summary>
    public double ClimbSpeedMultiplier { get; init; } = 1;

    /// <summary>Skill value <c>DBNOMovementSpeedMultiplier</c>: scales crawling while downed.</summary>
    public double CrawlSpeedMultiplier { get; init; } = DownedMovementParameters.DefaultSpeedMultiplier;

    /// <summary>Skill effect <c>NinjaRoll</c>: the ordinary dodge roll is the quick one.</summary>
    public bool QuickRoll { get; init; }

    /// <summary>Skill value <c>RecoveryRollHeightAddend</c>: how much higher a fall the character can still roll out of.</summary>
    public double RecoveryRollHeightAddend { get; init; }

    /// <summary>Skill effect <c>FallRecoveryDuration</c>: the character recovers faster from a heavy landing.</summary>
    public bool FastLandingRecovery { get; init; }

    /// <summary>Skill effect <c>FlowState</c>: chained moves fill the character's flow meter (<see cref="FlowState"/>).</summary>
    public bool KeepsFlow { get; init; }

    /// <summary>Skill effect <c>VaultSpring</c>: the character can jump on from the top of what it vaults, and off a wall it runs up.</summary>
    public bool VaultSpring { get; init; }

    /// <summary>Skill effect <c>WallClimb</c>: the character can run up walls (<see cref="WallRunMovement"/>).</summary>
    public bool WallRun { get; init; }

    /// <summary>Skill value <c>WallLeapSpeedMultiplier</c>: scales the horizontal speed of a jump off a wall.</summary>
    public double WallLeapSpeedMultiplier { get; init; } = 1;

    /// <summary>Skill effect <c>Juggernaut</c>: the character can ram others out of a sprint (<see cref="RamMovement"/>).</summary>
    public bool BullRush { get; init; }
}
