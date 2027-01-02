using Ares.WalkTraining.Measuring;
using Ares.WalkTraining.Places;
using Ares.WalkTraining.Recording;

namespace Ares.WalkTraining;

/// <summary>A walk that was measured.</summary>
/// <param name="Candidate">The name of the way of walking.</param>
/// <param name="Place">The name of the place.</param>
/// <param name="Seed">The seed of what was random.</param>
/// <param name="Numbers">What was measured.</param>
public sealed record WalkRun(string Candidate, string Place, int Seed, IReadOnlyDictionary<WalkMeasure, double> Numbers);

/// <summary>Lets ways of walking walk over the same places and measures them.</summary>
/// <param name="subject">The ARC.</param>
/// <param name="threads">How many walks at a time.</param>
public sealed class WalkSuite(WalkSubject subject, int threads)
{
    private readonly WalkRecorder _recorder = new(subject);

    /// <summary>Measures a way of walking.</summary>
    /// <param name="candidate">The way of walking.</param>
    /// <param name="places">Where it walks.</param>
    /// <param name="seeds">The seeds: one walk at each place for each of them.</param>
    /// <returns>The walks, in the order of the places and the seeds, whatever order they were walked in.</returns>
    public IReadOnlyList<WalkRun> Run(WalkCandidate candidate, IEnumerable<WalkPlace> places, IReadOnlyCollection<int> seeds)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        return
        [
            .. places.SelectMany(place => seeds.Select(seed => (Place: place, Seed: seed))).AsParallel().AsOrdered().WithDegreeOfParallelism(threads)
                .WithExecutionMode(ParallelExecutionMode.ForceParallelism).Select(walk => new WalkRun(candidate.Name, walk.Place.Name, walk.Seed,
                    WalkNumbers.Of(_recorder.Record(candidate, walk.Place, walk.Seed), subject.Frame))),
        ];
    }
}
