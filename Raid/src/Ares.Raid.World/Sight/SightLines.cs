using System.Numerics;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;

namespace Ares.Raid.World.Sight;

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
/// (walls, rocks, tree trunks) and active smoke volumes hide the far end completely, and bushes and tree canopies
/// (<see cref="VisibilityBlockerIndex"/>) hide it in proportion to how much of them the line crosses. Read-only, so queries may run on any thread.
/// </summary>
/// <param name="collision">The raid's collision; without, nothing blocks.</param>
/// <param name="blockers">The raid's bushes and canopies; without, nothing conceals.</param>
/// <param name="smokeVolumes">Optional snapshot provider for active sight-blocking smoke volumes.</param>
public sealed class SightLines(CollisionWorld? collision, VisibilityBlockerIndex? blockers, Func<IReadOnlyList<SightVolume>>? smokeVolumes = null)
{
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

        return blockers is null || !(concealmentLength > 0) ? 1 : Math.Max(0, 1 - (blockers.CrossedLength(eye, target) / concealmentLength));
    }
}
