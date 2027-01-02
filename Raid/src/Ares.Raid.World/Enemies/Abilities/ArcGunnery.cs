using Ares.Common.Game.Enemies;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>Where a bullet's path enters a target's capsule.</summary>
/// <param name="Point">The entry point, in world centimetres.</param>
/// <param name="Normal">The capsule's surface normal there (unit).</param>
/// <param name="HeightFraction">Height of the entry on the capsule, from 0 at its bottom to 1 at its top.</param>
public readonly record struct ArcCapsuleEntry(Vector3D Point, Vector3D Normal, double HeightFraction);

/// <summary>The geometry of an ARC's shots: muzzle positions, lead, spread and where a bullet's path enters a capsule.</summary>
public static class ArcGunnery
{
    private const double ToRadians = Math.PI / 180;

    // Squared length below which a vector has no direction.
    private const double NoLength = 1e-8;

    /// <summary>Where a muzzle socket is in the world: its mesh-space transform turned and moved by the ARC's pose.</summary>
    /// <param name="pose">The ARC's pose (its mesh at the actor's origin, unrotated).</param>
    /// <param name="socket">The socket's transform in mesh space.</param>
    /// <returns>The muzzle, in world centimetres.</returns>
    public static Vector3D Muzzle(ArcPose pose, Transform socket)
    {
        Vector3D local = new(socket.Translation.X, socket.Translation.Y, socket.Translation.Z);
        Vector3D turned = new Rotator(pose.Pitch / ToRadians, pose.Yaw / ToRadians, pose.Roll / ToRadians).Rotate(local);
        return Add(pose.Location, turned, 1);
    }

    /// <summary>Which way a muzzle points in the world, for the ARC's pose.</summary>
    /// <param name="pose">The ARC's pose.</param>
    /// <param name="socket">The muzzle in the ARC's frame.</param>
    /// <returns>The direction, of unit length.</returns>
    public static Vector3D MuzzleDirection(ArcPose pose, Transform socket) =>
        new Rotator(pose.Pitch / ToRadians, pose.Yaw / ToRadians, pose.Roll / ToRadians).Rotate(ArcHoverMath.Rotate(socket.Rotation, new Double3(1, 0, 0)).ToVector3D());

    /// <summary>How far above the plane of an ARC's body a place is, seen from a muzzle.</summary>
    /// <param name="pose">The ARC's pose.</param>
    /// <param name="muzzle">The muzzle, in world centimetres.</param>
    /// <param name="place">The place, in world centimetres.</param>
    /// <returns>The angle in degrees, negative below the plane; 0 when they coincide.</returns>
    public static double PitchTo(ArcPose pose, Vector3D muzzle, Vector3D place)
    {
        Vector3D toward = new Rotator(pose.Pitch / ToRadians, pose.Yaw / ToRadians, pose.Roll / ToRadians).Unrotate(Sub(place, muzzle));
        return Math.Atan2(toward.Z, Math.Sqrt((toward.X * toward.X) + (toward.Y * toward.Y))) / ToRadians;
    }

    /// <summary>Whether an ARC that flies faces a place near enough to fire at it, and its gun reaches that far up or down from its body.</summary>
    /// <param name="pose">The ARC's pose.</param>
    /// <param name="muzzle">The muzzle, in world centimetres.</param>
    /// <param name="place">The place, in world centimetres.</param>
    /// <param name="profile">How far up and down it reaches.</param>
    /// <param name="degrees">How far its heading may be off.</param>
    /// <returns>True when it may fire.</returns>
    public static bool Faces(ArcPose pose, Vector3D muzzle, Vector3D place, ArcShootingProfile profile, double degrees)
    {
        ArgumentNullException.ThrowIfNull(profile);
        double pitch = PitchTo(pose, muzzle, place);
        return pitch >= profile.MinPitchDegrees && pitch <= profile.MaxPitchDegrees && YawTo(pose, muzzle, place) <= degrees;
    }

    /// <summary>How far an ARC's heading is off the way to a place, as seen from above.</summary>
    /// <param name="pose">The ARC's pose.</param>
    /// <param name="from">Where the way starts, in world centimetres.</param>
    /// <param name="place">The place, in world centimetres.</param>
    /// <returns>The angle in degrees, 0 to 180; 0 for a place right above or below.</returns>
    public static double YawTo(ArcPose pose, Vector3D from, Vector3D place)
    {
        double dx = place.X - from.X;
        double dy = place.Y - from.Y;
        return (dx * dx) + (dy * dy) <= 1e-4 ? 0 : Math.Abs(Math.IEEERemainder(pose.Yaw - Math.Atan2(dy, dx), 2 * Math.PI)) / ToRadians;
    }

