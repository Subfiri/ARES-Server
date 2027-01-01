namespace Ares.Raid.World.Enemies.Gait;

/// <summary>When a leg of a giant steps.</summary>
/// <param name="Cycle">How long all its legs take to step once, in seconds.</param>
/// <param name="Length">The share of that its foot is in the air.</param>
/// <param name="Progress">How far the step is, from 0 to 1.</param>
/// <param name="Down">Whether its foot is to stand.</param>
/// <param name="UntilPlant">The seconds until its foot comes down next.</param>
/// <param name="UntilMiddle">The seconds until it stood for half of the time after that.</param>
/// <param name="UntilLift">The seconds until its foot lifts next.</param>
internal readonly record struct ArcGaitTiming(double Cycle, double Length, double Progress, bool Down, double UntilPlant, double UntilMiddle, double UntilLift)
{
    // A step out of turn takes this share of a usual one at least, and waits for the next one that comes sooner than this.
    private const double LeastStep = 0.4;
    private const double Soon = 1.2;

    // A change of when a foot comes down that is not longer than this does not count.
    private const double SameSeconds = 0.055;

    /// <summary>The timing of a leg in the rhythm.</summary>
    /// <param name="cycle">How long all its legs take to step once, in seconds.</param>
    /// <param name="length">The share of that its foot is in the air.</param>
    /// <param name="untilPlant">The share until its foot comes down.</param>
    /// <param name="untilMiddle">The share until the middle of its time standing.</param>
    /// <param name="untilLift">The share until it lifts.</param>
    /// <returns>It.</returns>
    public static ArcGaitTiming At(double cycle, double length, double untilPlant, double untilMiddle, double untilLift)
    {
        double progress = 1 - (untilPlant / length);
        return new ArcGaitTiming(cycle, length, progress, progress < 0, untilPlant * cycle, untilMiddle * cycle, untilLift * cycle);
    }

    /// <summary>The timing of a later leg of the same group.</summary>
    /// <param name="share">How much later it steps, as a share of the cycle.</param>
    /// <returns>It.</returns>
    public ArcGaitTiming Later(double share) => share == 0
        ? this
        : At(Cycle, Length, (1 + (UntilPlant / Cycle) + share) % 1, (1 + (UntilMiddle / Cycle) + share) % 1, UntilLift / Cycle);

    /// <summary>The timing of a step out of turn.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="lift">When the foot lifts.</param>
    /// <param name="plant">When it comes down.</param>
    /// <returns>It.</returns>
    public ArcGaitTiming Instead(double now, double lift, double plant)
    {
        double progress = (now - lift) / (plant - lift);
        double untilPlant = Math.Max(0, plant - now);
        double untilMiddle = Math.Abs(untilPlant - UntilPlant) <= SameSeconds || !Down || untilPlant >= Length * Cycle ? UntilMiddle : (UntilLift - untilPlant) / 2;
        return this with
        {
            Down = progress is >= 1 or < 0,
            Progress = Math.Clamp(progress, 0, 1),
            UntilPlant = untilPlant,
            UntilMiddle = untilMiddle,
            UntilLift = now < lift ? lift - now : UntilLift,
        };
    }

    /// <summary>When a foot that lifts out of turn comes down.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>When.</returns>
    public double Landing(double now)
    {
        double least = Length * Cycle * LeastStep;
        return Down && UntilPlant >= Length * Cycle * Soon ? now + least : now + Math.Max(UntilPlant, least);
    }
}
