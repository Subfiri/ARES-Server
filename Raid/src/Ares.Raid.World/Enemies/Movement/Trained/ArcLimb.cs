using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Movement.Trained;

/// <summary>A leg of an ARC that physics moves: what is left of it, and how the drives of its two joints want them turned.</summary>
/// <param name="frame">How it is built.</param>
internal sealed class ArcLimb(ArcLimbFrame frame)
{
    /// <summary>How many ways its joints turn: three at the hip, one at the knee.</summary>
    public const int Speeds = 4;

    /// <summary>How it is built.</summary>
    public ArcLimbFrame Frame => frame;

    /// <summary>Whether it has its upper part.</summary>
    public bool HasUpper { get; set; } = true;

    /// <summary>Whether it has its lower part; without the upper one it does not.</summary>
    public bool HasLower { get; set; } = true;

    /// <summary>How the drive of the hip wants it turned.</summary>
    public Quaternion HipTarget { get; set; } = frame.HipAtRest;

    /// <summary>How far the drive of the knee wants it folded, in radians.</summary>
    public double KneeTarget { get; set; } = frame.KneeAtRest;

    /// <summary>The friction its lower part is given; null where that is what it is made of.</summary>
    public double? Grip { get; set; }

    /// <summary>How a joint is turned: its twist about the first axis of its frame, then its swings about the third and the second, in radians.</summary>
    /// <param name="turn">How the joint's frame at the second part is turned against the one at the first.</param>
    /// <returns>The angles.</returns>
    public static (double Twist, double Swing1, double Swing2) Angles(Quaternion turn)
    {
        double sign = turn.W < 0 ? -1 : 1;
        double length = sign * Math.Sqrt((turn.X * turn.X) + (turn.W * turn.W));
        Quaternion twist = Math.Abs(length) < 1e-9 ? Quaternion.Identity : new Quaternion(turn.X / length, 0, 0, turn.W / length);
        Quaternion swing = ArcHoverMath.Multiply(new Quaternion(turn.X * sign, turn.Y * sign, turn.Z * sign, turn.W * sign), ArcHoverMath.Inverse(twist));
        double side = swing.W < 0 ? -1 : 1;
        return (2 * Math.Atan2(twist.X, twist.W), 4 * Math.Atan2(swing.Z * side, 1 + (swing.W * side)), 4 * Math.Atan2(swing.Y * side, 1 + (swing.W * side)));
    }
}

/// <summary>How the drives of an ARC's joints pull, measured by the turning they cause and not by force, so that heavy and light parts follow alike.</summary>
/// <param name="Stiffness">How hard they pull to where the joint should be.</param>
/// <param name="Damping">How hard they brake.</param>
/// <param name="MostForce">The most one gives in a tick.</param>
internal readonly record struct ArcJointDrives(double Stiffness, double Damping, double MostForce)
{
    /// <summary>How hard a joint is stopped at its limit, for each kilogram that its two parts weigh on average.</summary>
    public const double LimitStiffness = 5e6;

    /// <summary>How hard it is braked there.</summary>
    public const double LimitDamping = 5e5;

    /// <summary>
    /// Joints without strength: nothing turns them, and they rub. That is a guess: too little to hold a leg up, and enough
    /// for the body to come to rest on them instead of slowly rolling over.
    /// </summary>
    public static ArcJointDrives Slack { get; } = new(0, 60, 3e5);
}
