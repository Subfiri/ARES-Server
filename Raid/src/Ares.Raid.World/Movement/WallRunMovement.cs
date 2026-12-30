using Ares.Common.Maps;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Movement;

/// <summary>A run up a wall.</summary>
/// <param name="Normal">Direction out of the wall.</param>
/// <param name="EntryClimb">Speed up the wall the run started with, which it holds at first.</param>
/// <param name="Ticks">Ticks it has lasted.</param>
/// <param name="LostTicks">Ticks in a row that found no wall.</param>
/// <param name="JumpReleased">Whether the jump button was up since the run started, so that a press jumps off the wall.</param>
/// <param name="Finished">Whether this was the run's last tick; the next one falls or stands.</param>
public readonly record struct WallRunState(Vector3D Normal, double EntryClimb, int Ticks = 0, int LostTicks = 0, bool JumpReleased = false, bool Finished = false);

/// <summary>
/// Running up a wall, which a skill lets a character do that jumps at one with a sprint. The run holds the speed up the wall
/// it started with, less and less over a second, until gravity turns the character back, the wall ends or it reaches the
/// ground.
/// </summary>
public static class WallRunMovement
{
    private const PlacementFlags Climbable = PlacementFlags.BlocksClimbable;
    private static readonly double s_floorNormalZ = Cosine(VaultParameters.FloorAngle);
    private static readonly double s_approach = Cosine(WallRunParameters.WidestApproachAngle);
    private static readonly double s_turn = Cosine(WallRunParameters.WidestTurn);

    /// <summary>The run a tick starts, if any.</summary>
    /// <param name="world">The level's collision.</param>
    /// <param name="center">World position of the capsule centre.</param>
    /// <param name="capsule">The character's capsule.</param>
    /// <param name="velocity">Velocity the character reached the wall with.</param>
    /// <param name="input">World direction of the movement input; zero for none.</param>
    /// <returns>The run before its first step, or null when the character is too slow, falls, or has no wall ahead.</returns>
    public static WallRunState? Start(CollisionWorld world, Vector3D center, VaultCapsule capsule, Vector3D velocity, Vector3D input)
    {
        Double3 flat = new(velocity.X, velocity.Y, 0);
        if (velocity.Z < 0 || flat.Length() < WallRunParameters.SlowestEntrySpeed)
        {
            return null;
        }

        Double3 heading = (input is { X: 0, Y: 0 } ? flat : Double3.From(input)).Normalized();
        if (FindWall(world, center, capsule, heading, WallRunParameters.EntryReach) is not { } normal || -Double3.Dot(heading, Flat(normal)) < s_approach)
        {
            return null;
        }

        return new WallRunState(normal.ToVector3D(), Math.Clamp(Double3.Dot(Double3.From(velocity), Up(normal)), 0, WallRunParameters.FastestClimb));
    }

    /// <summary>Looks for the run's wall again, which it follows around gentle bends.</summary>
    /// <param name="world">The level's collision.</param>
    /// <param name="center">World position of the capsule centre.</param>
    /// <param name="capsule">The character's capsule.</param>
    /// <param name="run">The run.</param>
    /// <returns>The run with the wall it found, or null when the wall bends away too sharply.</returns>
    public static WallRunState? Follow(CollisionWorld world, Vector3D center, VaultCapsule capsule, WallRunState run)
    {
        Double3 wall = Double3.From(run.Normal);
        if (FindWall(world, center, capsule, -wall, WallRunParameters.HoldReach) is not { } normal)
        {
            return run with { LostTicks = run.LostTicks + 1 };
        }

        return Double3.Dot(Flat(wall), Flat(normal)) < s_turn ? null : run with { Normal = normal.ToVector3D(), LostTicks = 0 };
    }

