using System.Numerics;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>
/// How an ARC on its body that cannot stay up any more lies on what it falls on: on the corners of its body, which hold it
/// up and rub, so it tips over onto its side or back and lies still there even while its last thrusters push. Its collision
/// sphere, which is about as big as the whole body, is only for flying; a small core then takes its place.
/// </summary>
public sealed partial class ArcHitFlight
{
    // Fewer working thrusters than this cannot hold it up and level.
    private const int ThrustersToFly = 3;

    // Those of its whole body, and once it has no power those of its wreck.
    private ArcBodyCorners? _corners;

    // Whether it can only fall and lie.
    private bool Falls => !_controller.Powered || _thrusters.Count - _controller.BrokenThrusters < ThrustersToFly;

    // The radius it meets the world with, its corners aside.
    private double Girth => (Falls ? _corners?.Core : null) ?? _radius;

    // Holds the corners of its body off what they touch, once it falls. What stops them is an impact at what is left of the
    // speed into it that it came in with.
    private void Lie(Double3 before, Double3 incoming, double clock)
    {
        ArcRigidBody body = _controller.Body;
        Double3 at = body.PositionVector;
        if (_collision is null || !Falls || _corners is null || !Starts(_collision, at, _corners.Reach + ContactGap))
        {
            return;
        }

        // As in flight, it goes on through the foliage it is in.
        CollisionWorld world = Starts(_collision, at, Girth) ? _collision.WithoutFoliage : _collision;
        List<ArcCornerContact> contacts = [];
        foreach (Double3 corner in _corners.Arms)
        {
            Double3 arm = ArcHoverMath.Rotate(body.Orientation, corner);
            double length = arm.Length();
            Vector3D way = (arm * (1 / length)).ToVector3D();
            if (world.Raycast(at.ToVector3D(), new Vector3((float)way.X, (float)way.Y, (float)way.Z), length + ContactGap, Channel, CollisionComplexity.Simple) is not { } hit)
            {
                continue;
            }

            Double3 normal = Double3.From(hit.Normal);
            Double3 moved = at + arm - before - ArcHoverMath.Rotate(_previousOrientation, corner);
            contacts.Add(new ArcCornerContact(arm, normal, Double3.Dot(Double3.From(hit.Point) - at - arm, normal), moved));
            double impact = -Double3.Dot(incoming, normal);
            if (impact < LeastImpactSpeed)
            {
                continue;
            }

            _impacts.Add(new ArcImpact(clock, hit.Point, normal.ToVector3D(), impact, _collision.HitName(hit)));
            incoming += normal * impact;
        }

        if (contacts.Count == 0)
        {
            return;
        }

        Touching = true;
        (Double3 slowed, Double3 stopped) = ArcBodyCorners.Held(body, contacts, Friction);
        (Double3 move, Double3 turn) = ArcBodyCorners.Out(body, contacts, Friction);
        body.Velocity = (body.VelocityVector + slowed).ToVector3D();
        body.AngularVelocity = (body.AngularVelocityVector + stopped).ToVector3D();
        body.Position = (at + Swept(at, move)).ToVector3D();
        body.Turn(turn, 1);
    }
}
