using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Movement;

/// <summary>The persistent action layer's scramble state on steep ground.</summary>
/// <param name="State">Scramble or tumble.</param>
/// <param name="Timer">Time units left (<see cref="PawnBlackboard.TimePerTick"/> per tick).</param>
/// <param name="DecayTimer">Time units of the timer during which a scramble runs out.</param>
/// <param name="Force">Share of the tumble force built up, from 0 to 1.</param>
public readonly record struct ScrambleStatus(ScrambleState State = ScrambleState.None, int Timer = 0, int DecayTimer = 0, double Force = 0)
{
    /// <summary>Whether the character was in the air on the tick of this state, so that steep ground makes it tumble on the next.</summary>
    public bool InAir { get; init; }

    /// <summary>Whether the character still tumbles after the tumble's time.</summary>
    public bool TumbleSpent => this is { Tumbling: true, Timer: 0 };

    /// <summary>Whether the character scrambles or tumbles.</summary>
    public bool Active => State != ScrambleState.None;

    /// <summary>Whether the character tumbles.</summary>
    public bool Tumbling => State == ScrambleState.Tumbling;
}

/// <summary>
/// Scrambling and tumbling on steep ground, see <see cref="ScrambleParameters"/>.
/// </summary>
public static class ScrambleMovement
{
    /// <summary>Updates the scramble state for one tick.</summary>
    /// <param name="status">The state before the tick.</param>
    /// <param name="groundNormal">Normal of the ground below.</param>
    /// <param name="forceTumble">Whether ground steeper than the trigger angle starts a tumble at once.</param>
    /// <param name="velocity">The character's velocity.</param>
    /// <param name="inAir">Whether the character is in the air.</param>
    /// <param name="noInput">Whether the movement input has no direction.</param>
    /// <param name="sustainSeconds">How long the character's sprint keeps a scramble up that starts now, or null when it does not sprint.</param>
    /// <param name="again">Whether another movement already updated the state on this tick: the timer then doesn't run down again.</param>
    /// <returns>The state after the tick.</returns>
    public static ScrambleStatus Update(ScrambleStatus status, Vector3D groundNormal, bool forceTumble, Vector3D velocity, bool inAir, bool noInput,
        double? sustainSeconds = null, bool again = false)
    {
        if (inAir)
        {
            return new ScrambleStatus { InAir = true };
        }

        forceTumble = forceTumble || status.InAir;
        double slope = DownedMovement.SlopeDegrees(groundNormal);
        double end = ScrambleParameters.TriggerDegrees - (status.Tumbling ? ScrambleParameters.TumbleEndMarginDegrees : ScrambleParameters.ScrambleEndMarginDegrees);
        ScrambleStatus next = slope < end ? default : status with { InAir = false };
        if (!next.Tumbling)
        {
            bool active = next.Active;
            if (active && next.DecayTimer > 0 && sustainSeconds is null)
            {
                // A scramble the sprint no longer keeps up runs out.
                next = new ScrambleStatus(ScrambleState.Decaying, 0, 0, next.Force);
            }

            bool stalled = active && (next.Force >= 1 || next is { DecayTimer: > 0, Timer: 0 }
                || (velocity.X * velocity.X) + (velocity.Y * velocity.Y) + (velocity.Z * velocity.Z) < ScrambleParameters.ScrambleStallSpeedSquared
                || noInput || Downhill(velocity, groundNormal) > 0);
            if (stalled || slope > ScrambleParameters.TumbleDegrees || (forceTumble && slope > ScrambleParameters.TriggerDegrees))
            {
                next = new ScrambleStatus(ScrambleState.Tumbling, Ticks(ScrambleParameters.TumbleSeconds), 0, next.Force);
            }
        }

        next = again ? next : Drain(next, slope);
        if (next.Active || slope <= ScrambleParameters.TriggerDegrees)
        {
            return next;
        }

        // Without the sprint a scramble starts running out at once.
        int decay = sustainSeconds is null ? 0 : Ticks(ScrambleParameters.DecaySeconds);
        return sustainSeconds is { } sustained
            ? new ScrambleStatus(ScrambleState.Sustained, Ticks(sustained) + decay, decay, next.Force)
            : new ScrambleStatus(ScrambleState.Decaying, 0, 0, next.Force);
    }