    /// <summary>The velocity of a tick of the run.</summary>
    /// <param name="run">The run, its tick counted.</param>
    /// <param name="velocity">Velocity before the tick.</param>
    /// <param name="seconds">Simulation step duration.</param>
    /// <returns>The velocity: along the wall, and a little into it.</returns>
    public static Vector3D Velocity(WallRunState run, Vector3D velocity, double seconds)
    {
        if (!double.IsFinite(seconds) || seconds <= 0)
        {
            return velocity;
        }

        Double3 normal = Double3.From(run.Normal);
        Double3 up = Up(normal);
        Double3 next = Double3.From(velocity);
        double faded = Math.Clamp(run.Ticks * PawnBlackboard.TickSeconds / WallRunParameters.SupportSeconds, 0, 1);
        Double3 along = OnWall(next, normal);
        next -= (along - (up * Double3.Dot(along, up))) * Math.Min(1, WallRunParameters.SidewaysDamping * seconds);
        next += up * Math.Min(Math.Max(0, run.EntryClimb - Double3.Dot(next, up)), WallRunParameters.SupportAcceleration * (1 - faded) * seconds);
        double gravity = WallRunParameters.StartingGravityShare + ((1 - WallRunParameters.StartingGravityShare) * faded);
        next = next with { Z = next.Z - (AirMovementParameters.FallAcceleration * gravity * seconds) };
        return (OnWall(next, normal) - (normal * Math.Max(-Double3.Dot(next, normal), WallRunParameters.HoldSpeed))).ToVector3D();
    }

    /// <summary>A velocity with the push off the wall of a character that falls off it.</summary>
    /// <param name="run">The run.</param>
    /// <param name="velocity">The velocity.</param>
    /// <returns>The velocity it falls with.</returns>
    public static Vector3D FallOff(WallRunState run, Vector3D velocity) =>
        (Double3.From(velocity) + (Double3.From(run.Normal) * WallRunParameters.FallOffSpeed)).ToVector3D();

    /// <summary>The direction of a jump off the wall: the input's, turned towards the way straight off the wall where it is too far from it.</summary>
    /// <param name="run">The run.</param>
    /// <param name="input">World direction of the movement input, which points away from the wall.</param>
    /// <returns>The horizontal direction.</returns>
    public static Vector3D JumpDirection(WallRunState run, Vector3D input)
    {
        if (!double.IsFinite(run.Normal.X) || !double.IsFinite(run.Normal.Y))
        {
            return new Vector3D(1, 0, 0);
        }

        double away = Math.Atan2(run.Normal.Y, run.Normal.X);
        if (!double.IsFinite(input.X) || !double.IsFinite(input.Y))
        {
            return new Vector3D(Math.Cos(away), Math.Sin(away), 0);
        }

        const double Limit = WallRunParameters.WidestJumpAngle * Math.PI / 180;
        double heading = away + Math.Clamp(Math.IEEERemainder(Math.Atan2(input.Y, input.X) - away, Math.Tau), -Limit, Limit);
        return new Vector3D(Math.Cos(heading), Math.Sin(heading), 0);
    }

    // The normal of the wall the capsule's upper half meets in a direction; ground, ceilings and gentle slopes are none.
    private static Double3? FindWall(CollisionWorld world, Vector3D center, VaultCapsule capsule, Double3 direction, double reach)
    {
        ArgumentNullException.ThrowIfNull(world);
        double halfHeight = capsule.HalfHeight * WallRunParameters.ProbeShare;
        Double3 start = Double3.From(center) + new Double3(0, 0, halfHeight);
        Double3 end = start + (direction * (capsule.Radius + reach));
        double radius = capsule.Radius * WallRunParameters.ProbeShare;
        return world.SweepCapsule(start.ToVector3D(), end.ToVector3D(), radius, halfHeight, Climbable) is { } hit && Math.Abs(hit.Normal.Z) < s_floorNormalZ
            ? Double3.From(hit.Normal).Normalized()
            : null;
    }

    // The way up a wall.
    private static Double3 Up(Double3 normal) => OnWall(new Double3(0, 0, 1), normal).Normalized();

    private static Double3 OnWall(Double3 value, Double3 normal) => value - (normal * Double3.Dot(value, normal));

    private static Double3 Flat(Double3 value) => (value with { Z = 0 }).Normalized();

    private static double Cosine(double degrees) => Math.Cos(degrees * Math.PI / 180);
}
