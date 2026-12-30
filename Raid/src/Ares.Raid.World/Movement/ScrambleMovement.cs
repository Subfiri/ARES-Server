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
    /// <summary>Whether the character scrambles or tumbles.</summary>
    public bool Active => State != ScrambleState.None;

    /// <summary>Whether the character tumbles.</summary>
    public bool Tumbling => State == ScrambleState.Tumbling;
}

/// <summary>
/// Scrambling and tumbling on steep ground for a character that does not sprint (the death and downed nodes), see
/// <see cref="ScrambleParameters"/>.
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
    /// <returns>The state after the tick.</returns>
    public static ScrambleStatus Update(ScrambleStatus status, Vector3D groundNormal, bool forceTumble, Vector3D velocity, bool inAir, bool noInput)
    {
        if (inAir)
        {
            return default;
        }

        double slope = DownedMovement.SlopeDegrees(groundNormal);
        double end = ScrambleParameters.TriggerDegrees - (status.Tumbling ? ScrambleParameters.TumbleEndMarginDegrees : ScrambleParameters.ScrambleEndMarginDegrees);
        ScrambleStatus next = slope < end ? default : status;
        if (!next.Tumbling)
        {
            bool active = next.Active;
            if (active && next.DecayTimer > 0)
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

        next = Drain(next, slope);

        // Without the sprint a scramble starts running out at once.
        return !next.Active && slope > ScrambleParameters.TriggerDegrees ? new ScrambleStatus(ScrambleState.Decaying, 0, 0, next.Force) : next;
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