    /// <summary>
    /// Where to aim to meet a moving target: its centre moved along its velocity for the bullet's flight time (refined once
    /// for the longer flight), the move scaled by the prediction weight. The gun turns to this point, so the deviation its
    /// bullets are allowed from the gun's direction does not limit the lead.
    /// </summary>
    /// <param name="muzzle">The muzzle, in world centimetres.</param>
    /// <param name="centre">The target's centre, in world centimetres.</param>
    /// <param name="velocity">The target's velocity, in centimetres per second.</param>
    /// <param name="muzzleSpeed">The bullet's speed, in centimetres per second.</param>
    /// <param name="weight">Share of the predicted move to aim with.</param>
    /// <returns>The aim point, in world centimetres.</returns>
    public static Vector3D Lead(Vector3D muzzle, Vector3D centre, Vector3D velocity, double muzzleSpeed, double weight)
    {
        double flight = Distance(muzzle, centre) / muzzleSpeed;
        Vector3D predicted = Add(centre, velocity, flight * weight);
        flight = Distance(muzzle, predicted) / muzzleSpeed;
        predicted = Add(centre, velocity, flight * weight);
        return predicted;
    }

    /// <summary>
    /// The unit direction to fire in from a muzzle so that the bullet, dropping on its way, passes through an aim point
    /// (the flatter of the two such paths; as far as it carries when the point is out of its reach); the ARC's heading when
    /// they coincide.
    /// </summary>
    /// <param name="muzzle">The muzzle.</param>
    /// <param name="aimPoint">The aim point.</param>
    /// <param name="pose">The ARC's pose.</param>
    /// <param name="muzzleSpeed">The bullet's speed, in centimetres per second.</param>
    /// <param name="gravityScale">Gravity scale of the bullet (1 = world gravity).</param>
    /// <returns>The direction.</returns>
    public static Vector3D Direction(Vector3D muzzle, Vector3D aimPoint, ArcPose pose, double muzzleSpeed, double gravityScale)
    {
        Vector3D toward = Sub(aimPoint, muzzle);
        double length = Length(toward);
        if (length * length <= NoLength)
        {
            return new Vector3D(Math.Cos(pose.Yaw), Math.Sin(pose.Yaw), 0);
        }

        double flat = Math.Sqrt((toward.X * toward.X) + (toward.Y * toward.Y));
        if (flat * flat <= NoLength)
        {
            return Scale(toward, 1 / length);
        }

        // The slope s of a throw through (d, h) at speed v solves g·d²·s² - 2·v²·d·s + g·d² + 2·v²·h = 0.
        double gravity = -ArcHoverTuning.GravityZ * gravityScale;
        double square = muzzleSpeed * muzzleSpeed;
        double drop = (gravity * flat * flat) + (2 * square * toward.Z);
        double reach = (square * square) - (gravity * drop);
        double slope = reach >= 0 ? drop / (flat * (square + Math.Sqrt(reach))) : square / (gravity * flat);
        return Normalize(toward with { Z = flat * slope });
    }

    /// <summary>A direction turned toward a place, no farther than to point there.</summary>
    /// <param name="direction">The direction (unit).</param>
    /// <param name="from">Where it starts.</param>
    /// <param name="place">The place.</param>
    /// <param name="degrees">How far it turns at most.</param>
    /// <returns>The turned unit direction.</returns>
    public static Vector3D Toward(Vector3D direction, Vector3D from, Vector3D place, double degrees)
    {
        Vector3D aim = Normalize(Sub(place, from));
        Vector3D across = Sub(aim, Scale(direction, Dot(aim, direction)));
        double sine = Length(across);
        if (sine < 1e-6)
        {
            return direction;
        }

        (double sin, double cos) = Math.SinCos(Math.Min(degrees * ToRadians, Math.Atan2(sine, Dot(aim, direction))));
        return Normalize(Add(Scale(direction, cos), across, sin / sine));
    }

    /// <summary>A direction drawn uniformly within a cone around a unit direction.</summary>
    /// <param name="direction">The cone's axis (unit).</param>
    /// <param name="halfAngleDegrees">The cone's half angle, in degrees.</param>
    /// <param name="random">The draw.</param>
    /// <returns>The drawn unit direction.</returns>
    public static Vector3D Spread(Vector3D direction, double halfAngleDegrees, Random random)
    {
        double cosine = 1 - (random.NextDouble() * (1 - Math.Cos(halfAngleDegrees * ToRadians)));
        double sine = Math.Sqrt(Math.Max(0, 1 - (cosine * cosine)));
        double around = random.NextDouble() * 2 * Math.PI;
        // Two unit axes square to the direction.
        Vector3D helper = Math.Abs(direction.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0);
        Vector3D side = Normalize(Cross(direction, helper));
        Vector3D up = Cross(side, direction);
        return Add(Add(Scale(direction, cosine), side, sine * Math.Cos(around)), up, sine * Math.Sin(around));
    }

