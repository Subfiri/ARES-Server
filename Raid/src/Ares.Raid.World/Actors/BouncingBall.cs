using System.Numerics;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;

namespace Ares.Raid.World.Actors;

/// <summary>
/// A ball thrown into the level. It falls in fixed steps, so the same throw goes the same way however often the raid
/// advances it, and whoever throws it decides what a surface does to it.
/// </summary>
/// <param name="location">Where it starts, in world centimetres.</param>
/// <param name="velocity">Its velocity there, in centimetres per second.</param>
/// <param name="radius">Its radius, in centimetres.</param>
/// <param name="collision">The map's collision; null for nothing to meet.</param>
/// <param name="damping">The share of its speed the air takes in a second (<c>LinearDamping</c>).</param>
internal sealed class BouncingBall(Vector3D location, Vector3D velocity, double radius, CollisionWorld? collision, double damping = 0)
{
    /// <summary>The length of a step, in seconds.</summary>
    public const double StepSeconds = 1.0 / 30;

    private const double Gravity = 980;

    // Surfaces it can meet in one step, and how far it stays off them, in centimetres.
    private const int MaxContacts = 3;
    private const double Skin = 0.1;
    private const double Still = 1e-6;

    /// <summary>Where it is, in world centimetres.</summary>
    public Vector3D Location { get; private set; } = location;

    /// <summary>Its velocity, in centimetres per second.</summary>
    public Vector3D Velocity { get; private set; } = velocity;

    /// <summary>How many steps a time holds.</summary>
    /// <param name="seconds">The time.</param>
    /// <returns>The whole steps.</returns>
    public static int Steps(double seconds) => !double.IsFinite(seconds) || seconds <= 0 ? 0 : (int)Math.Floor((seconds / StepSeconds) + Still);

    /// <summary>What a surface leaves of a velocity.</summary>
    /// <param name="velocity">The velocity it is met with.</param>
    /// <param name="normal">Its normal (unit), towards the ball.</param>
    /// <param name="bounciness">The share of the speed into it that comes back.</param>
    /// <param name="friction">The speed along it that is lost, as a share of the speed into it that is stopped and thrown back.</param>
    /// <returns>The velocity after it.</returns>
    public static Vector3D Bounced(Vector3D velocity, Vector3 normal, double bounciness, double friction = 0)
    {
        double into = Math.Min((velocity.X * normal.X) + (velocity.Y * normal.Y) + (velocity.Z * normal.Z), 0);
        Vector3D along = new(velocity.X - (normal.X * into), velocity.Y - (normal.Y * into), velocity.Z - (normal.Z * into));
        double speed = ArcRoutes.Distance(along, default);
        double kept = friction > 0 && speed > 0 ? Math.Max(0, 1 + (friction * into * (1 + bounciness) / speed)) : 1;
        double back = -into * bounciness;
        return new Vector3D((along.X * kept) + (normal.X * back), (along.Y * kept) + (normal.Y * back), (along.Z * kept) + (normal.Z * back));
    }

    /// <summary>Pushes it.</summary>
    /// <param name="change">What its velocity changes by, in centimetres per second.</param>
    public void Push(Vector3D change) => Velocity = new Vector3D(Velocity.X + change.X, Velocity.Y + change.Y, Velocity.Z + change.Z);

    /// <summary>Moves it on by one step.</summary>
    /// <param name="touch">
    /// Asked at each surface it meets, once the ball is there, with the surface's normal: the velocity it goes on with, or null
    /// to stay there.
    /// </param>
    /// <returns>Whether it stayed at a surface.</returns>
    public bool Step(Func<Vector3, Vector3D?> touch)
    {
        ArgumentNullException.ThrowIfNull(touch);
        double kept = 1 - (damping * StepSeconds);
        Velocity = new Vector3D(Velocity.X * kept, Velocity.Y * kept, (Velocity.Z - (Gravity * StepSeconds)) * kept);
        double left = StepSeconds;
        for (int contact = 0; contact < MaxContacts && left > Still; contact++)
        {
            Vector3D end = Along(left);
            double length = ArcRoutes.Distance(Location, end);
            if (length < Still)
            {
                return false;
            }

            if (collision?.SweepSphereOut(Location, end, radius, GameCollisionChannels.Minion, CollisionComplexity.Simple) is not { } hit)
            {
                Location = end;
                return false;
            }

            double share = Math.Clamp(hit.Distance / length, 0, 1);
            Vector3D at = Along(left * share);
            Vector3 normal = hit.Normal;
            Location = new Vector3D(at.X + (normal.X * Skin), at.Y + (normal.Y * Skin), at.Z + (normal.Z * Skin));
            if (touch(normal) is not { } onward)
            {
                return true;
            }

            left *= 1 - share;
            Velocity = onward;
        }

        return false;
    }

    private Vector3D Along(double seconds) =>
        new(Location.X + (Velocity.X * seconds), Location.Y + (Velocity.Y * seconds), Location.Z + (Velocity.Z * seconds));
}
