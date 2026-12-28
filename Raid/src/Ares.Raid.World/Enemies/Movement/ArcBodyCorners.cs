using Ares.Common.Game.Enemies;
using Ares.Raid.World.Collision;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>Where a corner of a body touches something.</summary>
/// <param name="Arm">From the body's centre of mass to the corner, in centimetres.</param>
/// <param name="Normal">The way off what it touches (unit).</param>
/// <param name="Depth">How deep the corner is in it, in centimetres; below 0 it is still that far off.</param>
/// <param name="Moved">How the corner moved in the last step, in centimetres.</param>
internal readonly record struct ArcCornerContact(Double3 Arm, Double3 Normal, double Depth, Double3 Moved);

/// <summary>
/// The corners of a flying ARC's body (<see cref="ArcPhysicsProfile.Corners"/>), on which it lies once it fell. What
/// they touch holds them off and rubs on them, and because they are away from the centre of mass, that tips the body over
/// onto its side or back and stops it from turning on the spot.
/// </summary>
internal sealed class ArcBodyCorners
{
    // Rounds over all contacts in which they settle on each other.
    private const int Rounds = 8;

    // The core stays well inside the body, so that the body lies on its corners and never on its core.
    private const double CoreShare = 0.5;

    private readonly Double3[] _arms;

    /// <summary>The corners of a body.</summary>
    /// <param name="physics">The body; it has corners.</param>
    public ArcBodyCorners(ArcPhysicsProfile physics)
    {
        Double3 center = Double3.From(physics.CenterOfMass);
        _arms = [.. physics.Corners.Select(corner => Double3.From(corner) - center)];
        Reach = _arms.Max(arm => arm.Length());
        double[] sides =
        [
            _arms.Max(arm => arm.X), _arms.Max(arm => -arm.X), _arms.Max(arm => arm.Y), _arms.Max(arm => -arm.Y), _arms.Max(arm => arm.Z), _arms.Max(arm => -arm.Z),
        ];
        Core = CoreShare * sides.Min();
    }

    /// <summary>How far the corners reach from the centre of mass, in centimetres.</summary>
    public double Reach { get; }

    /// <summary>Radius of a sphere about the centre of mass that is well inside the body, in centimetres.</summary>
    public double Core { get; }

    /// <summary>From the centre of mass to each corner, in the body's own axes.</summary>
    public IReadOnlyList<Double3> Arms => _arms;

    /// <summary>
    /// How a body has to move and turn for its corners to come out of what they are in, and for those that something
    /// holds up to stay where they were rather than slide along it.
    /// </summary>
    /// <param name="body">The body.</param>
    /// <param name="contacts">Where its corners touch.</param>
    /// <param name="friction">The friction.</param>
    /// <returns>The move, in centimetres, and the turn, in radians about each world axis.</returns>
    public static (Double3 Move, Double3 Turn) Out(ArcRigidBody body, IReadOnlyList<ArcCornerContact> contacts, double friction) =>
        Settle(body, contacts, contact => Along(contact.Moved, contact.Normal) - (contact.Normal * contact.Depth), friction);

    /// <summary>How a body's velocities change as its corners are stopped from going into what they touch and rub on it.</summary>
    /// <param name="body">The body.</param>
    /// <param name="contacts">Where its corners touch.</param>
    /// <param name="friction">The friction.</param>
    /// <returns>The changes of its velocity, in cm/s, and of its angular velocity, in radians per second.</returns>
    public static (Double3 Velocity, Double3 Spin) Held(ArcRigidBody body, IReadOnlyList<ArcCornerContact> contacts, double friction) =>
        Settle(body, contacts, contact => body.VelocityVector + Double3.Cross(body.AngularVelocityVector, contact.Arm), friction);

    // The change of a body's motion that leaves no corner going into what it touches. Each is pushed straight off it, and
    // along it against its sliding by at most the friction's share of that.
    private static (Double3 Move, Double3 Turn) Settle(ArcRigidBody body, IReadOnlyList<ArcCornerContact> contacts, Func<ArcCornerContact, Double3> motion, double friction)
    {
        Double3[] motions = [.. contacts.Select(motion)];
        double[] stopped = new double[contacts.Count];
        Double3[] rubbed = new Double3[contacts.Count];
        Double3 move = default;
        Double3 turn = default;
        for (int round = 0; round < Rounds; round++)
        {
            for (int i = 0; i < contacts.Count; i++)
            {
                (Double3 arm, Double3 normal, _, _) = contacts[i];
                double before = stopped[i];
                stopped[i] = Math.Max(0, before - (Double3.Dot(Now(i), normal) / Yielding(body, arm, normal)));
                Push(arm, normal * (stopped[i] - before));

                Double3 sliding = Along(Now(i), normal);
                double length = sliding.Length();
                if (length <= 0)
                {
                    continue;
                }

                Double3 earlier = rubbed[i];
                Double3 wanted = earlier - (sliding * (1 / Yielding(body, arm, sliding * (1 / length))));
                double most = friction * stopped[i];
                rubbed[i] = wanted.Length() > most ? wanted * (most / wanted.Length()) : wanted;
                Push(arm, rubbed[i] - earlier);
            }
        }

        return (move, turn);

        Double3 Now(int i) => motions[i] + move + Double3.Cross(turn, contacts[i].Arm);

        void Push(Double3 arm, Double3 push)
        {
            move += push * (1 / body.Mass);
            turn += body.ApplyInverseInertia(Double3.Cross(arm, push));
        }
    }

    // The part of a motion along a surface.
    private static Double3 Along(Double3 motion, Double3 normal) => motion - (normal * Double3.Dot(motion, normal));

    // How much a unit push at a point of a body along a direction (unit) moves the point that way.
    private static double Yielding(ArcRigidBody body, Double3 arm, Double3 direction)
    {
        Double3 twist = Double3.Cross(arm, direction);
        return (1 / body.Mass) + Double3.Dot(twist, body.ApplyInverseInertia(twist));
    }
}
