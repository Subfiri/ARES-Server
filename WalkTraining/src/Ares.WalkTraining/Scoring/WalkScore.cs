using Ares.WalkTraining.Measuring;

namespace Ares.WalkTraining.Scoring;

/// <summary>How a number of a walk compares with what it should be.</summary>
/// <param name="Target">What it should be.</param>
/// <param name="Value">What it is on average; null when the walks ended too early for it.</param>
public sealed record WalkComparison(WalkTarget Target, double? Value)
{
    /// <summary>The most one number can cost. So no number, however far off, hides what the others say.</summary>
    public const double MostPoints = 10;

    /// <summary>How far it is off, counted in <see cref="WalkTarget.Unit"/>.</summary>
    public double Distance => Value is { } value ? Math.Abs(Target.Measure.Difference(value, Target.Value)) / Target.Unit : double.PositiveInfinity;

    /// <summary>What it costs: nothing as near as another walk of the same kind would be, then its distance beyond that.</summary>
    public double Points => Math.Clamp(Distance - 1, 0, MostPoints);
}

/// <summary>How near walks are to what they should be: 0 is as near as walks of the same kind are to each other, and 10 the farthest off.</summary>
/// <param name="Places">The numbers at each place.</param>
public sealed record WalkScore(IReadOnlyDictionary<string, IReadOnlyList<WalkComparison>> Places)
{
    /// <summary>All of it in one number: every place counts the same, and at a place every topic.</summary>
    public double Total => Places.Keys.Average(At);

    /// <summary>The share of all numbers that are as near as another walk of the same kind would be.</summary>
    public double Fitting => All().Average(static number => number.Points > 0 ? 0.0 : 1);

    /// <summary>How far off the numbers are on average, counted in <see cref="WalkTarget.Unit"/>; none counts as more than <see cref="WalkComparison.MostPoints"/>.</summary>
    public double Distance => All().Average(static number => Math.Min(number.Distance, WalkComparison.MostPoints));

    /// <summary>Compares walks.</summary>
    /// <param name="targets">What they should be like.</param>
    /// <param name="runs">The walks, at least at one place of the targets.</param>
    /// <returns>The score, for the places that both have.</returns>
    public static WalkScore Of(WalkTargets targets, IEnumerable<WalkRun> runs)
    {
        ArgumentNullException.ThrowIfNull(targets);
        return new WalkScore(runs.GroupBy(static run => run.Place).Where(place => targets.Places.ContainsKey(place.Key)).ToDictionary(
            static place => place.Key,
            IReadOnlyList<WalkComparison> (place) => [.. targets.Places[place.Key].Select(target => new WalkComparison(target, Average(target.Measure, place)))]));
    }

    /// <summary>The score at a place.</summary>
    /// <param name="place">The place.</param>
    /// <returns>The average of its topics.</returns>
    public double At(string place) => Places[place].GroupBy(static number => number.Target.Measure.Topic).Average(static topic => topic.Average(static number => number.Points));

    /// <summary>The score of each topic over all places.</summary>
    /// <returns>The scores.</returns>
    public IReadOnlyDictionary<WalkTopic, double> Topics() =>
        All().GroupBy(static number => number.Target.Measure.Topic).ToDictionary(static topic => topic.Key, static topic => topic.Average(static number => number.Points));

    /// <summary>The score of each leg over all places, so that one bad leg shows.</summary>
    /// <returns>The scores.</returns>
    public IReadOnlyDictionary<string, double> Legs() =>
        All().Where(static number => number.Target.Measure.Leg is not null).GroupBy(static number => number.Target.Measure.Leg!).ToDictionary(static leg => leg.Key, static leg => leg.Average(static number => number.Points));

    /// <summary>What each number costs over all places, the worst first.</summary>
    /// <returns>The numbers.</returns>
    public IReadOnlyList<(WalkMeasure Measure, double Points)> Worst() =>
        [.. All().GroupBy(static number => number.Target.Measure).Select(static measure => (measure.Key, measure.Average(static number => number.Points))).OrderByDescending(static measure => measure.Item2)];

    private IEnumerable<WalkComparison> All() => Places.Values.SelectMany(static numbers => numbers);

    private static double? Average(WalkMeasure measure, IEnumerable<WalkRun> runs)
    {
        double[] values = [.. runs.Select(run => run.Numbers.GetValueOrDefault(measure, double.NaN)).Where(static value => !double.IsNaN(value))];
        return values.Length == 0 ? null : measure.Average(values);
    }
}
