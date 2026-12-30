using Ares.Raid.World.Actors;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Movement;

/// <summary>The wind of a storm where a character is.</summary>
/// <param name="Indoors">Whether the character is indoors, out of the wind.</param>
/// <param name="Push">The wind's direction, one long, while it pushes the character; else zero.</param>
public readonly record struct CharacterWind(bool Indoors, Vector3D Push)
{
    /// <summary>Whether the wind pushes the character.</summary>
    public bool Blows => Push != default;
}

/// <summary>
/// The wind storm of a raid (<see cref="WindExposure"/>). Each client works out its direction from the session seed and
/// its strength from the raid's time, and moves its own character by them, so the server does the same: the wind on a
/// character depends on nothing but where it stands and when.
/// </summary>
public sealed class StormWind
{
    private const double FullTurn = 360;

    private readonly WindExposure _exposure;
    private readonly IndoorSpaces _indoors;
    private readonly Vector3D _direction;

    /// <summary>Creates the wind of a raid.</summary>
    /// <param name="exposure">How the round's wind blows.</param>
    /// <param name="indoors">The raid's indoor boxes, which it does not reach.</param>
    /// <param name="sessionSeed">The session seed the clients are sent.</param>
    public StormWind(WindExposure exposure, IndoorSpaces indoors, int sessionSeed)
    {
        _exposure = exposure ?? throw new ArgumentNullException(nameof(exposure));
        _indoors = indoors ?? throw new ArgumentNullException(nameof(indoors));
        double yaw = new RandomStream(sessionSeed).FRandRange(0.0, FullTurn) * Math.PI / 180;
        _direction = new Vector3D(Math.Cos(yaw), Math.Sin(yaw), 0);
    }

    /// <summary>Whether the wind is strong at a time.</summary>
    /// <param name="time">World time, in seconds.</param>
    /// <returns>True when it is.</returns>
    public bool StrongAt(double time)
    {
        if (!double.IsFinite(time))
        {
            return false;
        }

        double at = _exposure.Length > 0 ? Math.Max(time, 0) % _exposure.Length : 0;
        return FloatCurve.Evaluate(_exposure.Intensity, at, 1) > WindExposure.StrongAbove;
    }

    /// <summary>The wind on a character.</summary>
    /// <param name="feet">Where it stands.</param>
    /// <param name="crouched">Whether its capsule is the crouched one.</param>
    /// <param name="time">World time, in seconds.</param>
    /// <returns>The wind.</returns>
    public CharacterWind On(Vector3D feet, bool crouched, double time)
    {
        bool indoors = _indoors.IsIndoors(IndoorSpaces.BodyOf(feet, crouched));
        return new CharacterWind(indoors, !indoors && StrongAt(time) ? _direction : default);
    }

    /// <summary>The maximum ground speed of a character in the wind: lower against it, higher along it.</summary>
    /// <param name="maximum">Its maximum speed without wind.</param>
    /// <param name="velocity">Its velocity before the step.</param>
    /// <param name="push">The wind that pushes it (<see cref="CharacterWind.Push"/>).</param>
    /// <returns>The maximum speed.</returns>
    public static double GroundSpeed(double maximum, Vector3D velocity, Vector3D push)
    {
        double speed = Math.Sqrt(Dot(velocity, velocity));
        if (!double.IsFinite(maximum) || push == default || !double.IsFinite(speed) || speed <= 0)
        {
            return maximum;
        }

        double dot = Dot(push, velocity);
        if (!double.IsFinite(dot))
        {
            return maximum;
        }

        double factor = Between(WindMovementParameters.AgainstSpeedFactor, WindMovementParameters.AlongSpeedFactor, dot / speed);
        return (float)(maximum + Math.Clamp((maximum * factor) - maximum, -WindMovementParameters.MostSlowdown, WindMovementParameters.MostSpeedup));
    }

    /// <summary>The velocity of a character off the ground after a step in the wind.</summary>
    /// <param name="velocity">Its velocity after the step without wind.</param>
    /// <param name="push">The wind that pushes it.</param>
    /// <param name="seconds">Duration of the step.</param>
    /// <returns>The velocity.</returns>
    public static Vector3D InAir(Vector3D velocity, Vector3D push, double seconds)
    {
        if (!double.IsFinite(seconds) || seconds <= 0)
        {
            return velocity;
        }

        double gain = WindMovementParameters.AirAcceleration * seconds;
        return new Vector3D(velocity.X + (push.X * gain), velocity.Y + (push.Y * gain), velocity.Z);
    }

    /// <summary>The input of a slide in the wind: weaker against it, stronger along it.</summary>
    /// <param name="input">The slide's input without wind.</param>
    /// <param name="push">The wind that pushes it.</param>
    /// <returns>The input.</returns>
    public static Vector3D SlideInput(Vector3D input, Vector3D push)
    {
        double dot = Dot(input, push);
        if (push == default || !double.IsFinite(dot))
        {
            return input;
        }

        double factor = Between(WindMovementParameters.AgainstSlideFactor, WindMovementParameters.AlongSlideFactor, dot);
        return new Vector3D(input.X * factor, input.Y * factor, input.Z * factor);
    }

    // Maps an alignment from -1 (against the wind) to 1 (along it) onto a range.
    private static double Between(double against, double along, double alignment) => against + ((along - against) * (Math.Clamp(alignment, -1, 1) + 1) / 2);

    private static double Dot(Vector3D a, Vector3D b) => (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z);
}
