using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Gait;

/// <summary>The rhythm a giant steps in, and how its body moves along with it.</summary>
/// <param name="gait">How it walks.</param>
internal sealed class ArcGaitCycle(ArcGait gait)
{
    // The least a rhythm is divided by.
    private const double Least = 1e-4;

    private readonly ArcGaitRhythm _rhythm = gait.Rhythm;
    private readonly ArcGaitBob _bob = gait.Bob;

    /// <summary>How long all its legs take to step once, in seconds.</summary>
    public double Seconds { get; private set; } = 1;

    /// <summary>How far it is in that, from 0 to 1.</summary>
    public double Phase { get; private set; }

    /// <summary>Goes on for a step.</summary>
    /// <param name="seconds">Length of the step.</param>
    /// <param name="wanted">The speed it wants.</param>
    /// <param name="spin">How fast it turns, in radians per second.</param>
    public void Step(double seconds, double wanted, double spin)
    {
        Seconds += (Wanted(wanted, spin) - Seconds) * Math.Clamp(seconds * _rhythm.Sharpness, 0, 1);
        Phase = (Phase + (seconds / Seconds)) % 1;
    }

    /// <summary>How fast its body moves along with its steps, in its own space.</summary>
    /// <param name="speed">How fast it goes.</param>
    /// <returns>The velocity.</returns>
    public Double3 Bob(double speed)
    {
        double share = Math.Min(1, speed / _bob.FullSpeed);
        Double3 fast = Double3.From(_bob.Least) + ((Double3.From(_bob.Most) - Double3.From(_bob.Least)) * share);
        Double3 scale = share < 1 ? At(_bob.ByShare.Move, share, 1) : new Double3(1, 1, 1);
        Double3 move = At(_bob.Motion.Move, Phase, 0);
        return new Double3(fast.X * scale.X * move.X, fast.Y * scale.Y * move.Y, fast.Z * scale.Z * move.Z);
    }

    /// <summary>How its body is turned along with its steps, in its own space.</summary>
    /// <param name="speed">How fast it goes.</param>
    /// <returns>The rotation.</returns>
    public Quaternion Sway(double speed)
    {
        double share = Math.Min(1, speed / _bob.FullSpeed);
        Double3 scale = share < 1 ? At(_bob.ByShare.Turn, share, 1) : new Double3(1, 1, 1);
        Double3 turn = At(_bob.Motion.Turn, Phase, 0);
        return ArcHoverMath.FromRotator(new Rotator(turn.Y * scale.Y, turn.Z * scale.Z, turn.X * scale.X));
    }

    /// <summary>When the first leg of a group steps.</summary>
    /// <param name="group">The group.</param>
    /// <returns>It.</returns>
    public ArcGaitTiming Of(int group)
    {
        ArcGaitSteps steps = gait.Groups[group];
        (double lift, double plant) = (steps.Lift, steps.Plant);
        int groups = gait.Groups.Count;
        if (_rhythm.Phased && groups > 1)
        {
            double scale = _rhythm.Scaled ? 1.0 / groups : 1;
            double later = (double)group / groups;
            (lift, plant) = (((lift * scale) + later) % 1, ((plant * scale) + later) % 1);
        }

        double length = plant > lift ? plant - lift : 1 - (lift - plant);
        return ArcGaitTiming.At(Seconds, length, Until(plant), Until((plant + ((1 - length) * steps.Bias)) % 1), Until(lift));
    }

    private double Until(double phase) => Phase > phase ? 1 - Phase + phase : phase - Phase;

    // Between the rhythm for its speed and the one for its turn: more like the stronger one the further that is from its usual one.
    private double Wanted(double speed, double spin)
    {
        double turn = 1 / Math.Max(Least, FloatCurve.Evaluate(_rhythm.ByTurn, spin, 1));
        double move = 1 / Math.Max(Least, FloatCurve.Evaluate(_rhythm.BySpeed, speed, 1));
        double both = Math.Sqrt(turn * move);
        double share = (turn, move) switch
        {
            ( >= 1, >= 1) => ArcHoverMath.Lerp(both, Math.Max(turn, move), Math.Max(1 - (1 / turn), 1 - (1 / move))),
            ( <= 1, <= 1) => ArcHoverMath.Lerp(both, Math.Min(turn, move), Math.Max(1 - turn, 1 - move)),
            _ => both,
        };
        return share * _rhythm.CycleSeconds;
    }

    private static Double3 At(ArcGaitCurves curves, double time, double fallback) =>
        new(FloatCurve.Evaluate(curves.X, time, fallback), FloatCurve.Evaluate(curves.Y, time, fallback), FloatCurve.Evaluate(curves.Z, time, fallback));
}
