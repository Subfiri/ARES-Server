using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A ball in the world.</summary>
/// <param name="Centre">Its centre, in world centimetres.</param>
/// <param name="Radius">Its radius, in centimetres.</param>
internal readonly record struct WorldBall(Double3 Centre, double Radius);

/// <summary>The shape a raider's spray reaches with, in front of them along their aim.</summary>
internal static class SprayShape
{
    /// <summary>Where a spray comes from: the point of the raider its shape is held in front of.</summary>
    /// <param name="reach">The spray's reach.</param>
    /// <param name="pose">How the raider stands and aims.</param>
    /// <returns>The point, in world centimetres.</returns>
    public static Double3 Origin(SprayReach reach, MeleePose pose) => Double3.From(pose.Middle) + new Double3(0, 0, reach.UpwardsOffset);

    /// <summary>
    /// The balls of a shape in the world. The game's files have the shape upright and do not say how it is turned: its narrow end is
    /// taken to be the one at the raider, where the spray comes from.
    /// </summary>
    /// <param name="reach">The spray's reach.</param>
    /// <param name="balls">The balls, on the shape's own axes and before they are scaled.</param>
    /// <param name="pose">How the raider stands and aims.</param>
    /// <returns>The balls.</returns>
    public static WorldBall[] Balls(SprayReach reach, IEnumerable<SprayBall> balls, MeleePose pose)
    {
        Rotator aim = new(double.RadiansToDegrees(pose.Pitch), double.RadiansToDegrees(pose.Yaw), 0);
        Double3 middle = Origin(reach, pose) + Double3.From(aim.Rotate(new Vector3D(reach.ForwardsOffset, 0, 0)));
        return [.. balls.Select(ball => new WorldBall(middle + (Double3.From(aim.Rotate(new Vector3D(-ball.Centre.Z, ball.Centre.Y, ball.Centre.X))) * reach.Scale), ball.Radius * reach.Scale))];
    }

    /// <summary>Whether a shape reaches into a raider's upright capsule.</summary>
    /// <param name="balls">The shape.</param>
    /// <param name="target">The raider.</param>
    /// <returns>Whether it does.</returns>
    public static bool Touches(IEnumerable<WorldBall> balls, ArcSensedPlayer target)
    {
        PlayerStartCapsule standing = PlayerStartCapsule.Group;
        double halfHeight = ArcBlast.HalfHeight(standing, target);
        double half = Math.Max(halfHeight - standing.Radius, 0);
        double middle = target.Location.Z + halfHeight;
        return balls.Any(ball =>
        {
            Double3 nearest = Double3.From(target.Location) with { Z = Math.Clamp(ball.Centre.Z, middle - half, middle + half) };
            return (ball.Centre - nearest).Length() < ball.Radius + standing.Radius;
        });
    }
}
