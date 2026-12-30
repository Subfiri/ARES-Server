using Ares.Common.GameData;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Physics;

namespace Ares.Raid.World.Movement;

/// <summary>A character's knockback: the push that started it and how far its animation has played.</summary>
/// <param name="Level">Index of the level in <see cref="MovementTuning.KnockbackLevels"/>.</param>
/// <param name="Side">Which of the level's animations plays.</param>
/// <param name="Heading">Heading the animation's root motion is played along, in radians, fixed at the start.</param>
/// <param name="Push">The push.</param>
/// <param name="StartFrame">Input frame of the knockback's first tick.</param>
public readonly record struct KnockbackState(int Level, KnockbackSide Side, double Heading, Push Push, uint StartFrame)
{
    /// <summary>Knockback steps already taken.</summary>
    public int Ticks { get; init; }

    /// <summary>Whether the last step ended the animation; the character moves on its own from the next tick.</summary>
    public bool Finished { get; init; }

    /// <summary>The first tick on which something took over from the knockback, or null while it runs.</summary>
    public uint? LeftAt { get; init; }

    /// <summary>Whether the character's path left the simulated one, after which its body continues from the client's reports.</summary>
    public bool Followed { get; init; }

    /// <summary>Whether the body strayed so far from the client's reports that they count again, whether the client knows of the push or not.</summary>
    public bool Strayed { get; init; }

    /// <summary>
    /// Height of the ground the character stood on when the push hit it, when only the client's reports showed that ground;
    /// null once the level's collision carries the body or it is in the air.
    /// </summary>
    public double? GroundHeight { get; init; }

    /// <summary>Whether the knockback moves the character.</summary>
    public bool Running => LeftAt is null;
}

/// <summary>Which animation a push plays, and its root-motion velocity.</summary>
public static class KnockbackMovement
{
    private static readonly PendulumQuaternionField s_orientation =
        (PendulumQuaternionField)PendulumRegistry.Descriptors[PawnDeathClipState.DescriptorId].Fields[PawnDeathClipState.OrientationField];

    /// <summary>
    /// Starts the knockback of a push: the level nearest to its strength, and the animation of the side it goes to, seen from
    /// the character's heading. The animation plays along the push, turned back by the side's own angle. A throw plays none.
    /// </summary>
    /// <param name="data">The game data: the knockback levels.</param>
    /// <param name="push">The push.</param>
    /// <param name="heading">The character's heading in radians.</param>
    /// <param name="frame">Input frame of the first tick.</param>
    /// <returns>The knockback before its first step, or null without a level for it.</returns>
    public static KnockbackState? Begin(GameDataSet data, Push push, double heading, uint frame)
    {
        ArgumentNullException.ThrowIfNull(data);
        IReadOnlyList<KnockbackLevel> levels = data.Movement.KnockbackLevels;
        if (!push.Counts || (levels.Count == 0 && !push.Throws))
        {
            return null;
        }

        if (push.Throws)
        {
            return new KnockbackState(0, KnockbackSide.Forward, heading, push, frame);
        }

        (KnockbackSide side, double turn) = SideOf(push.Direction, heading);
        // The client plays it along the heading as its frame stores it.
        return new KnockbackState(LevelOf(push.Strength, levels), side, PendulumRotations.Yaw(PendulumRotations.FromYaw(heading + turn, s_orientation), s_orientation), push, frame);
    }

    /// <summary>The level a strength plays: its own, else the nearest one passed on the way to it.</summary>
    /// <param name="strength">The strength.</param>
    /// <param name="levels">The levels.</param>
    /// <returns>Index into <paramref name="levels"/>.</returns>
    public static int LevelOf(ForceMagnitude strength, IReadOnlyList<KnockbackLevel> levels)
    {
        ArgumentNullException.ThrowIfNull(levels);
        int best = 0;
        for (int index = 0; index < levels.Count; index++)
        {
            if (levels[index].Strength == strength)
            {
                return index;
            }

            ForceMagnitude low = strength < levels[best].Strength ? strength : levels[best].Strength;
            ForceMagnitude high = strength > levels[best].Strength ? strength : levels[best].Strength;
            best = levels[index].Strength >= low && levels[index].Strength < high ? index : best;
        }

        return best;
    }

    /// <summary>The side a push goes to and how far its animation turns from the character's heading.</summary>
    /// <param name="direction">The push's direction.</param>
    /// <param name="heading">The character's heading in radians.</param>
    /// <returns>The side, and the turn in radians.</returns>
    public static (KnockbackSide Side, double Turn) SideOf(Vector3D direction, double heading)
    {
        if (!double.IsFinite(heading) || !double.IsFinite(direction.X) || !double.IsFinite(direction.Y) || !double.IsFinite(direction.Z))
        {
            return (KnockbackSide.Forward, 0);
        }

        double length = Math.Sqrt((direction.X * direction.X) + (direction.Y * direction.Y) + (direction.Z * direction.Z));
        if (length > 0 && direction.Z / length < KnockbackParameters.DownwardDirectionZ)
        {
            return (KnockbackSide.Downward, 0);
        }

        double delta = Math.IEEERemainder(Math.Atan2(direction.Y, direction.X) - heading, 2 * Math.PI);
        (KnockbackSide side, double own) = (Math.Abs(delta) * 180 / Math.PI) switch
        {
            >= KnockbackParameters.BackwardDegrees => (KnockbackSide.Backward, Math.PI),
            > KnockbackParameters.SideDegrees => delta > 0 ? (KnockbackSide.Right, Math.PI / 2) : (KnockbackSide.Left, -Math.PI / 2),
            _ => (KnockbackSide.Forward, 0.0),
        };
        return (side, Math.IEEERemainder(delta - own, 2 * Math.PI));
    }

    /// <summary>The step on which a knockback ends: once its level's time is up, or its animation is over.</summary>
    /// <param name="level">The level.</param>
    /// <param name="side">The side.</param>
    /// <returns>The step, counted from one.</returns>
    public static int FinishStep(KnockbackLevel level, KnockbackSide side)
    {
        ArgumentNullException.ThrowIfNull(level);
        return level.Clips[(int)side] is { } clip
            ? RootMotion.LastStep(clip, side == KnockbackSide.Downward ? KnockbackParameters.DownwardDuration : level.Duration)
            : 1;
    }

    /// <summary>The horizontal velocity of an animation's root motion on a step.</summary>
    /// <param name="level">The level.</param>
    /// <param name="knockback">The knockback.</param>
    /// <param name="step">The step, counted from one.</param>
    /// <param name="seconds">Simulation step duration.</param>
    /// <returns>The world velocity.</returns>
    public static Vector3D Velocity(KnockbackLevel level, KnockbackState knockback, int step, double seconds)
    {
        ArgumentNullException.ThrowIfNull(level);
        return RootMotion.Velocity(level.Clips[(int)knockback.Side], knockback.Heading, step, seconds);
    }

    /// <summary>The velocity a throw gives.</summary>
    /// <param name="push">The throw (<see cref="Push.Throws"/>).</param>
    /// <returns>The world velocity.</returns>
    public static Vector3D Launch(Push push)
    {
        Vector3D way = push.Direction;
        double scale = push.Speed / Math.Sqrt((way.X * way.X) + (way.Y * way.Y) + (way.Z * way.Z));
        return new Vector3D(way.X * scale, way.Y * scale, way.Z * scale);
    }
}
