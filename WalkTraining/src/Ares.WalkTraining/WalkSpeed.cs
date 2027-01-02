using System.Diagnostics;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.WalkTraining.Places;
using Ares.WalkTraining.Recording;

namespace Ares.WalkTraining;

/// <summary>How fast ARCs can be simulated.</summary>
/// <param name="Threads">How many threads worked.</param>
/// <param name="Steps">How many steps of the physics all of them did in a second.</param>
/// <param name="Decisions">How many decisions of a network that is; 0 for a walk without one.</param>
public readonly record struct WalkSpeed(int Threads, double Steps, double Decisions)
{
    private const double StepSeconds = ArcWalking.StepSeconds;

    // How many steps an ARC walks before it starts again, which is before the made-up ground ends, and how long it walks before that is counted, in seconds.
    private const int Batch = 300;
    private const double WarmUp = 1;

    /// <summary>Measures it. Every thread has an ARC of its own that walks straight on over the place, again and again.</summary>
    /// <param name="subject">The ARC.</param>
    /// <param name="candidate">How it walks.</param>
    /// <param name="place">Where.</param>
    /// <param name="threads">How many threads.</param>
    /// <param name="seconds">For how long.</param>
    /// <returns>The speed.</returns>
    public static WalkSpeed Measure(WalkSubject subject, WalkCandidate candidate, WalkPlace place, int threads, double seconds)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(place);
        CollisionWorld? world = place.Ground();
        double[] speeds = new double[threads];
        Thread[] all = [.. Enumerable.Range(0, threads).Select(index => new Thread(() => speeds[index] = Walk(index)))];
        foreach (Thread thread in all)
        {
            thread.Start();
        }

        foreach (Thread thread in all)
        {
            thread.Join();
        }

        double steps = speeds.Sum();
        return new WalkSpeed(threads, steps, steps * StepSeconds * candidate.DecisionsPerSecond);

        double Walk(int seed)
        {
            IArcRig rig = candidate.Make(subject, world, seed);
            _ = Steps(rig, WarmUp);
            return Steps(rig, seconds);
        }

        // How many steps a second it does for so long.
        double Steps(IArcRig rig, double time)
        {
            double speed = subject.Profile.IdleSpeed;
            double ahead = (rig as ArcTrainedRig)?.LookAhead(speed) ?? WalkGuide.LookAhead;
            long start = Stopwatch.GetTimestamp();
            int batches = 0;
            while (Stopwatch.GetElapsedTime(start).TotalSeconds < time)
            {
                rig.Place(Double3.From(place.Way[0]), 0);
                for (int step = 0; step < Batch; step++)
                {
                    rig.Step(StepSeconds, new ArcStrideOrder(rig.Ground with { X = rig.Ground.X + ahead, Y = 0 }, speed, 1e6, null));
                }

                batches++;
            }

            return batches * Batch / Stopwatch.GetElapsedTime(start).TotalSeconds;
        }
    }
}
