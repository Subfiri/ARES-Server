using Ares.Common.GameData;

namespace Ares.Raid.World.Enemies.Movement.Trained;

/// <summary>A way of walking an ARC learned, with the network that walks it.</summary>
/// <param name="Walk">The way of walking.</param>
/// <param name="Network">Its network.</param>
public sealed record ArcTrainedStep(ArcTrainedWalk Walk, ArcWalkNetwork Network);

/// <summary>
/// The ways of walking one class of ARC learned. They never change, so all ARCs of the class share them.
/// </summary>
public sealed class ArcTrainedGaits
{
    private readonly Dictionary<(ArcTrainedGait Gait, bool Maimed), ArcTrainedStep> _steps;

    private ArcTrainedGaits(ArcWalkerFrame frame, Dictionary<(ArcTrainedGait Gait, bool Maimed), ArcTrainedStep> steps)
    {
        Frame = frame;
        _steps = steps;
        Walks = [.. steps.Values.Select(step => step.Walk)];
        WalkSpeed = Choose(ArcTrainedGait.Walk, maimed: false).Walk.Senses.OfType<ArcPaceSense>().Select(pace => pace.MostSpeed).FirstOrDefault(double.PositiveInfinity);
        MostSpeed = steps.ContainsKey((ArcTrainedGait.Sprint, false)) ? double.PositiveInfinity : WalkSpeed;
    }

    /// <summary>The body they are for.</summary>
    internal ArcWalkerFrame Frame { get; }

    /// <summary>All of them.</summary>
    internal IReadOnlyList<ArcTrainedWalk> Walks { get; }

    /// <summary>The fastest it learned to go at its walk, in centimetres per second; faster, it sprints.</summary>
    internal double WalkSpeed { get; }

    /// <summary>The fastest it can be told to go, in centimetres per second: the speed of its walk for one that never learned to sprint.</summary>
    internal double MostSpeed { get; }

    /// <summary>The ways of walking of an ARC.</summary>
    /// <param name="walker">How the ARC is built.</param>
    /// <param name="steps">The ways it learned.</param>
    /// <returns>Them, or null when they are not for that body or it never learned to walk or to stand.</returns>
    public static ArcTrainedGaits? Of(ArcWalker walker, IEnumerable<ArcTrainedStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        ArcTrainedStep[] learned = [.. steps];
        if (learned.Length == 0 || ArcWalkerFrame.Of(walker) is not { } frame)
        {
            return null;
        }

        Dictionary<(ArcTrainedGait, bool), ArcTrainedStep> fitting = [];
        foreach (ArcTrainedStep step in learned.Where(step => Fits(step.Walk, frame)))
        {
            fitting.TryAdd((step.Walk.Gait, step.Walk.Maimed), step);
        }

        return fitting.ContainsKey((ArcTrainedGait.Walk, false)) && fitting.ContainsKey((ArcTrainedGait.Stand, false)) ? new ArcTrainedGaits(frame, fitting) : null;
    }

    /// <summary>The way of walking for a moment.</summary>
    /// <param name="gait">How it moves: one it learned.</param>
    /// <param name="maimed">Whether it lost a part of a leg.</param>
    /// <returns>The way; the one for whole legs when it never learned to walk without them.</returns>
    internal ArcTrainedStep Choose(ArcTrainedGait gait, bool maimed) => _steps.GetValueOrDefault((gait, maimed)) ?? _steps[(gait, false)];

    // Each joint has an action and so may each leg for its friction, and the body two ways to point, by three values each.
    private static bool Fits(ArcTrainedWalk walk, ArcWalkerFrame frame) =>
        walk.Actions == (frame.Limbs.Length * (ArcLimb.Speeds + (walk.Drives.Grip is null ? 0 : 1))) + (walk.Drives.Twist > 0 ? ArcTrainedWalker.TwistActions : 0)
        && ArcWalkSenses.Count(walk, frame.Limbs.Length) == walk.Features;
}
