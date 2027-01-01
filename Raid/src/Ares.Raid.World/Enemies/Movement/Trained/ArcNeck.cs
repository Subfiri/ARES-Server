using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Movement.Trained;

/// <summary>
/// What holds the head of an ARC that physics moves: a spring keeps its pivot level on the body, and another one turns the head
/// on that. Both only pull, so the head sways with the steps of the ARC, and its weight sways the ARC.
/// </summary>
/// <param name="body">The ARC's body.</param>
/// <param name="neck">The head on its pivot.</param>
internal sealed class ArcNeck(ArcJointedBody body, ArcLimb neck)
{
    // The pivot is held level up to some tilt of the body, and tilts along more and more beyond: the height of the body's up axis
    // from which on it only follows the body.
    private const double LeastUpright = 0.8;

    private readonly int _pivot = ArcWalkerFrame.UpperOf(body.Limbs.Length);
    private readonly int _head = ArcWalkerFrame.LowerOf(body.Limbs.Length);

    /// <summary>How the pivot is turned.</summary>
    public Quaternion Pivot => body.Turns[_pivot];

    /// <summary>How the body is turned.</summary>
    public Quaternion Body => body.Turn;

    /// <summary>Where the head is and how it is turned.</summary>
    public (Double3 Place, Quaternion Turn) Head => (body.Places[_head], body.Turns[_head]);

    /// <summary>Where the head is and how it is turned in the body's own space.</summary>
    public (Double3 Place, Quaternion Turn) OnBody => (ArcHoverMath.RotateInverse(body.Turn, Head.Place - body.Place), Between(body.Turn, Head.Turn));

    /// <summary>How the pivot is to be turned so that it is as level as it is held on the body as that is turned now, facing where it does.</summary>
    /// <param name="rest">How it is turned against the body at rest.</param>
    /// <returns>The turn.</returns>
    public Quaternion Level(Quaternion rest)
    {
        double upright = Math.Clamp((ArcHoverMath.Rotate(body.Turn, ArcHoverMath.Up).Z - LeastUpright) / (1 - LeastUpright), 0, 1);
        Double3 ahead = ArcHoverMath.SafeNormal2D(ArcHoverMath.Rotate(ArcHoverMath.Multiply(Pivot, ArcHoverMath.Inverse(rest)), new Double3(1, 0, 0)));
        Quaternion carried = ArcHoverMath.Multiply(body.Turn, rest);
        return ahead == default ? carried : ArcHoverMath.Slerp(carried, ArcHoverMath.Multiply(ArcHoverMath.FromZx(ArcHoverMath.Up, ahead), rest), upright);
    }

    /// <summary>Changes where the springs pull to.</summary>
    /// <param name="pivot">How the pivot is to be turned.</param>
    /// <param name="head">How the head is to be turned; only its turn on the pivot counts.</param>
    public void Turn(Quaternion pivot, Quaternion head)
    {
        ArcLimbFrame frame = neck.Frame;
        neck.HipTarget = Between(ArcHoverMath.Multiply(body.Turn, frame.HipAtBody), ArcHoverMath.Multiply(pivot, frame.HipAtUpper));
        Quaternion turned = Between(ArcHoverMath.Multiply(Pivot, frame.KneeAtUpper), ArcHoverMath.Multiply(head, frame.KneeAtLower));
        neck.KneeTarget = 2 * Math.Atan2(turned.X, turned.W);
    }

    /// <summary>Lets the springs hold both as they are against the body now.</summary>
    public void Hold() => Turn(Pivot, Head.Turn);

    private static Quaternion Between(Quaternion first, Quaternion second) => ArcHoverMath.Multiply(ArcHoverMath.Inverse(first), second);
}
