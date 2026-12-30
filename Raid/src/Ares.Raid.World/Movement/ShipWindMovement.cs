using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Movement;

/// <summary>
/// What the wind of the Frigate (<see cref="ShipWind"/>) does to a character's velocity: it takes the character's grip on the
/// ground and drives it up to its own speed, off the ground to more than that. It never slows a character that is faster.
/// </summary>
public static class ShipWindMovement
{
    // Movement that nothing slows: that of an animation or a throw.
    private static readonly GroundMovementParameters s_gripless = new(0, BrakingDeceleration: 0, Friction: 0, BrakingFrictionFactor: 0);

    /// <summary>The ground movement of a character in the wind: less friction.</summary>
    /// <param name="ground">Its ground movement without wind.</param>
    /// <param name="wind">The wind's velocity.</param>
    /// <returns>The ground movement.</returns>
    public static GroundMovementParameters Grip(GroundMovementParameters ground, Vector3D wind)
    {
        double speed = Length(wind);
        if (!double.IsFinite(speed) || speed <= FrigateWindParameters.NoWind || ground.Friction <= 0)
        {
            return ground;
        }

        double effect = Effect(speed);
        double friction = double.Lerp(ground.Friction, Math.Min(ground.Friction, FrigateWindParameters.Friction), effect);
        double braking = double.Lerp(ground.Friction, Math.Min(ground.Friction, FrigateWindParameters.BrakingFriction), effect);
        return ground with { Friction = friction, BrakingFrictionFactor = braking * ground.BrakingFrictionFactor / friction };
    }

    /// <summary>
    /// A step of ground movement in the wind; the same as <see cref="FlatGroundMovement.StepVelocity(Vector3D, Vector3D, Vector3D, double, GroundMovementParameters, bool, bool)"/>
    /// without any.
    /// </summary>
    /// <param name="previous">Velocity before the step.</param>
    /// <param name="input">Horizontal movement input.</param>
    /// <param name="groundNormal">Normal of the ground under the character.</param>
    /// <param name="seconds">Duration of the step.</param>
    /// <param name="ground">Its ground movement without wind.</param>
    /// <param name="steerAboveMaximum">Whether input steering is enabled above maximum speed.</param>
    /// <param name="fixBrakingOvershoot">Whether braking overshoot is corrected when accelerating forward.</param>
    /// <param name="wind">The wind's velocity.</param>
    /// <returns>The next velocity in whole units per component.</returns>
    public static Vector3D OnGround(Vector3D previous, Vector3D input, Vector3D groundNormal, double seconds, GroundMovementParameters ground,
        bool steerAboveMaximum, bool fixBrakingOvershoot, Vector3D wind)
    {
        GroundMovementParameters blown = Grip(ground, wind);
        Vector3D velocity = FlatGroundMovement.CalculateVelocity(previous, input, groundNormal, seconds, blown, steerAboveMaximum, fixBrakingOvershoot);
        return FlatGroundMovement.Round(Push(velocity, wind, seconds, blown, input, groundNormal));
    }

    /// <summary>The velocity of a character on the ground after a step in the wind.</summary>
    /// <param name="velocity">Its velocity after the step without the push.</param>
    /// <param name="wind">The wind's velocity.</param>
    /// <param name="seconds">Duration of the step.</param>
    /// <param name="ground">Its ground movement in the wind (<see cref="Grip"/>).</param>
    /// <param name="input">Horizontal movement input: the wind takes some of its push against the wind.</param>
    /// <param name="groundNormal">Normal of the ground under the character.</param>
    /// <returns>The velocity.</returns>
    public static Vector3D Push(Vector3D velocity, Vector3D wind, double seconds, GroundMovementParameters ground, Vector3D input, Vector3D groundNormal)
    {
        double speed = Length(wind);
        if (!double.IsFinite(speed) || speed <= FrigateWindParameters.NoWind || !double.IsFinite(seconds) || seconds <= 0)
        {
            return velocity;
        }

        Vector3D acceleration = FlatGroundMovement.Acceleration(input, groundNormal, ground.Acceleration);
        double against = Math.Max(0, -Dot(acceleration, wind) / speed);
        return Drive(velocity, wind, speed, Strength(speed, ground, seconds) + (FrigateWindParameters.AgainstInputShare * against * Effect(speed) * seconds));
    }

