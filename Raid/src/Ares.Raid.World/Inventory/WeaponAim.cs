using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Inventory;

/// <summary>What a raider looks at through the camera.</summary>
/// <param name="From">Where the camera is.</param>
/// <param name="Aim">Where it looks to: the control rotation.</param>
public readonly record struct CameraView(Vector3D From, Rotator Aim);

/// <summary>Where the item in hand shoots from and what it points at, as the client aims it (<c>CalculateAimValues</c>).</summary>
/// <param name="From">Where a shot starts: beside the character, on the line from the barrel to the target.</param>
/// <param name="Target">The point under the client's crosshair.</param>
/// <param name="Direction">The direction of a shot, with the sway of the aim; a unit vector.</param>
public readonly record struct WeaponAim(Vector3D From, Vector3D Target, Vector3D Direction)
{
    /// <summary>
    /// How far along the shot its start may lie from the barrel: it moves back to the character's side, so that a barrel
    /// poking through a wall does not shoot from behind it.
    /// </summary>
    private const double MostSetBack = 100;

    /// <summary>Farthest from the character the camera counts, in centimetres: sideways, and up or down.</summary>
    private const double CameraRadius = 150;

    private const double CameraHeight = 300;

    /// <summary>The aim of one input frame.</summary>
    /// <param name="feet">The character's feet.</param>
    /// <param name="barrel">The barrel relative to them, along the heading: X forward, Y to the right, Z up.</param>
    /// <param name="camera">The camera relative to them, the same way.</param>
    /// <param name="yaw">Heading of the control rotation, in radians.</param>
    /// <param name="pitch">Its pitch, in radians, positive up.</param>
    /// <param name="distance">Distance from the camera to what the crosshair is on, in centimetres.</param>
    /// <param name="sway">Offset of the shot from the aim, in radians: heading and pitch.</param>
    /// <returns>The aim.</returns>
    public static WeaponAim Of(Vector3D feet, Vector3D barrel, Vector3D camera, double yaw, double pitch, double distance, (double Yaw, double Pitch) sway = default)
    {
        double safeYaw = double.IsFinite(yaw) ? yaw : 0;
        double safePitch = double.IsFinite(pitch) ? pitch : 0;
        double safeDistance = double.IsFinite(distance) && distance > 0 ? distance : 0;
        (double swayYaw, double swayPitch) = (double.IsFinite(sway.Yaw) ? sway.Yaw : 0, double.IsFinite(sway.Pitch) ? sway.Pitch : 0);

        Vector3D forward = Facing(safeYaw, safePitch);
        Vector3D eye = CameraPlace(feet, camera, safeYaw);
        Vector3D target = Moved(eye, forward, safeDistance);

        Vector3D muzzle = Along(feet, barrel, safeYaw);
        (double shotYaw, double shotPitch) = Heading(muzzle, target) ?? (safeYaw, safePitch);
        Vector3D direction = Facing(shotYaw, shotPitch);
        double level = (direction.X * direction.X) + (direction.Y * direction.Y);
        double back = level < 1e-6 ? 0 : (((feet.X - muzzle.X) * direction.X) + ((feet.Y - muzzle.Y) * direction.Y)) / level;
        Vector3D from = Moved(muzzle, direction, Math.Clamp(back, -MostSetBack, 0));

        // A target behind the barrel, such as a wall the character stands against, leaves the control rotation.
        return (direction.X * forward.X) + (direction.Y * forward.Y) + (direction.Z * forward.Z) < 0
            ? new WeaponAim(from, from, Facing(safeYaw + swayYaw, safePitch + swayPitch))
            : new WeaponAim(from, target, Facing(shotYaw + swayYaw, shotPitch + swayPitch));
    }

    /// <summary>Where the camera is, which counts only so far from the character.</summary>
    /// <param name="feet">The character's feet.</param>
    /// <param name="camera">The camera relative to them, along the heading: X forward, Y to the right, Z up.</param>
    /// <param name="yaw">Heading of the control rotation, in radians.</param>
    /// <returns>Its place.</returns>
    public static Vector3D CameraPlace(Vector3D feet, Vector3D camera, double yaw)
    {
        double camX = double.IsFinite(camera.X) ? camera.X : 0;
        double camY = double.IsFinite(camera.Y) ? camera.Y : 0;
        double camZ = double.IsFinite(camera.Z) ? camera.Z : 0;
        double safeYaw = double.IsFinite(yaw) ? yaw : 0;
        double sideways = Math.Sqrt((camX * camX) + (camY * camY));
        double kept = sideways > CameraRadius ? CameraRadius / sideways : 1;
        return Along(feet, new Vector3D(camX * kept, camY * kept, Math.Clamp(camZ, -CameraHeight, CameraHeight)), safeYaw);
    }

    /// <summary>
    /// Which way a bash with a gun goes: from above the character's centre to a point ahead of the camera, as far beyond it
    /// as the bash reaches from where it starts.
    /// </summary>
    /// <param name="camera">The camera relative to the character's feet, along the heading: X forward, Y to the right, Z up.</param>
    /// <param name="originHeight">Height above the feet where the bash starts, in centimetres.</param>
    /// <param name="yaw">Heading of the control rotation, in radians.</param>
    /// <param name="pitch">Its pitch, in radians, positive up; a bash follows it only so far up and down.</param>
    /// <returns>The direction, a unit vector.</returns>
    public static Vector3D Bash(Vector3D camera, double originHeight, double yaw, double pitch)
    {
        double safeYaw = double.IsFinite(yaw) ? yaw : 0;
        double safePitch = double.IsFinite(pitch) ? pitch : 0;
        double followed = Math.Clamp(safePitch, double.DegreesToRadians(WeaponBashProtocol.MinimumPitch), double.DegreesToRadians(WeaponBashProtocol.MaximumPitch));
        Vector3D facing = Facing(safeYaw, followed);
        Vector3D origin = new(0, 0, originHeight);
        Vector3D eye = Along(default, camera, safeYaw);
        (double x, double y, double z) = (eye.X - origin.X, eye.Y - origin.Y, eye.Z - origin.Z);
        Vector3D target = Moved(eye, facing, WeaponBashProtocol.Reach + Math.Sqrt((x * x) + (y * y) + (z * z)));
        return Heading(origin, target) is { } heading ? Facing(heading.Yaw, heading.Pitch) : facing;
    }

    private static (double Yaw, double Pitch)? Heading(Vector3D from, Vector3D to)
    {
        (double x, double y, double z) = (to.X - from.X, to.Y - from.Y, to.Z - from.Z);
        double level = Math.Sqrt((x * x) + (y * y));
        return level + Math.Abs(z) < 1e-6 ? null : (Math.Atan2(y, x), Math.Atan2(z, level));
    }

    private static Vector3D Facing(double yaw, double pitch)
    {
        (double sinYaw, double cosYaw) = Math.SinCos(yaw);
        (double sinPitch, double cosPitch) = Math.SinCos(pitch);
        return new Vector3D(cosPitch * cosYaw, cosPitch * sinYaw, sinPitch);
    }

    private static Vector3D Along(Vector3D feet, Vector3D local, double yaw)
    {
        (double sin, double cos) = Math.SinCos(yaw);
        return new Vector3D(feet.X + (local.X * cos) - (local.Y * sin), feet.Y + (local.X * sin) + (local.Y * cos), feet.Z + local.Z);
    }

    private static Vector3D Moved(Vector3D from, Vector3D direction, double distance) =>
        new(from.X + (direction.X * distance), from.Y + (direction.Y * distance), from.Z + (direction.Z * distance));
}
