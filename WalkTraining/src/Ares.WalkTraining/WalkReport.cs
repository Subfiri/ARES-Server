using System.Globalization;
using System.Text;
using Ares.WalkTraining.Measuring;
using Ares.WalkTraining.Scoring;

namespace Ares.WalkTraining;

/// <summary>Writes measured walks and their scores as tables.</summary>
public static class WalkReport
{
    private const int NameWidth = 50;
    private const int Width = 14;

    // What a table of walks also shows, as it says the most about how a walk looks.
    private static readonly string[] s_shown = ["speed", "step cycle", "speed upward", "tilt", "body over its lowest foot", "feet that stand"];

    /// <summary>The numbers of a way of walking at one place.</summary>
    /// <param name="runs">The walks.</param>
    /// <param name="place">The place.</param>
    /// <returns>A line for each number.</returns>
    public static string Numbers(IEnumerable<WalkRun> runs, string place)
    {
        StringBuilder text = new();
        IEnumerable<IGrouping<WalkMeasure, double>> numbers = from run in runs where run.Place == place from number in run.Numbers group number.Value by number.Key;
        foreach (IGrouping<WalkMeasure, double> number in numbers.Where(static number => number.Key.Topic != WalkTopic.Joints))
        {
            _ = text.AppendLine($"{Label(number.Key),-NameWidth}{Text(number.Key.Average([.. number])),Width}");
        }

        return text.ToString();
    }

    /// <summary>The scores of several ways of walking next to each other: in all, by place, by topic and by leg.</summary>
    /// <param name="scores">The scores, by the name of the way of walking.</param>
    /// <returns>The table.</returns>
    public static string Scores(IReadOnlyList<(string Name, WalkScore Score)> scores)
    {
        ArgumentNullException.ThrowIfNull(scores);
        StringBuilder text = new();
        Line("0 is as it should be, 10 the farthest off", scores.Select(static score => score.Name));
        Line("in all", scores.Select(static score => Text(score.Score.Total)));
        Line("numbers that fit (%)", scores.Select(static score => Text(100 * score.Score.Fitting)));
        Line("average distance of a number", scores.Select(static score => Text(score.Score.Distance)));
        Part("place", static score => score.Places.Keys.ToDictionary(static place => place, score.At));
        Part("topic", static score => score.Topics().ToDictionary(static topic => topic.Key.ToString(), static topic => topic.Value));
        Part("leg", static score => score.Legs());
        return text.ToString();

        void Part(string name, Func<WalkScore, IReadOnlyDictionary<string, double>> values)
        {
            IReadOnlyDictionary<string, double>[] all = [.. scores.Select(score => values(score.Score))];
            foreach (string row in all.SelectMany(static column => column.Keys).Distinct())
            {
                Line($"  {name} {row}", all.Select(column => column.TryGetValue(row, out double value) ? Text(value) : "-"));
            }
        }

        void Line(string name, IEnumerable<string> columns) => text.AppendLine(name.PadRight(NameWidth) + string.Concat(columns.Select(static column => column.PadLeft(Width))));
    }

    /// <summary>The numbers that are farthest off over all places, each with its values at one place.</summary>
    /// <param name="score">The score.</param>
    /// <param name="place">The place whose values are shown.</param>
    /// <param name="count">How many numbers.</param>
    /// <returns>The table.</returns>
    public static string Worst(WalkScore score, string place, int count)
    {
        ArgumentNullException.ThrowIfNull(score);
        StringBuilder text = new();
        _ = text.AppendLine($"{$"farthest off, with the values at '{place}'",-NameWidth}{"points",Width}{"is",Width}{"should be",Width}{"counts as 1",Width}");
        Dictionary<WalkMeasure, WalkComparison> there = score.Places[place].ToDictionary(static number => number.Target.Measure);
        foreach ((WalkMeasure measure, double points) in score.Worst().Take(count))
        {
            WalkComparison? number = there.GetValueOrDefault(measure);
            _ = text.AppendLine($"{Label(measure),-NameWidth}{Text(points),Width}{Text(number?.Value),Width}{Text(number?.Target.Value),Width}{Text(number?.Target.Unit),Width}");
        }

        return text.ToString();
    }

    /// <summary>A walk as one row of a table that grows with every walk (.csv): its scores, and some numbers at the first place.</summary>
    /// <param name="name">What the walk is called.</param>
    /// <param name="score">Its score.</param>
    /// <param name="runs">The walks that were measured.</param>
    /// <returns>The titles of the columns, and the row.</returns>
    public static (string Titles, string Row) Row(string name, WalkScore score, IReadOnlyList<WalkRun> runs)
    {
        ArgumentNullException.ThrowIfNull(score);
        ArgumentNullException.ThrowIfNull(runs);
        WalkRun[] first = [.. runs.Where(run => run.Place == runs[0].Place)];
        (string Title, string Value)[] columns =
        [
            ("walk", name),
            ("score", Text(score.Total)),
            ("numbers that fit (%)", Text(100 * score.Fitting)),
            ("falls", Text(runs.Average(static run => Number(run, "fell")))),
            .. score.Topics().OrderBy(static topic => topic.Key).Select(static topic => (topic.Key.ToString(), Text(topic.Value))),
            .. s_shown.Select(shown => ($"{shown} at {runs[0].Place}", Text(first.Average(run => Number(run, shown))))),
        ];
        return (string.Join(',', columns.Select(static column => column.Title)), string.Join(',', columns.Select(static column => column.Value)));

        static double Number(WalkRun run, string name) => run.Numbers.FirstOrDefault(number => number.Key.Name == name).Value;
    }

    private static string Label(WalkMeasure measure) => measure.Unit.Length == 0 ? measure.Name : $"{measure.Name} ({measure.Unit})";

    private static string Text(double? value) => value is { } number ? number.ToString(Math.Abs(number) < 10 ? "0.00" : Math.Abs(number) < 100 ? "0.0" : "0", CultureInfo.InvariantCulture) : "-";
}