    /// <summary>The ground movement of a character that scrambles or tumbles.</summary>
    /// <param name="status">The scramble state.</param>
    /// <param name="ground">Its ground movement without it.</param>
    /// <param name="runningSpeed">Its running speed, which a scramble up the slope doesn't exceed.</param>
    /// <returns>The ground movement.</returns>
    public static GroundMovementParameters Ground(ScrambleStatus status, GroundMovementParameters ground, double runningSpeed) => status switch
    {
        { Tumbling: true } => ground with { MaximumSpeed = ScrambleParameters.MaximumTumbleSpeed },
        { State: ScrambleState.Sustained } => ground with
        {
            MaximumSpeed = Math.Min(ground.MaximumSpeed, runningSpeed),
            BrakingDeceleration = ScrambleParameters.SustainedBrakingDeceleration,
            BrakingFrictionFactor = ScrambleParameters.SustainedBrakingFriction * ground.BrakingFrictionFactor / ground.Friction,
        },
        { DecayTimer: > 0 } => ground with { MaximumSpeed = Math.Min(ground.MaximumSpeed, runningSpeed) },
        _ => ground,
    };

    /// <summary>The movement input of a character whose scramble runs out: it fades with the time left.</summary>
    /// <param name="status">The scramble state.</param>
    /// <param name="input">Horizontal movement input.</param>
    /// <returns>The input to move with.</returns>
    public static Vector3D Input(ScrambleStatus status, Vector3D input)
    {
        if (status is not { State: ScrambleState.Decaying, DecayTimer: > 0 })
        {
            return input;
        }

        double share = status.Timer / (double)status.DecayTimer;
        return new Vector3D(input.X * share, input.Y * share, input.Z * share);
    }

    /// <summary>Whether a tumble that has lasted its time turns into a slide.</summary>
    /// <param name="velocity">The character's velocity.</param>
    /// <returns>True when the character is fast enough.</returns>
    public static bool BecomesSlide(Vector3D velocity) =>
        (velocity.X * velocity.X) + (velocity.Y * velocity.Y) + (velocity.Z * velocity.Z) >= ScrambleParameters.SlideSpeed * ScrambleParameters.SlideSpeed;

    /// <summary>The velocity a jump on steep ground starts from: uphill, a scramble or a tumble pushes the character away from the slope.</summary>
    /// <param name="status">The scramble state.</param>
    /// <param name="groundNormal">Normal of the ground below.</param>
    /// <param name="velocity">The character's velocity.</param>
    /// <returns>The velocity.</returns>
    public static Vector3D TakeOff(ScrambleStatus status, Vector3D groundNormal, Vector3D velocity)
    {
        if (!status.Active || Downhill(velocity, groundNormal) >= 0)
        {
            return velocity;
        }

        Vector3D away = Unit(groundNormal with { Z = 0 });
        double push = ScrambleParameters.JumpPushShare * Math.Sqrt((velocity.X * velocity.X) + (velocity.Y * velocity.Y) + (velocity.Z * velocity.Z));
        return velocity with { X = velocity.X + (away.X * push), Y = velocity.Y + (away.Y * push) };
    }

    /// <summary>The velocity of a dodge roll of a tumbling character: the roll's and the tumble's together, no faster than the tumble.</summary>
    /// <param name="roll">The roll's velocity.</param>
    /// <param name="tumble">The tumble's velocity.</param>
    /// <returns>The velocity.</returns>
    public static Vector3D Roll(Vector3D roll, Vector3D tumble)
    {
        Vector3D both = new(roll.X + tumble.X, roll.Y + tumble.Y, roll.Z + tumble.Z);
        double speed = Math.Sqrt((both.X * both.X) + (both.Y * both.Y) + (both.Z * both.Z));
        double limit = Math.Sqrt((tumble.X * tumble.X) + (tumble.Y * tumble.Y) + (tumble.Z * tumble.Z));
        return speed <= limit ? both : new Vector3D(both.X * limit / speed, both.Y * limit / speed, both.Z * limit / speed);
    }

    /// <summary>Turns a dodge roll that starts up a slope the character tumbles down back from it.</summary>
    /// <param name="direction">The roll's horizontal direction.</param>
    /// <param name="groundNormal">Normal of the ground below.</param>
    /// <returns>The direction to roll on in.</returns>
    public static Vector3D RollDirection(Vector3D direction, Vector3D groundNormal)
    {
        double down = Downhill(direction, groundNormal);
        if (down >= ScrambleParameters.RollTurnsBack)
        {
            return direction;
        }

        Vector3D away = Unit(groundNormal with { Z = 0 });
        Vector3D moving = Unit(direction with { Z = 0 });
        return new Vector3D(moving.X - (2 * down * away.X), moving.Y - (2 * down * away.Y), 0);
    }

