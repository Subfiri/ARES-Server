using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The hole a raid's Frigate leaves in the clouds (<see cref="FrigateCloudHole"/>): it opens around the place where the ship
/// comes out below them, a moment before it does.
/// </summary>
/// <param name="Actor">Class path of the actor that opens the clouds on the clients.</param>
/// <param name="OpensAfter">Seconds into the ship's way down it opens.</param>
/// <param name="Seconds">Seconds until the clouds are closed again.</param>
/// <param name="Location">Where the ship comes out below the clouds.</param>
/// <param name="Yaw">The ship's heading there, in degrees.</param>
public sealed record CloudHole(string Actor, double OpensAfter, double Seconds, Vector3D Location, double Yaw)
{
    // How the game looks for the place: along the way in steps, then by halves within a step.
    private const double StepSeconds = 0.02;
    private const int Halvings = 12;

    // How far before and after the place the way is taken for the heading, in seconds.
    private const double HeadingSeconds = 0.05;

    // A way that moves less than this over the ground, in centimetres, has no heading of its own.
    private const double Still = 1e-4;

    /// <summary>The hole a ship leaves on its way down.</summary>
    /// <param name="hole">What the ship leaves.</param>
    /// <param name="pose">The place it comes down to.</param>
    /// <param name="cloudBottom">World altitude of the underside of the clouds, or null for a sky without any.</param>
    /// <returns>The hole, or null when the ship does not come through the clouds.</returns>
    public static CloudHole? Of(FrigateCloudHole hole, FrigatePose pose, double? cloudBottom)
    {
        ArgumentNullException.ThrowIfNull(hole);
        ArgumentNullException.ThrowIfNull(pose);
        if (cloudBottom is not { } bottom
            || !double.IsFinite(bottom)
            || !double.IsFinite(pose.Yaw)
            || !double.IsFinite(pose.Location.X)
            || !double.IsFinite(pose.Location.Y)
            || !double.IsFinite(pose.Location.Z)
            || hole.Up.Count == 0)
        {
            return null;
        }

        double last = hole.Up[^1].Time;
        double above = 0;
        for (int step = 1; above < last; step++)
        {
            double below = Math.Min(step * StepSeconds, last);
            if (At(above).Z >= bottom && At(below).Z < bottom)
            {
                for (int half = 0; half < Halvings; half++)
                {
                    double middle = (above + below) / 2;
                    (above, below) = At(middle).Z >= bottom ? (middle, below) : (above, middle);
                }

                return new CloudHole(hole.Actor, Math.Max(0, below - hole.LeadSeconds), hole.Seconds, At(below), Heading(below));
            }

            above = below;
        }

        return null;

        // Where the ship is on its way.
        Vector3D At(double seconds)
        {
            double forward = FloatCurve.Evaluate(hole.Forward, seconds, 0);
            double right = FloatCurve.Evaluate(hole.Right, seconds, 0);
            (double sin, double cos) = Math.SinCos(pose.Yaw * Math.PI / 180);
            return new Vector3D(pose.Location.X + (forward * cos) - (right * sin), pose.Location.Y + (forward * sin) + (right * cos), pose.Location.Z + FloatCurve.Evaluate(hole.Up, seconds, 0));
        }

        double Heading(double seconds)
        {
            Vector3D from = At(Math.Max(0, seconds - HeadingSeconds));
            Vector3D to = At(Math.Min(last, seconds + HeadingSeconds));
            (double x, double y) = (to.X - from.X, to.Y - from.Y);
            return Math.Abs(x) <= Still && Math.Abs(y) <= Still ? pose.Yaw : Math.Atan2(y, x) * 180 / Math.PI;
        }
    }
}
