namespace Ares.Structs.Game.Movement;

/// <summary>The persistent action layer's scramble state on steep ground (<c>EScrambleState</c>).</summary>
public enum ScrambleState : byte
{
    /// <summary>Neither scrambling nor tumbling.</summary>
    None = 0,

    /// <summary>Scrambling up steep ground, kept up by the sprint.</summary>
    Sustained = 1,

    /// <summary>Scrambling, running out.</summary>
    Decaying = 2,

    /// <summary>Tumbling down steep ground.</summary>
    Tumbling = 3,
}

/// <summary>
/// Scrambling and tumbling on steep ground (<c>UpdateScramblingAndTumbling</c>, <c>ModVelocityVecWithScrambleAndTumble</c>).
/// Ground steeper than <see cref="TriggerDegrees"/> starts a scramble, or a tumble where the node forces one (the death
/// and downed nodes, a dodge roll, a heavy landing and the first tick after a fall do). A sprint keeps the scramble up for
/// <see cref="SustainSeconds"/>, after which it runs out over <see cref="DecaySeconds"/>; without the sprint it runs out at once.
/// A tumble pushes the character down the slope with a force that builds up over time, and the
/// state ends on ground shallower than the trigger angle less <see cref="ScrambleEndMarginDegrees"/> (or
/// <see cref="TumbleEndMarginDegrees"/> while tumbling) and in the air. Timers count pendulum time units
/// (<see cref="PawnBlackboard.TimePerTick"/> per tick).
/// </summary>
public static class ScrambleParameters
{
    /// <summary>Ground slope, in degrees, above which the character scrambles or tumbles.</summary>
    public const double TriggerDegrees = 44.9;

    /// <summary>Seconds a sprint keeps a scramble up without a skill (<c>DurationTicks</c>); steeper ground takes them faster.</summary>
    public const double SustainSeconds = 0.5;

    /// <summary>Seconds over which a scramble the sprint kept up then runs out (<c>DecayTicks</c>), its movement input fading with them.</summary>
    public const double DecaySeconds = 2;

    /// <summary>Friction that brakes a character while its sprint keeps the scramble up.</summary>
    public const double SustainedBrakingFriction = 0.5;

    /// <summary>Braking deceleration of a character while its sprint keeps the scramble up.</summary>
    public const double SustainedBrakingDeceleration = 200;

    /// <summary>Share of its speed that a character scrambling or tumbling up the slope is pushed away from it with when it jumps.</summary>
    public const double JumpPushShare = 0.5;

    /// <summary>Speed from which a tumble that has lasted its time turns into a slide.</summary>
    public const double SlideSpeed = 550;

    /// <summary>How much a tumbling character's dodge roll may point up the slope (cosine, negative uphill) before it is turned back.</summary>
    public const double RollTurnsBack = -0.2;

    /// <summary>Ticks a move that doesn't run the scramble (a slide, a vault over something) leaves it as it was.</summary>
    public const int KeptTicks = 2;

    /// <summary>Margin below <see cref="TriggerDegrees"/> under which a scramble ends.</summary>
    public const double ScrambleEndMarginDegrees = 2;

    /// <summary>Margin below <see cref="TriggerDegrees"/> under which a tumble ends.</summary>
    public const double TumbleEndMarginDegrees = 5;

    /// <summary>Ground slope, in degrees, above which a scramble always becomes a tumble.</summary>
    public const double TumbleDegrees = 65;

    /// <summary>Seconds a tumble's timer starts with (<c>TumbleTicks</c>).</summary>
    public const double TumbleSeconds = 1;

    /// <summary>Slope, in degrees, at which the tumble force is <see cref="MinimumTumbleForce"/>.</summary>
    public const double TumbleForceLowDegrees = 44.9;

    /// <summary>Slope, in degrees, at which the tumble force is <see cref="MaximumTumbleForce"/>.</summary>
    public const double TumbleForceHighDegrees = 65;

    /// <summary>Tumble force (acceleration at full build-up) at <see cref="TumbleForceLowDegrees"/>.</summary>
    public const double MinimumTumbleForce = 6000;

    /// <summary>Tumble force at <see cref="TumbleForceHighDegrees"/>.</summary>
    public const double MaximumTumbleForce = 12000;

    /// <summary>Highest speed a tumble pushes the character to, and the speed its velocity is clamped to.</summary>
    public const double MaximumTumbleSpeed = 800;

    /// <summary>Build-up rate of the tumble force per second, scaled by the slope over <see cref="TumbleForceHighDegrees"/> (at least half).</summary>
    public const double ForceBuildUpRate = 2;

    /// <summary>Lowest share of <see cref="ForceBuildUpRate"/> the slope scales it by.</summary>
    public const double MinimumBuildUpShare = 0.5;

    /// <summary>Squared speed under which a running scramble becomes a tumble.</summary>
    public const double ScrambleStallSpeedSquared = 100;
}