    /// <summary>
    /// Where a straight path first enters a vertical capsule (a cylinder with a half sphere on each end), with the capsule's
    /// surface normal there and the entry's height on the capsule.
    /// </summary>
    /// <param name="start">The path's start.</param>
    /// <param name="end">The path's end.</param>
    /// <param name="centre">The capsule's centre.</param>
    /// <param name="radius">The capsule's radius.</param>
    /// <param name="halfHeight">Half the capsule's height, caps included.</param>
    /// <returns>The entry (the start when it lies inside the capsule), or null when the path misses the capsule.</returns>
    public static ArcCapsuleEntry? CapsuleEntry(Vector3D start, Vector3D end, Vector3D centre, double radius, double halfHeight)
    {
        double axis = Math.Max(halfHeight - radius, 0);
        double bottom = centre.Z - axis;
        double top = centre.Z + axis;
        Vector3D path = Sub(end, start);
        double length = Length(path);
        Vector3D direction = length * length > NoLength ? Scale(path, 1 / length) : default;
        if (Distance(start, AxisPoint(centre, bottom, top, start.Z)) <= radius)
        {
            return Entry(start, direction, centre, bottom, top, halfHeight);
        }

        if (length * length <= NoLength)
        {
            return null;
        }

        // The side: the nearer crossing of the cylinder around the axis, between the caps.
        double along = double.PositiveInfinity;
        double flat = (direction.X * direction.X) + (direction.Y * direction.Y);
        if (flat > NoLength)
        {
            double offsetX = start.X - centre.X;
            double offsetY = start.Y - centre.Y;
            double half = (offsetX * direction.X) + (offsetY * direction.Y);
            double discriminant = (half * half) - (flat * ((offsetX * offsetX) + (offsetY * offsetY) - (radius * radius)));
            if (discriminant >= 0)
            {
                double distance = (-half - Math.Sqrt(discriminant)) / flat;
                double height = start.Z + (direction.Z * distance);
                if (distance >= 0 && distance <= length && height >= bottom && height <= top)
                {
                    along = distance;
                }
            }
        }

        // The caps: the nearer crossing of each end's sphere beyond the cylinder.
        foreach ((double cap, bool lower) in ((double, bool)[])[(bottom, true), (top, false)])
        {
            Vector3D offset = Sub(start, centre with { Z = cap });
            double half = Dot(offset, direction);
            double discriminant = (half * half) - (Dot(offset, offset) - (radius * radius));
            if (discriminant < 0)
            {
                continue;
            }

            double distance = -half - Math.Sqrt(discriminant);
            double height = start.Z + (direction.Z * distance);
            if (distance >= 0 && distance <= length && distance < along && (lower ? height <= bottom : height >= top))
            {
                along = distance;
            }
        }

        return double.IsFinite(along) ? Entry(Add(start, direction, along), direction, centre, bottom, top, halfHeight) : null;
    }

    // The entry at a point of the capsule: its normal away from the axis (against the path when on it), its height share.
    private static ArcCapsuleEntry Entry(Vector3D point, Vector3D direction, Vector3D centre, double bottom, double top, double halfHeight)
    {
        Vector3D outward = Sub(point, AxisPoint(centre, bottom, top, point.Z));
        double length = Length(outward);
        Vector3D normal = length * length > NoLength ? Scale(outward, 1 / length) : Scale(direction, -1);
        double fraction = halfHeight > 0 ? Math.Clamp((point.Z - (centre.Z - halfHeight)) / (2 * halfHeight), 0, 1) : 0.5;
        return new ArcCapsuleEntry(point, normal, fraction);
    }

    // The point of the capsule's axis nearest a height.
    private static Vector3D AxisPoint(Vector3D centre, double bottom, double top, double height) => centre with { Z = Math.Clamp(height, bottom, top) };

    private static Vector3D Add(Vector3D a, Vector3D b, double scale) => new(a.X + (b.X * scale), a.Y + (b.Y * scale), a.Z + (b.Z * scale));

    private static Vector3D Sub(Vector3D a, Vector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    private static Vector3D Scale(Vector3D a, double scale) => new(a.X * scale, a.Y * scale, a.Z * scale);

    private static double Dot(Vector3D a, Vector3D b) => (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z);

    private static Vector3D Cross(Vector3D a, Vector3D b) => new((a.Y * b.Z) - (a.Z * b.Y), (a.Z * b.X) - (a.X * b.Z), (a.X * b.Y) - (a.Y * b.X));

    private static double Length(Vector3D a) => Math.Sqrt(Dot(a, a));

    private static Vector3D Normalize(Vector3D a) => Scale(a, 1 / Length(a));

    private static double Distance(Vector3D a, Vector3D b) => Length(Sub(a, b));
}
