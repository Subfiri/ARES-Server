using System.Numerics;
using Ares.Common.Maps;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Quaternion = System.Numerics.Quaternion;

namespace Ares.Raid.World.Enemies.Movement.Trained;

/// <summary>Where a look along a line ends.</summary>
/// <param name="Distance">How far away.</param>
/// <param name="Normal">Which way the surface there faces.</param>
internal readonly record struct ArcSighting(double Distance, Double3 Normal);

/// <summary>What an ARC that is moved by physics stands on, bumps into and sees: the collision of the map, or flat ground without any.</summary>
/// <param name="world">The collision; null for flat ground.</param>
/// <param name="level">The height of the flat ground.</param>
internal sealed class ArcSurroundings(CollisionWorld? world, double level)
{
    /// <summary>The most surfaces that count near one part.</summary>
    public const int MostSurfaces = 8;

    private readonly SurfacePlane[] _surfaces = new SurfacePlane[MostSurfaces];

    /// <summary>The height of the flat ground, which counts without collision only.</summary>
    public double Level { get; set; } = level;

    /// <summary>Looks along a line.</summary>
    /// <param name="from">Where from.</param>
    /// <param name="way">Which way (unit).</param>
    /// <param name="reach">How far.</param>
    /// <param name="seen">Where the look ends.</param>
    /// <returns>Whether anything is there.</returns>
    public bool Look(Double3 from, Double3 way, double reach, out ArcSighting seen)
    {
        if (world is null)
        {
            double distance = way.Z < -1e-9 ? (Level - from.Z) / way.Z : -1;
            seen = new ArcSighting(distance, ArcHoverMath.Up);
            return distance >= 0 && distance <= reach;
        }

        if (world.Raycast(from.ToVector3D(), way.ToVector3(), reach, GameCollisionChannels.Minion, CollisionComplexity.Simple) is not { } hit)
        {
            seen = default;
            return false;
        }

        seen = new ArcSighting(hit.Distance, Double3.From(hit.Normal));
        return true;
    }

    /// <summary>Finds the surfaces near a capsule.</summary>
    /// <param name="from">One end of its middle line.</param>
    /// <param name="to">The other end.</param>
    /// <param name="radius">Its radius.</param>
    /// <param name="reach">How far around it to look.</param>
    /// <returns>The surfaces; they count until the next call.</returns>
    public ReadOnlySpan<SurfacePlane> Near(Double3 from, Double3 to, double radius, double reach)
    {
        if (world is null)
        {
            Double3 lower = from.Z < to.Z ? from : to;
            double gap = lower.Z - radius - Level;
            _surfaces[0] = new SurfacePlane(new Vector3D(lower.X, lower.Y, Level), Vector3.UnitZ, gap);
            return gap <= reach ? _surfaces.AsSpan(0, 1) : default;
        }

        Double3 half = (to - from) * 0.5;
        double length = half.Length();
        Quaternion turn = Quaternion.Identity;
        if (length > 1e-6)
        {
            // The shortest turn from straight up to the line, which has none when the line points straight down.
            Double3 way = half * (1 / length);
            turn = way.Z < -0.9999 ? new Quaternion(1, 0, 0, 0) : Quaternion.Normalize(new Quaternion((float)-way.Y, (float)way.X, 0, (float)(1 + way.Z)));
        }

        int count = world.SurfacesNear((from + half).ToVector3D(), turn, radius, radius + length, reach, CollisionChannelMask.Of(GameCollisionChannels.Minion), _surfaces);
        return _surfaces.AsSpan(0, count);
    }
}
