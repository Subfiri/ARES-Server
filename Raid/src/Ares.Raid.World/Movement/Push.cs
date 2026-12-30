using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Physics;

namespace Ares.Raid.World.Movement;

/// <summary>
/// A push something gives a character or an ARC: how hard and which way. What pushes says so and nothing else; what the push
/// does is up to the one it hits.
/// </summary>
/// <param name="Strength">How hard it pushes.</param>
/// <param name="Direction">Which way it pushes; its length does not matter.</param>
public readonly record struct Push(ForceMagnitude Strength, Vector3D Direction)
{
    /// <summary>No push.</summary>
    public static Push None { get; } = new(ForceMagnitude.None, default);

    /// <summary>The speed a throw gives, in centimetres per second; the five levels have none.</summary>
    public double Speed { get; init; }

    /// <summary>Whether it throws the one it hits at a speed of its own instead of pushing at one of the five levels.</summary>
    public bool Throws => Strength == ForceMagnitude.Custom;

    /// <summary>Whether it does anything: it goes somewhere, at one of the five levels or at a speed.</summary>
    public bool Counts =>
        double.IsFinite(Direction.X) && double.IsFinite(Direction.Y) && double.IsFinite(Direction.Z)
        && Direction != default
        && (Strength < ForceMagnitude.Custom || (Throws && double.IsFinite(Speed) && Speed > 0));

    /// <summary>A throw.</summary>
    /// <param name="velocity">The velocity it gives, in centimetres per second.</param>
    /// <returns>The push.</returns>
    public static Push Throw(Vector3D velocity)
    {
        double speed = Math.Sqrt((velocity.X * velocity.X) + (velocity.Y * velocity.Y) + (velocity.Z * velocity.Z));
        return double.IsFinite(speed) ? new(ForceMagnitude.Custom, velocity) { Speed = speed } : None;
    }

    /// <summary>The one of two pushes on the same tick that counts: the harder one, the first of equals. A throw is harder than any level.</summary>
    /// <param name="other">The later push.</param>
    /// <returns>The push that counts.</returns>
    public Push Or(Push other) => other.Counts && (!Counts || other.Strength > Strength) ? other : this;
}
