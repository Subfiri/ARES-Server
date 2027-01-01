using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.Tests.World;

/// <summary>How an ARC that learned to walk does so over level ground.</summary>
/// <param name="Speed">How fast it goes along, in centimetres per second.</param>
/// <param name="StepSeconds">How long a step takes: an ARC drags some of its feet, so the leg that lifts its foot most often tells.</param>
/// <param name="Up">How fast it goes up and down, as the root of the mean square, in centimetres per second.</param>
/// <param name="Tilt">How far it leans on average, in degrees.</param>
/// <param name="Facing">How far from its way it faces on average, in degrees.</param>
/// <param name="Standing">The share of the time that as many of its feet stand, by their number.</param>
internal sealed record TrainedStride(double Speed, double StepSeconds, double Up, double Tilt, double Facing, IReadOnlyList<double> Standing)
{
    // A foot is up from this height until it is down at the other, in centimetres, and stands while it is slower than this.
    private const double High = 20;
    private const double Low = 8;
    private const double StandingSpeed = 100;

    private const int Ticks = 30 * 40;
    private const double Seconds = Ticks * ArcWalking.StepSeconds;
    private const double Far = 1e6;

    /// <summary>Lets an ARC walk, from where it stands on level ground at height 0.</summary>
    /// <param name="rig">The ARC.</param>
    /// <param name="speed">How fast it is to go, in centimetres per second.</param>
    /// <param name="aside">How far to the left of its way it is to look, in degrees.</param>
    /// <returns>How it walks once it does.</returns>
    public static TrainedStride Of(ArcTrainedRig rig, double speed, double aside = 0)
    {
        Double3 look = ArcHoverMath.Rotate(ArcHoverMath.FromRotator(new Rotator(0, -aside, 0)), new Double3(Far, 0, 0));
        Walk(30 * 5);
        Double3[] feet = [.. rig.Poses.Select(static pose => pose.Foot)];
        bool[] swings = new bool[feet.Length];
        int[] steps = new int[feet.Length];
        double[] standing = new double[feet.Length + 1];
        Double3 start = rig.Location;
        (double up, double tilt, double facing) = (0, 0, 0);
        for (int tick = 0; tick < Ticks; tick++)
        {
            Walk(1);
            up += rig.Velocity.Z * rig.Velocity.Z;
            tilt += rig.Tilt;
            facing += ArcHoverMath.Angle(rig.Ahead, new Double3(1, 0, 0));
            int still = 0;
            for (int leg = 0; leg < feet.Length; leg++)
            {
                Double3 foot = rig.Poses[leg].Foot;
                steps[leg] += !swings[leg] && foot.Z > High ? 1 : 0;
                swings[leg] = foot.Z > (swings[leg] ? Low : High);
                still += ((foot - feet[leg]) with { Z = 0 }).Length() < StandingSpeed * ArcWalking.StepSeconds ? 1 : 0;
                feet[leg] = foot;
            }

            standing[still] += 1.0 / Ticks;
        }

        return new TrainedStride((rig.Location.X - start.X) / Seconds, Seconds / steps.Max(), Math.Sqrt(up / Ticks), tilt / Ticks, facing / Ticks, standing);

        void Walk(int ticks)
        {
            for (int tick = 0; tick < ticks; tick++)
            {
                rig.Step(ArcWalking.StepSeconds, new ArcStrideOrder(new Double3(rig.Location.X + rig.LookAhead(speed), 0, 0), speed, Far, aside == 0 ? null : rig.Location + look));
            }
        }
    }
}