    /// <summary>The velocity of a character off the ground after a step in the wind.</summary>
    /// <param name="velocity">Its velocity after the step without wind.</param>
    /// <param name="wind">The wind's velocity.</param>
    /// <param name="seconds">Duration of the step.</param>
    /// <returns>The velocity.</returns>
    public static Vector3D InAir(Vector3D velocity, Vector3D wind, double seconds)
    {
        Vector3D target = Aloft(wind);
        double speed = Length(target);
        return !double.IsFinite(speed) || speed <= FrigateWindParameters.NoWind || !double.IsFinite(seconds) || seconds <= 0
            ? velocity
            : Drive(velocity, target, speed, Strength(speed, AirMovementParameters.Horizontal(0), seconds));
    }

    /// <summary>The velocity of a thrown character after a step in the wind.</summary>
    /// <param name="velocity">Its velocity after the step without wind.</param>
    /// <param name="wind">The wind's velocity.</param>
    /// <param name="airborne">Whether it is off the ground.</param>
    /// <param name="seconds">Duration of the step.</param>
    /// <returns>The velocity.</returns>
    public static Vector3D Thrown(Vector3D velocity, Vector3D wind, bool airborne, double seconds) =>
        airborne ? InAir(velocity, wind, seconds) : Push(velocity, wind, seconds, s_gripless, default, FlatGroundMovement.Level);

    /// <summary>
    /// The velocity of a character that an animation moves, after a step in the wind: the wind adds to the speed the character
    /// had along it before the step, not to the animation's.
    /// </summary>
    /// <param name="animated">The velocity the animation gives.</param>
    /// <param name="previous">The character's velocity before the step.</param>
    /// <param name="wind">The wind's velocity.</param>
    /// <param name="airborne">Whether it is off the ground.</param>
    /// <param name="seconds">Duration of the step.</param>
    /// <returns>The velocity.</returns>
    public static Vector3D Animated(Vector3D animated, Vector3D previous, Vector3D wind, bool airborne, double seconds)
    {
        Vector3D target = airborne ? Aloft(wind) : wind;
        double speed = Length(target);
        if (!double.IsFinite(speed) || speed <= FrigateWindParameters.NoWind || !double.IsFinite(seconds) || seconds <= 0)
        {
            return animated;
        }

        double own = Dot(animated, target) / speed;
        double gain = (Dot(previous, target) / speed) - own + Drive(speed, seconds);
        return Along(animated, target, Math.Clamp(gain, 0, Math.Clamp(speed - own, 0, speed)) / speed);
    }

    // What a step of wind adds at most: at least what the character's movement would brake at the wind's speed.
    private static double Strength(double speed, GroundMovementParameters parameters, double seconds)
    {
        Vector3D braked = FlatGroundMovement.CalculateVelocity(new Vector3D(speed, 0, 0), default, seconds, parameters, steerAboveMaximum: false, fixBrakingOvershoot: false);
        return Math.Max(speed - braked.X, Drive(speed, seconds));
    }

    private static double Drive(double speed, double seconds) => speed / FrigateWindParameters.SecondsToSpeed * seconds;

    private static Vector3D Drive(Vector3D velocity, Vector3D target, double speed, double push) =>
        Along(velocity, target, Math.Min(push, Math.Max(0, speed - (Dot(velocity, target) / speed))) / speed);

    private static double Effect(double speed) => Math.Clamp(speed / FrigateWindParameters.FullEffectSpeed, 0, 1);

    private static Vector3D Aloft(Vector3D wind) => Along(default, wind, FrigateWindParameters.AirFactor);

    private static Vector3D Along(Vector3D from, Vector3D way, double share) => new(from.X + (way.X * share), from.Y + (way.Y * share), from.Z);

    private static double Length(Vector3D wind) => Math.Sqrt((wind.X * wind.X) + (wind.Y * wind.Y));

    private static double Dot(Vector3D velocity, Vector3D wind) => (velocity.X * wind.X) + (velocity.Y * wind.Y);
}
