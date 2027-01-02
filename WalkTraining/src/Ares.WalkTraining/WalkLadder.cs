using System.Globalization;
using System.Text;
using Ares.WalkTraining.Places;
using Ares.WalkTraining.Recording;

namespace Ares.WalkTraining;

/// <summary>How hard ground may get until an ARC no longer gets over it: every kind of ground, level after level.</summary>
public sealed class WalkLadder
{
    // How many grounds of each kind and level it tries.
    private const int Grounds = 4;

    // It can walk a level when it gets over this many of its grounds.
    private const int Enough = 3;

    private static readonly Lazy<WalkPlace>[] s_places =
    [
        .. from kind in WalkGrounds.Kinds
           from level in Enumerable.Range(0, WalkGrounds.Levels)
           from ground in Enumerable.Range(0, Grounds)
           select new Lazy<WalkPlace>(() => WalkGrounds.Measured(kind, level, ground)),
    ];

    private readonly int[,] _arrived;

    private WalkLadder(string name, bool physical, int[,] arrived) => (Name, Physical, _arrived) = (name, physical, arrived);

    /// <summary>Whether physics moves it. What is only worked out glides over anything.</summary>
    public bool Physical { get; }

    private string Name { get; }

    // The average over all kinds of how many levels it gets over, without a break from the first one on.
    private double Height => WalkGrounds.Kinds.Average(Reached);

    /// <summary>Lets a way of walking try all of it.</summary>
    /// <param name="subject">The ARC.</param>
    /// <param name="candidate">The way of walking.</param>
    /// <param name="threads">How many walks at a time.</param>
    /// <returns>How far it got.</returns>
    public static WalkLadder Climb(WalkSubject subject, WalkCandidate candidate, int threads)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        WalkRecorder recorder = new(subject);
        int[,] arrived = new int[WalkGrounds.Kinds.Count, WalkGrounds.Levels];
        _ = Parallel.For(0, s_places.Length, new ParallelOptions { MaxDegreeOfParallelism = threads }, index =>
        {
            WalkRecording walk = recorder.Record(candidate, s_places[index].Value, index + 1);
            if (walk is { Arrived: true, Fell: null })
            {
                _ = Interlocked.Increment(ref arrived[index / Grounds / WalkGrounds.Levels, index / Grounds % WalkGrounds.Levels]);
            }
        });
        return new WalkLadder(candidate.Name, candidate.DecisionsPerSecond > 0, arrived);
    }

    /// <summary>How many levels of a kind it gets over, from the first one on.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The count.</returns>
    public int Reached(string kind)
    {
        int index = WalkGrounds.Kinds.Index().First(known => known.Item == kind).Index;
        return Enumerable.Range(0, WalkGrounds.Levels).TakeWhile(level => _arrived[index, level] >= Enough).Count();
    }

    /// <summary>Lets ways of walking try stretches of the maps, which have no levels: either they arrive or they don't.</summary>
    /// <param name="subject">The ARC.</param>
    /// <param name="candidates">The ways of walking.</param>
    /// <param name="stretches">The stretches.</param>
    /// <param name="tries">How often each tries each of them.</param>
    /// <param name="threads">How many walks at a time.</param>
    /// <returns>The table: how often each arrived.</returns>
    public static string Arrivals(WalkSubject subject, IReadOnlyList<WalkCandidate> candidates, IReadOnlyList<WalkPlace> stretches, int tries, int threads)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(stretches);
        WalkRecorder recorder = new(subject);
        StringBuilder text = new();
        _ = text.AppendLine($"{$"arrived of {tries} tries",-40}{string.Concat(candidates.Select(static candidate => candidate.Name.PadLeft(18)))}");
        int[] sums = new int[candidates.Count];
        foreach (WalkPlace stretch in stretches)
        {
            int[] arrived =
            [
                .. candidates.Select(candidate => Enumerable.Range(1, tries).AsParallel().WithDegreeOfParallelism(threads)
                    .Count(seed => recorder.Record(candidate, stretch, seed) is { Arrived: true, Fell: null })),
            ];
            sums = [.. sums.Zip(arrived, static (sum, more) => sum + more)];
            _ = text.AppendLine($"  {stretch.Name,-38}{string.Concat(arrived.Select(static count => $"{count}".PadLeft(18)))}");
        }

        _ = text.AppendLine($"{$"  all {stretches.Count * tries}",-40}{string.Concat(sums.Select(static count => $"{count}".PadLeft(18)))}");
        return text.ToString();
    }

    /// <summary>Several ways of walking next to each other.</summary>
    /// <param name="ladders">How far each got.</param>
    /// <returns>The table: how many levels they get over, and of how many grounds of each level they reached the end.</returns>
    public static string Table(IReadOnlyList<WalkLadder> ladders)
    {
        ArgumentNullException.ThrowIfNull(ladders);
        StringBuilder text = new();
        _ = text.AppendLine($"{$"levels of {WalkGrounds.Levels} (arrived of {Grounds} at each)",-40}{string.Concat(ladders.Select(static ladder => ladder.Name.PadLeft(18)))}");
        foreach ((int index, string kind) in WalkGrounds.Kinds.Index())
        {
            _ = text.AppendLine($"  {kind,-38}{string.Concat(ladders.Select(ladder => $"{ladder.Reached(kind)} ({string.Concat(Enumerable.Range(0, WalkGrounds.Levels).Select(level => ladder._arrived[index, level]))})".PadLeft(18)))}");
        }

        _ = text.AppendLine($"{"  average",-40}{string.Concat(ladders.Select(static ladder => ladder.Height.ToString("0.0", CultureInfo.InvariantCulture).PadLeft(18)))}");
        _ = text.AppendLine($"{"  moved by physics",-40}{string.Concat(ladders.Select(static ladder => (ladder.Physical ? "yes" : "NO").PadLeft(18)))}");
        if (ladders.Any(static ladder => !ladder.Physical))
        {
            _ = text.AppendLine("  Nothing can topple or hold up a walk without physics, so its levels say nothing about how good it is. Only compare walks that physics moves.");
        }

        return text.ToString();
    }
}
