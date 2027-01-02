using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// What an ARC's lasers sit on: the head of one that walks, which turns to the target, or the body of one that flies, which
/// has to face it as it has to for a gun.
/// </summary>
/// <param name="ground">What moves an ARC that does not fly; null for one that does.</param>
/// <param name="shooting">How far an ARC that flies may be off its target.</param>
/// <param name="aimDegrees">How far the head of one that walks may be off its target, in degrees.</param>
internal sealed class ArcLaserMount(ArcGround? ground, ArcShootingProfile shooting, double aimDegrees)
{
    /// <summary>Turns the head of an ARC that walks to a place; one that flies turns by itself.</summary>
    /// <param name="place">The place, in world centimetres; null for nowhere in particular.</param>
    public void Point(Vector3D? place) => ground?.Aim = place;

    /// <summary>Where a laser leaves the ARC now.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="laser">The laser.</param>
    /// <param name="world">What is around the ARC.</param>
    /// <returns>The muzzle, in world centimetres.</returns>
    public Double3 Muzzle(WorldArc arc, ArcLaser laser, IArcSurroundings world) =>
        Double3.From(ArcGunnery.Muzzle(ground?.GunPose ?? world.Pose(arc), laser.Muzzles[0].Transform));

    /// <summary>Whether the ARC points near enough at a place to fire at it.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="muzzle">Where the laser leaves it, in world centimetres.</param>
    /// <param name="place">The place, in world centimetres.</param>
    /// <param name="world">What is around the ARC.</param>
    /// <returns>True when it may fire.</returns>
    public bool PointsAt(WorldArc arc, Double3 muzzle, Double3 place, IArcSurroundings world) =>
        !ground?.HoldsFire(muzzle.ToVector3D(), place.ToVector3D(), aimDegrees) ?? Covers(arc, muzzle, place, shooting.MaxFacingDegrees, world);

    /// <summary>Whether an ARC could fire at a place that is so far to the side of where it faces.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="muzzle">Where the laser leaves it, in world centimetres.</param>
    /// <param name="place">The place, in world centimetres.</param>
    /// <param name="degrees">How far to the side it may be, in degrees.</param>
    /// <param name="world">What is around the ARC.</param>
    /// <returns>True when it could fire.</returns>
    public bool Covers(WorldArc arc, Double3 muzzle, Double3 place, double degrees, IArcSurroundings world) =>
        world.Tilt(arc) <= shooting.MaxTiltDegrees && ArcGunnery.Faces(ground?.GunPose ?? world.Pose(arc), muzzle.ToVector3D(), place.ToVector3D(), shooting, degrees);

    /// <summary>Whether nothing of the world is between a muzzle and a place.</summary>
    /// <param name="muzzle">The muzzle, in world centimetres.</param>
    /// <param name="place">The place, in world centimetres.</param>
    /// <param name="collision">The map's collision, null for none.</param>
    /// <returns>True for a clear line.</returns>
    public static bool Clear(Double3 muzzle, Double3 place, CollisionWorld? collision)
    {
        Double3 way = place - muzzle;
        return collision?.Raycast(muzzle.ToVector3D(), way.ToVector3(), way.Length(), GameCollisionChannels.AiTraceProjectile, CollisionComplexity.Simple) is null;
    }

    /// <summary>How much of a span is over.</summary>
    /// <param name="passed">How much passed.</param>
    /// <param name="span">The span; 0 is over at once.</param>
    /// <returns>The share, from 0 to 1.</returns>
    public static double Share(double passed, double span) => span > 0 ? Math.Clamp(passed / span, 0, 1) : 1;
}
