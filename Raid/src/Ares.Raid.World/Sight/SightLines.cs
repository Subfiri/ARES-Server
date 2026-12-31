using System.Numerics;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;

namespace Ares.Raid.World.Sight;

/// <summary>A cloud of smoke, which nothing sees into, out of or through.</summary>
/// <param name="Middle">Its middle, in world centimetres.</param>
/// <param name="Radius">Its radius, in centimetres.</param>
public readonly record struct SmokeBall(Vector3D Middle, double Radius)
{
    /// <summary>Whether a line touches it.</summary>
    /// <param name="from">Where the line starts, in world centimetres.</param>
    /// <param name="way">The line from there to its end.</param>
    /// <returns>True when any point of the line is in it.</returns>
    internal bool Crosses(Double3 from, Double3 way)
    {
        Double3 middle = Double3.From(Middle) - from;
        double squared = Double3.Dot(way, way);
        double share = squared > 0 ? Math.Clamp(Double3.Dot(middle, way) / squared, 0, 1) : 0;
        return (middle - (way * share)).Length() < Radius;
    }
}

/// <summary>
/// A spherical volume (such as an active smoke cloud) that completely blocks sight lines crossing, starting inside or ending inside it.
/// </summary>
/// <param name="Center">The sphere's centre, in world centimetres.</param>
/// <param name="Radius">The sphere's radius, in centimetres.</param>
public readonly record struct SightVolume(Vector3D Center, double Radius)
{
    /// <summary>Whether the segment from <paramref name="eye"/> to <paramref name="target"/> touches this volume.</summary>
    public bool Blocks(Vector3D eye, Vector3D target)
    {
        if (!(Radius > 0))
        {
            return false;
        }

        double dx = target.X - eye.X;
        double dy = target.Y - eye.Y;
        double dz = target.Z - eye.Z;
        double ox = eye.X - Center.X;
        double oy = eye.Y - Center.Y;
        double oz = eye.Z - Center.Z;
        double lengthSq = (dx * dx) + (dy * dy) + (dz * dz);
        double radiusSq = Radius * Radius;
        if (lengthSq <= 0)
        {
            return (ox * ox) + (oy * oy) + (oz * oz) <= radiusSq;
        }

        double share = Math.Clamp(-((ox * dx) + (oy * dy) + (oz * dz)) / lengthSq, 0, 1);
        double cx = ox + (share * dx);
        double cy = oy + (share * dy);
        double cz = oz + (share * dz);
        return (cx * cx) + (cy * cy) + (cz * cz) <= radiusSq;
    }
}

/// <summary>
/// How clearly an ARC sees along a sight line in one raid: what blocks the AI visibility channel of the map's collision
/// (walls, rocks, tree trunks) and smoke hide the far end completely, and bushes and tree canopies (<see cref="VisibilityBlockerIndex"/>)
/// hide it in proportion to how much of them the line crosses. Read-only, so queries may run on any thread.
/// </summary>
/// <param name="collision">The raid's collision; without, nothing blocks.</param>
/// <param name="blockers">The raid's bushes and canopies; without, nothing conceals.</param>
/// <param name="smoke">The clouds of smoke now; without, there is none.</param>
/// <param name="smokeVolumes">Optional snapshot provider for active sight-blocking smoke volumes.</param>
public sealed class SightLines(CollisionWorld? collision, VisibilityBlockerIndex? blockers, Func<IReadOnlyList<SmokeBall>>? smoke = null, Func<IReadOnlyList<SightVolume>>? smokeVolumes = null)
{
    /// <summary>Creates sight lines with smoke volumes.</summary>
    public SightLines(CollisionWorld? collision, VisibilityBlockerIndex? blockers, Func<IReadOnlyList<SightVolume>>? smokeVolumes)
        : this(collision, blockers, null, smokeVolumes)
    {
    }
    // The line stops this far short of its end, so the surface the target stands on or touches does not block it.
    private const double EndGap = 5;

    /// <summary>How clearly the far end of a sight line shows.</summary>
    /// <param name="eye">Where the line starts, in world centimetres.</param>
    /// <param name="target">Where it ends, in world centimetres.</param>
    /// <param name="concealmentLength">Length of bush along the line, in centimetres, that hides the end completely; 0 for bushes that do not hide.</param>
    /// <returns>0 when blocked, else 1 less the share of <paramref name="concealmentLength"/> the line crosses, at least 0.</returns>
    public double Clearness(Vector3D eye, Vector3D target, double concealmentLength)
    {
        if (smokeVolumes?.Invoke() is { Count: > 0 } volumes)
        {
            for (int index = 0; index < volumes.Count; index++)
            {
                if (volumes[index].Blocks(eye, target))
                {
                    return 0;
                }
            }
        }

        double dx = target.X - eye.X;
        double dy = target.Y - eye.Y;
        double dz = target.Z - eye.Z;
        double length = Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
        if (collision is not null && length > EndGap
            && collision.Raycast(eye, new Vector3((float)dx, (float)dy, (float)dz), length - EndGap, GameCollisionChannels.AiVisibility, CollisionComplexity.Simple) is not null)
        {
            return 0;
        }

        if (IsInSmoke(Double3.From(eye), new Double3(dx, dy, dz)))
        {
            return 0;
        }

        return blockers is null || !(concealmentLength > 0) ? 1 : Math.Max(0, 1 - (blockers.CrossedLength(eye, target) / concealmentLength));
    }

    private bool IsInSmoke(Double3 from, Double3 way) => smoke?.Invoke() is { Count: > 0 } clouds && clouds.Any(cloud => cloud.Crosses(from, way));
}
