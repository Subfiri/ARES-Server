using Ares.Raid.World.Collision;

namespace Ares.Raid.World.Actors;

/// <summary>
/// How a missile flies that steers by itself (<c>UMissileMovementComponent.CalculateVelocity</c>), whoever fired it. Without a
/// target its push speeds it up the way it flies and gravity pulls it down. With one the push goes toward the target and the
/// missile takes back what leads elsewhere, so much at a time. Once it was near its target it no longer turns back for it.
/// </summary>
/// <param name="gravityZ">What gravity does to it without a target, in centimetres per second squared.</param>
/// <param name="reachedDistance">How near its target it no longer turns back, in centimetres (<c>ReachedTargetDistance</c>).</param>
internal sealed class MissileSteering(double gravityZ, double reachedDistance)
{
    /// <summary>The length of a step, in seconds.</summary>
    public const double StepSeconds = 1.0 / 60;

    /// <summary>Its velocity, in centimetres per second.</summary>
    public Double3 Velocity { get; private set; }

    /// <summary>The way one points that leaves without any speed (unit); any other points the way it flies.</summary>
    public Double3 Facing { get; init; }

    /// <summary>What pushes it, in centimetres per second squared (<c>AccelerationMagnitude</c>).</summary>
    public required double Push { get; set; }

    /// <summary>How fast it takes back what does not lead to its target, in centimetres per second squared (<c>CorrectionMagnitude</c>).</summary>
    public required double Correction { get; set; }

    /// <summary>The fastest it flies, in centimetres per second (<c>MaxSpeedVal</c>).</summary>
    public required double MaxSpeed { get; set; }

    /// <summary>Whether it has a target.</summary>
    public bool HasTarget { get; set; }

    /// <summary>Whether it still turns back for a target it passed.</summary>
    public bool TurnsBack { get; set; } = true;

    /// <summary>Sends it off.</summary>
    /// <param name="velocity">Its velocity, in centimetres per second.</param>
    public void Launch(Double3 velocity) => Velocity = velocity;

    /// <summary>One step: its velocity after it, and whether it lost its target.</summary>
    /// <param name="at">Where it is, in world centimetres.</param>
    /// <param name="target">Where its target is. Without one it does not matter.</param>
    public void Step(Double3 at, Double3 target)
    {
        if (HasTarget)
        {
            Double3 way = target - at;
            double distance = way.Length();
            Double3 toward = way.Normalized();
            if (distance < reachedDistance)
            {
                TurnsBack = false;
            }

            if (TurnsBack || Double3.Dot(toward, Velocity) >= 0)
            {
                // What does not lead to its target it takes back, but only so much at a time.
                Double3 aside = Velocity - (toward * Double3.Dot(toward, Velocity));
                double off = aside.Length();
                double back = Math.Min(off, Correction * StepSeconds);
                Velocity = Velocity + (toward * (Push * StepSeconds)) - (off > 0 ? aside * (back / off) : default);
                Limit();
                return;
            }

            HasTarget = false;
        }

        Double3 ahead = Velocity == default ? Facing : Velocity.Normalized();
        Velocity = Velocity + (ahead * (Push * StepSeconds)) + new Double3(0, 0, gravityZ * StepSeconds);
        Limit();
    }

    // No faster than it can.
    private void Limit()
    {
        double speed = Velocity.Length();
        Velocity = speed > MaxSpeed ? Velocity * (MaxSpeed / speed) : Velocity;
    }
}