    // Runs the timer down by one tick, faster on steeper ground; a sustained scramble starts running out once the timer
    // reaches its decay part.
    private static ScrambleStatus Drain(ScrambleStatus status, double slope)
    {
        if (status.Timer <= 0)
        {
            return status;
        }

        int drain = Math.Max(1, (int)Math.Round(PawnBlackboard.TimePerTick * (slope / ScrambleParameters.TriggerDegrees), MidpointRounding.AwayFromZero));
        ScrambleStatus next = status with { Timer = Math.Max(status.Timer - drain, 0) };
        return next.State == ScrambleState.Sustained && next.Timer <= next.DecayTimer ? next with { State = ScrambleState.Decaying } : next;
    }

    /// <summary>
    /// Pushes a tumbling character down the slope: the force builds up over time, more on steeper ground, and the push
    /// stops at <see cref="ScrambleParameters.MaximumTumbleSpeed"/>.
    /// </summary>
    /// <param name="status">The scramble state.</param>
    /// <param name="groundNormal">Normal of the ground below.</param>
    /// <param name="seconds">Simulation step duration.</param>
    /// <param name="velocity">The velocity before the push.</param>
    /// <returns>The pushed velocity and the state with the force built up.</returns>
    public static (Vector3D Velocity, ScrambleStatus Status) Push(ScrambleStatus status, Vector3D groundNormal, double seconds, Vector3D velocity)
    {
        if ((status.State != ScrambleState.Tumbling && status is not { State: ScrambleState.Decaying, DecayTimer: 0 })
            || !double.IsFinite(seconds) || seconds <= 0
            || !double.IsFinite(groundNormal.X) || !double.IsFinite(groundNormal.Y) || !double.IsFinite(groundNormal.Z))
        {
            return (velocity, status);
        }

        double slope = DownedMovement.SlopeDegrees(groundNormal);
        if (!double.IsFinite(slope))
        {
            return (velocity, status);
        }

        double currentForce = double.IsFinite(status.Force) ? Math.Clamp(status.Force, 0, 1) : 0;
        double force = Math.Min(currentForce + (seconds * ScrambleParameters.ForceBuildUpRate * Math.Max(ScrambleParameters.MinimumBuildUpShare, slope / ScrambleParameters.TumbleForceHighDegrees)), 1);
        double share = Math.Clamp((slope - ScrambleParameters.TumbleForceLowDegrees) / (ScrambleParameters.TumbleForceHighDegrees - ScrambleParameters.TumbleForceLowDegrees), 0, 1);
        double strength = ScrambleParameters.MinimumTumbleForce + (share * (ScrambleParameters.MaximumTumbleForce - ScrambleParameters.MinimumTumbleForce));
        Vector3D direction = Unit(groundNormal with { Z = -groundNormal.Z });
        double along = (velocity.X * direction.X) + (velocity.Y * direction.Y) + (velocity.Z * direction.Z);
        double push = Math.Min(ScrambleParameters.MaximumTumbleSpeed - along, strength * force * seconds);
        Vector3D pushed = new(velocity.X + (direction.X * push), velocity.Y + (direction.Y * push), velocity.Z + (direction.Z * push));
        double speed = Math.Sqrt((pushed.X * pushed.X) + (pushed.Y * pushed.Y) + (pushed.Z * pushed.Z));
        if (speed <= ScrambleParameters.MaximumTumbleSpeed)
        {
            return (pushed, status with { Force = force });
        }

        double scale = ScrambleParameters.MaximumTumbleSpeed / speed;
        return (new Vector3D(pushed.X * scale, pushed.Y * scale, pushed.Z * scale), status with { Force = force });
    }

    // Time units of a duration.
    private static int Ticks(double seconds) => (int)Math.Round(seconds / PawnBlackboard.TickSeconds) * PawnBlackboard.TimePerTick;

    // How much a velocity points along the ground normal's horizontal part (positive: downhill).
    private static double Downhill(Vector3D velocity, Vector3D normal)
    {
        Vector3D moving = Unit(velocity with { Z = 0 });
        Vector3D downhill = Unit(normal with { Z = 0 });
        return (moving.X * downhill.X) + (moving.Y * downhill.Y);
    }

    private static Vector3D Unit(Vector3D vector)
    {
        double length = Math.Sqrt((vector.X * vector.X) + (vector.Y * vector.Y) + (vector.Z * vector.Z));
        return length < 1e-8 ? default : new Vector3D(vector.X / length, vector.Y / length, vector.Z / length);
    }
}
